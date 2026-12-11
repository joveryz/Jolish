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

    /// <summary>
    /// The repo's data folder (git-ignored) when running from a Jolish checkout — bin\ or publish\ — so the review book
    /// stays next to the code and off cloud drives; otherwise %LOCALAPPDATA%\Jolish\data.
    /// </summary>
    public static string DefaultReviewDir { get; } =
        FindRepoRoot() is { } root ? Path.Combine(root, "data") : Path.Combine(LocalDir, "data");

    private static string? FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Jolish.slnx")))
            {
                return dir.FullName;
            }
        }

        return null;
    }
}
