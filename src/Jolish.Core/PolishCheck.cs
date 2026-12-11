namespace Jolish.Core;

/// <summary>Sanity checks on polish output, so a bad model reply never reaches the user or the review book.</summary>
internal static class PolishCheck
{
    /// <summary>
    /// False for an empty or truncated rewrite (e.g. the model returning a placeholder like "x" instead of the text).
    /// Short inputs are exempt because a valid rewrite of a few words can legitimately be much shorter.
    /// </summary>
    public static bool IsPlausible(string original, string polished)
    {
        var o = original.Trim();
        var p = polished.Trim();
        return p.Length > 0 && (o.Length < 40 || p.Length >= o.Length * 0.5);
    }

    /// <summary>Drops issues that change nothing (the model sometimes lists already-correct wording).</summary>
    public static List<PolishIssue> MeaningfulIssues(IEnumerable<PolishIssue> issues) =>
        issues
            .Where(i => !string.IsNullOrWhiteSpace(i.Corrected)
                        && (IssueTypes.Normalize(i.Type) == IssueTypes.Sentence
                            || ReviewStore.Normalize(i.Original) != ReviewStore.Normalize(i.Corrected)))
            .ToList();
}
