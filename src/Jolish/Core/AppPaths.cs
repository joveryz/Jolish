namespace Jolish.Core;

internal static class AppPaths
{
    public static string RoamingDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jolish");

    public static string LocalDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Jolish");

    public static string SettingsFile => Path.Combine(RoamingDir, "settings.json");

    /// <summary>Copilot runtime data (session state). Kept separate from the user's ~/.copilot CLI history.</summary>
    public static string CopilotDir => Path.Combine(LocalDir, "copilot");

    public static string LogFile => Path.Combine(LocalDir, "jolish.log");

    public static string DefaultReviewDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "EnglishReview");
}
