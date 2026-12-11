namespace Jolish.Core;

/// <summary>
/// Chinese names shown next to English headings in review.md. These are user-facing content, the one place
/// Chinese text lives in the source; scenario tags get their Chinese name from the model instead (PolishIssue.TagZh).
/// </summary>
internal static class ReviewLabels
{
    public const string Title = "Jolish Review Book · 复习本";
    public const string Expressions = "Natural expressions · 地道表达";
    public const string Sentences = "Sentences to reuse · 好句子";
    public const string Grammar = "Grammar · 语法";
    public const string Mastered = "Mastered · 已掌握";

    /// <summary>Keys must match <see cref="Prompts.GrammarTags"/>.</summary>
    public static readonly IReadOnlyDictionary<string, string> GrammarTagsZh = new Dictionary<string, string>
    {
        ["Articles"] = "冠词",
        ["Tenses"] = "时态",
        ["Prepositions"] = "介词",
        ["Subject-verb agreement"] = "主谓一致",
        ["Singular/plural"] = "单复数",
        ["Transitive/intransitive verbs"] = "及物/不及物动词",
        ["Verb forms"] = "动词形式",
        ["Clauses"] = "从句",
        ["Word order"] = "语序",
        ["Conjunctions"] = "连接词",
        ["Spelling"] = "拼写",
        ["Punctuation"] = "标点",
        ["Other"] = "其他",
    };
}
