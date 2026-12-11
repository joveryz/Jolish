using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jolish.Core;

internal sealed class ReviewEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Type { get; set; } = IssueTypes.Expression;
    public string Tag { get; set; } = "";
    public string? TagZh { get; set; }
    public string Pattern { get; set; } = "";
    public List<ReviewExample> Examples { get; set; } = [];
    public string Explanation { get; set; } = "";
    public string? Translation { get; set; }
    public int Count { get; set; } = 1;
    public bool Mastered { get; set; }
    public DateTimeOffset FirstSeen { get; set; }
    public DateTimeOffset LastSeen { get; set; }
}

internal sealed record ReviewExample(string Original, string Corrected);

/// <summary>Repeated: seen again on a new day (count +1). AlreadySaved: already seen today (count unchanged).</summary>
internal readonly record struct ReviewAddResult(int Added, int Repeated, int AlreadySaved);

internal sealed record PolishContext(IReadOnlyList<string> ScenarioTags, IReadOnlyList<string> KnownPatterns);

/// <summary>
/// review.jsonl is the single source of truth; review.md is fully regenerated from it on every change.
/// </summary>
internal sealed partial class ReviewStore(string directory)
{
    public const int MaxExamples = 2;
    public const int MaxKnownPatterns = 150;
    public const string DataFileName = "review.jsonl";
    public const string MarkdownFileName = "review.md";

    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Directory { get; } = directory;
    public string DataFile => Path.Combine(Directory, DataFileName);
    public string MarkdownFile => Path.Combine(Directory, MarkdownFileName);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    /// <summary>Throws on a malformed line rather than skipping it, so a rewrite can never silently drop data.</summary>
    public List<ReviewEntry> Load()
    {
        if (!File.Exists(DataFile))
        {
            return [];
        }

        var entries = new List<ReviewEntry>();
        int lineNumber = 0;
        foreach (var line in File.ReadLines(DataFile))
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                entries.Add(JsonSerializer.Deserialize<ReviewEntry>(line, JsonOptions)
                            ?? throw new JsonException("null entry"));
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException($"{DataFileName} line {lineNumber} is malformed; refusing to write so no data is lost: {ex.Message}", ex);
            }
        }

        return entries;
    }

    /// <summary>What the polish prompt needs from existing data so the model reuses labels and patterns.</summary>
    public PolishContext GetPolishContext()
    {
        try
        {
            var entries = Load();
            var scenarioTags = entries
                .Where(e => e.Type != IssueTypes.Grammar)
                .GroupBy(e => e.Tag)
                .OrderByDescending(g => g.Sum(e => e.Count))
                .Select(g => g.Key)
                .ToList();
            var knownPatterns = entries
                .Where(e => e.Type != IssueTypes.Sentence)
                .OrderByDescending(e => e.Count).ThenByDescending(e => e.LastSeen)
                .Take(MaxKnownPatterns)
                .Select(e => $"[{e.Type} · {e.Tag}] {e.Pattern}")
                .ToList();
            return new PolishContext(scenarioTags, knownPatterns);
        }
        catch (Exception ex)
        {
            Log.Error("Failed to read review context.", ex);
            return new PolishContext([], []);
        }
    }

    /// <summary>Raised (on any thread) after the review book changed on disk.</summary>
    public static event Action? Changed;

    public async Task<ReviewAddResult> AddAsync(IEnumerable<PolishIssue> issues, DateTimeOffset now)
    {
        ReviewAddResult result = default;
        await UpdateAsync(entries => result = Merge(entries, issues, now), now);
        return result;
    }

    public Task DeleteAsync(string id) =>
        UpdateAsync(entries => entries.RemoveAll(e => e.Id == id), DateTimeOffset.Now);

    public Task SetMasteredAsync(string id, bool mastered) =>
        UpdateAsync(entries => ForEntry(entries, id, e => e.Mastered = mastered), DateTimeOffset.Now);

    /// <summary>Edits what the user may change by hand. The tag is normalized like model output (grammar tags stay in the fixed list).</summary>
    public Task EditAsync(string id, string tag, string? tagZh, string explanation, string? translation) =>
        UpdateAsync(entries => ForEntry(entries, id, e =>
        {
            e.Tag = NormalizeTag(e.Type, tag);
            e.TagZh = e.Type == IssueTypes.Grammar || string.IsNullOrWhiteSpace(tagZh) ? null : tagZh.Trim();
            e.Explanation = explanation.Trim();
            e.Translation = string.IsNullOrWhiteSpace(translation) ? null : translation.Trim();
        }), DateTimeOffset.Now);

    /// <summary>Load → mutate → write review.jsonl and review.md, under the same lock as every other write.</summary>
    private async Task UpdateAsync(Action<List<ReviewEntry>> mutate, DateTimeOffset now)
    {
        await Gate.WaitAsync();
        try
        {
            var entries = Load();
            mutate(entries);
            System.IO.Directory.CreateDirectory(Directory);
            WriteAtomically(DataFile, string.Concat(entries.Select(e => JsonSerializer.Serialize(e, JsonOptions) + "\n")));
            WriteAtomically(MarkdownFile, ReviewMarkdown.Render(entries, now));
        }
        finally
        {
            Gate.Release();
        }

        Changed?.Invoke();
    }

    private static void ForEntry(List<ReviewEntry> entries, string id, Action<ReviewEntry> change)
    {
        var entry = entries.FirstOrDefault(e => e.Id == id)
                    ?? throw new InvalidOperationException("This entry no longer exists; it may have been deleted.");
        change(entry);
    }

    /// <summary>Regenerates the markdown (e.g. after an app update changes the layout) without changing data.</summary>
    public async Task RenderAsync(DateTimeOffset now)
    {
        await Gate.WaitAsync();
        try
        {
            if (File.Exists(DataFile))
            {
                WriteAtomically(MarkdownFile, ReviewMarkdown.Render(Load(), now));
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>
    /// Merges issues into entries in place. An issue matches an existing entry by (type, normalized pattern), or —
    /// because the model doesn't always phrase patterns identically — by the same mistaken fragment
    /// (grammar/expression: type + tag + original; sentence: the original sentence).
    /// Count is the number of distinct days an entry was seen.
    /// </summary>
    public static ReviewAddResult Merge(List<ReviewEntry> entries, IEnumerable<PolishIssue> issues, DateTimeOffset now)
    {
        int added = 0, repeated = 0, alreadySaved = 0;
        var byPattern = new Dictionary<string, ReviewEntry>();
        var byFragment = new Dictionary<string, ReviewEntry>();
        foreach (var entry in entries)
        {
            Index(entry);
        }

        foreach (var issue in issues)
        {
            var type = IssueTypes.Normalize(issue.Type);
            var original = issue.Original.Trim();
            var corrected = issue.Corrected.Trim();
            if (corrected.Length == 0 || (type != IssueTypes.Sentence && original == corrected))
            {
                continue;
            }

            var pattern = issue.Pattern.Trim();
            if (pattern.Length == 0)
            {
                pattern = type == IssueTypes.Sentence ? corrected : $"{original} → {corrected}";
            }

            var candidate = new ReviewEntry
            {
                Type = type,
                Tag = NormalizeTag(type, issue.Tag),
                TagZh = type == IssueTypes.Grammar || string.IsNullOrWhiteSpace(issue.TagZh) ? null : issue.TagZh.Trim(),
                Pattern = pattern,
                Examples = [new ReviewExample(original, corrected)],
                Explanation = issue.Explanation.Trim(),
                Translation = string.IsNullOrWhiteSpace(issue.Translation) ? null : issue.Translation.Trim(),
                FirstSeen = now,
                LastSeen = now,
            };

            var existing = byPattern.GetValueOrDefault(PatternKey(candidate));
            if (existing is null)
            {
                byFragment.TryGetValue(FragmentKey(candidate.Type, candidate.Tag, original), out existing);
            }

            if (existing is null && type == IssueTypes.Sentence)
            {
                // The model sometimes quotes one sentence, sometimes the whole passage; sentences are long enough
                // that containment is a safe match.
                var key = Normalize(original);
                existing = entries.FirstOrDefault(e => e.Type == IssueTypes.Sentence && e.Examples.Any(x =>
                {
                    var other = Normalize(x.Original);
                    return other.Contains(key, StringComparison.Ordinal) || key.Contains(other, StringComparison.Ordinal);
                }));
            }

            if (existing is null)
            {
                entries.Add(candidate);
                Index(candidate);
                added++;
                continue;
            }

            // Count = number of distinct days the mistake was seen, so re-polishing a draft (where the model may
            // quote a slightly different fragment each time) never inflates it.
            var sameDay = existing.LastSeen.ToOffset(now.Offset).Date == now.Date;
            if (sameDay)
            {
                alreadySaved++;
            }
            else
            {
                existing.Count++;
                // Made the mistake again on a new day: it isn't mastered after all.
                existing.Mastered = false;
                repeated++;
            }

            existing.LastSeen = now;
            existing.TagZh ??= candidate.TagZh;
            existing.Translation = candidate.Translation ?? existing.Translation;
            // Keep the explanation in step with the example shown first.
            if (candidate.Explanation.Length > 0)
            {
                existing.Explanation = candidate.Explanation;
            }
            existing.Examples.RemoveAll(e => Normalize(e.Original) == Normalize(original));
            existing.Examples.Insert(0, candidate.Examples[0]);
            if (existing.Examples.Count > MaxExamples)
            {
                existing.Examples.RemoveRange(MaxExamples, existing.Examples.Count - MaxExamples);
            }

            Index(existing);
        }

        return new ReviewAddResult(added, repeated, alreadySaved);

        void Index(ReviewEntry e)
        {
            byPattern.TryAdd(PatternKey(e), e);
            foreach (var example in e.Examples)
            {
                byFragment.TryAdd(FragmentKey(e.Type, e.Tag, example.Original), e);
            }
        }
    }

    private static string PatternKey(ReviewEntry e) => $"{e.Type}|{Normalize(e.Pattern)}";

    private static string FragmentKey(string type, string tag, string original) =>
        type == IssueTypes.Sentence
            ? $"{type}|{Normalize(original)}"
            : $"{type}|{tag.ToLowerInvariant()}|{Normalize(original)}";

    internal static string Normalize(string text)
    {
        var p = text.Trim().ToLowerInvariant()
            .Replace("->", "→").Replace("=>", "→")
            .Replace('’', '\'').Replace('‘', '\'').Replace('“', '"').Replace('”', '"');
        p = Whitespace().Replace(p, " ");
        // Also trims full-width CJK period/comma (U+3002, U+FF0C) that users may type.
        return p.TrimEnd('.', '\u3002', ',', '\uFF0C', ';', '!', '?');
    }

    private static string NormalizeTag(string type, string tag)
    {
        tag = tag.Trim();
        if (type == IssueTypes.Grammar)
        {
            return Prompts.GrammarTags.FirstOrDefault(t => t.Equals(tag, StringComparison.OrdinalIgnoreCase)) ?? Prompts.OtherGrammarTag;
        }

        return tag.Length == 0 ? Prompts.GeneralScenarioTag : char.ToUpperInvariant(tag[0]) + tag[1..];
    }

    private static void WriteAtomically(string path, string content)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, content);
        File.Move(temp, path, overwrite: true);
    }
}
