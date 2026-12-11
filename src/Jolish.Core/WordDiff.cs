using System.Text.RegularExpressions;

namespace Jolish.Core;

internal enum DiffOp
{
    Equal,
    Delete,
    Insert,
}

internal readonly record struct DiffPart(DiffOp Op, string Text);

/// <summary>Word-level LCS diff between the user's text and the polished text.</summary>
internal static partial class WordDiff
{
    private const long MaxCells = 4_000_000;

    // Trailing whitespace stays attached to its word so shared spaces don't split a phrase change into word-by-word fragments.
    [GeneratedRegex(@"\w+\s*|[^\w\s]\s*|\s+")]
    private static partial Regex TokenRegex();

    public static List<DiffPart> Compute(string oldText, string newText)
    {
        var a = Tokenize(oldText.ReplaceLineEndings("\n"));
        var b = Tokenize(newText.ReplaceLineEndings("\n"));
        // Compare ignoring whitespace-only differences (CRLF vs LF, double spaces), which the model often changes.
        var ka = a.Select(CompareKey).ToArray();
        var kb = b.Select(CompareKey).ToArray();

        if ((long)(a.Length + 1) * (b.Length + 1) > MaxCells)
        {
            return Merge([new(DiffOp.Delete, oldText), new(DiffOp.Insert, newText)]);
        }

        // lcs[i, j] = LCS length of a[i..] and b[j..]
        var lcs = new int[a.Length + 1, b.Length + 1];
        for (int i = a.Length - 1; i >= 0; i--)
        {
            for (int j = b.Length - 1; j >= 0; j--)
            {
                lcs[i, j] = ka[i] == kb[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        var parts = new List<DiffPart>();
        int x = 0, y = 0;
        while (x < a.Length && y < b.Length)
        {
            if (ka[x] == kb[y])
            {
                // Show the new text's spacing for unchanged words.
                parts.Add(new(DiffOp.Equal, b[y++]));
                x++;
            }
            else if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                parts.Add(new(DiffOp.Delete, a[x++]));
            }
            else
            {
                parts.Add(new(DiffOp.Insert, b[y++]));
            }
        }

        while (x < a.Length) parts.Add(new(DiffOp.Delete, a[x++]));
        while (y < b.Length) parts.Add(new(DiffOp.Insert, b[y++]));

        return Merge(parts);
    }

    /// <summary>Number of changed spots: each run of adjacent deletions/insertions counts once.</summary>
    public static int CountChanges(IEnumerable<DiffPart> parts)
    {
        int changes = 0;
        bool inChange = false;
        foreach (var part in parts)
        {
            var changed = part.Op != DiffOp.Equal;
            if (changed && !inChange)
            {
                changes++;
            }

            inChange = changed;
        }

        return changes;
    }

    private static string[] Tokenize(string text) =>
        TokenRegex().Matches(text).Select(m => m.Value).ToArray();

    private static string CompareKey(string token)
    {
        var core = token.TrimEnd();
        if (core.Length == token.Length)
        {
            return token;
        }

        return core + (token.AsSpan(core.Length).Contains('\n') ? "\n" : " ");
    }

    private static List<DiffPart> Merge(List<DiffPart> parts)
    {
        var merged = new List<DiffPart>();
        foreach (var part in parts.Where(p => p.Text.Length > 0))
        {
            if (merged.Count > 0 && merged[^1].Op == part.Op)
            {
                merged[^1] = merged[^1] with { Text = merged[^1].Text + part.Text };
            }
            else
            {
                merged.Add(part);
            }
        }

        return merged;
    }
}
