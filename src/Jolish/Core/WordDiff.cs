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
        var a = Tokenize(oldText);
        var b = Tokenize(newText);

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
                lcs[i, j] = a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        var parts = new List<DiffPart>();
        int x = 0, y = 0;
        while (x < a.Length && y < b.Length)
        {
            if (a[x] == b[y])
            {
                parts.Add(new(DiffOp.Equal, a[x++]));
                y++;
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

    private static string[] Tokenize(string text) =>
        TokenRegex().Matches(text).Select(m => m.Value).ToArray();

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
