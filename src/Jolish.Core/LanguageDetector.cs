namespace Jolish.Core;

internal enum TextLanguage
{
    Chinese,
    English,
}

internal static class LanguageDetector
{
    // One CJK character carries roughly 1/1.5 of an English word.
    private const double CjkCharsPerWord = 1.5;
    private const double ChineseThreshold = 0.3;

    /// <summary>
    /// Chinese if CJK makes up more than ~30% of the text, measured in word-equivalents,
    /// so Chinese sentences full of English tech terms still count as Chinese.
    /// </summary>
    public static TextLanguage Detect(string text)
    {
        int cjkChars = 0;
        int latinWords = 0;
        bool inLatinWord = false;

        foreach (var ch in text)
        {
            if (IsCjk(ch))
            {
                cjkChars++;
                inLatinWord = false;
            }
            else if (ch is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z'))
            {
                if (!inLatinWord)
                {
                    latinWords++;
                    inLatinWord = true;
                }
            }
            else if (ch != '\'' && ch != '-')
            {
                inLatinWord = false;
            }
        }

        if (cjkChars == 0)
        {
            return TextLanguage.English;
        }

        var cjkWords = cjkChars / CjkCharsPerWord;
        return cjkWords / (cjkWords + latinWords) > ChineseThreshold ? TextLanguage.Chinese : TextLanguage.English;
    }

    private static bool IsCjk(char ch) =>
        ch is (>= '\u4E00' and <= '\u9FFF') or (>= '\u3400' and <= '\u4DBF') or (>= '\uF900' and <= '\uFAFF');
}
