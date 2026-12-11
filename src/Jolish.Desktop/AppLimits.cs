namespace Jolish.Desktop;

internal static class AppLimits
{
    /// <summary>Guards against accidentally sending a huge selection (token cost).</summary>
    public const int MaxChars = 4000;
}
