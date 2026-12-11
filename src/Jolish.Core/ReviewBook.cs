namespace Jolish.Core;

internal sealed record ReviewGroup(string Label, int Total, IReadOnlyList<ReviewEntry> Entries);

/// <summary>A top-level section; sentences have a single group with an empty label.</summary>
internal sealed record ReviewSection(string Title, IReadOnlyList<ReviewGroup> Groups);

internal enum ReviewTypeFilter
{
    All,
    Expressions,
    Sentences,
    Grammar,
}

/// <summary>Grouping and filtering shared by review.md and the Review window.</summary>
internal static class ReviewBook
{
    public static IReadOnlyList<ReviewSection> Sections(IEnumerable<ReviewEntry> entries)
    {
        var list = entries.ToList();
        var sections = new List<ReviewSection>();

        var expressions = Groups(list.Where(e => e.Type == IssueTypes.Expression));
        if (expressions.Count > 0)
        {
            sections.Add(new ReviewSection(ReviewLabels.Expressions, expressions));
        }

        var sentences = list.Where(e => e.Type == IssueTypes.Sentence).OrderByDescending(e => e.LastSeen).ToList();
        if (sentences.Count > 0)
        {
            sections.Add(new ReviewSection(ReviewLabels.Sentences, [new ReviewGroup("", sentences.Sum(e => e.Count), sentences)]));
        }

        var grammar = Groups(list.Where(e => e.Type == IssueTypes.Grammar));
        if (grammar.Count > 0)
        {
            sections.Add(new ReviewSection(ReviewLabels.Grammar, grammar));
        }

        return sections;
    }

    /// <summary>"English · 中文" for a tag; grammar uses the fixed names, scenarios the earliest name the model gave.</summary>
    public static string TagLabel(string type, string tag, IEnumerable<ReviewEntry> sameTag)
    {
        var zh = type == IssueTypes.Grammar
            ? ReviewLabels.GrammarTagsZh.GetValueOrDefault(tag)
            : sameTag.OrderBy(e => e.FirstSeen).Select(e => e.TagZh).FirstOrDefault(z => !string.IsNullOrWhiteSpace(z));
        return string.IsNullOrWhiteSpace(zh) ? tag : $"{tag} · {zh.Trim()}";
    }

    public static IEnumerable<ReviewEntry> Filter(
        IEnumerable<ReviewEntry> entries, ReviewTypeFilter type, string? tag, string? query, bool includeMastered)
    {
        var q = query?.Trim();
        return entries.Where(e =>
            (includeMastered || !e.Mastered)
            && type switch
            {
                ReviewTypeFilter.Expressions => e.Type == IssueTypes.Expression,
                ReviewTypeFilter.Sentences => e.Type == IssueTypes.Sentence,
                ReviewTypeFilter.Grammar => e.Type == IssueTypes.Grammar,
                _ => true,
            }
            && (string.IsNullOrEmpty(tag) || e.Tag == tag)
            && (string.IsNullOrEmpty(q) || Matches(e, q)));
    }

    private static bool Matches(ReviewEntry e, string q) =>
        new[] { e.Tag, e.TagZh, e.Pattern, e.Explanation, e.Translation }
            .Concat(e.Examples.SelectMany(x => new[] { x.Original, x.Corrected }))
            .Any(s => s?.Contains(q, StringComparison.OrdinalIgnoreCase) == true);

    private static List<ReviewGroup> Groups(IEnumerable<ReviewEntry> items) =>
        items
            .GroupBy(e => e.Tag)
            .Select(g => new ReviewGroup(
                TagLabel(g.First().Type, g.Key, g),
                g.Sum(e => e.Count),
                g.OrderByDescending(e => e.Count).ThenByDescending(e => e.LastSeen).ToList()))
            .OrderByDescending(g => g.Total).ThenBy(g => g.Label, StringComparer.Ordinal)
            .ToList();
}
