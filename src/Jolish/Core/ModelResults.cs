namespace Jolish.Core;

// Shapes returned by the model (structured output). All properties are required by the strict schema.

internal sealed class EnglishVersions
{
    public required List<EnglishVersion> Versions { get; set; }
}

internal sealed class EnglishVersion
{
    public required string Style { get; set; }
    public required string Text { get; set; }
}

internal sealed class PolishResult
{
    public required string Polished { get; set; }
    public required List<PolishIssue> Issues { get; set; }
}

internal sealed class PolishIssue
{
    /// <summary>grammar | expression | sentence</summary>
    public required string Type { get; set; }
    public required string Tag { get; set; }
    /// <summary>Chinese name of a scenario tag (null for grammar, whose names are fixed).</summary>
    public required string? TagZh { get; set; }
    public required string Pattern { get; set; }
    public required string Original { get; set; }
    public required string Corrected { get; set; }
    public required string Explanation { get; set; }
    public required string? Translation { get; set; }
}

internal static class IssueTypes
{
    public const string Grammar = "grammar";
    public const string Expression = "expression";
    public const string Sentence = "sentence";

    public static string Normalize(string? type) => type?.Trim().ToLowerInvariant() switch
    {
        Grammar => Grammar,
        Sentence => Sentence,
        _ => Expression,
    };

    public static string Label(string type) => type switch
    {
        Grammar => "Grammar",
        Sentence => "Sentence",
        _ => "Expression",
    };
}
