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

    public const string DataRepoName = "jolish-data";

    /// <summary>
    /// When running from a Jolish checkout (bin\ or publish\): the sibling private data repo ..\jolish-data if it exists
    /// (synced to GitHub), else the checkout's git-ignored data\ folder. Otherwise %LOCALAPPDATA%\Jolish\data.
    /// </summary>
    public static string DefaultReviewDir { get; } = ResolveReviewDir(FindRepoRoot(), Directory.Exists);

    internal static string ResolveReviewDir(string? repoRoot, Func<string, bool> directoryExists)
    {
        if (repoRoot is null)
        {
            return Path.Combine(LocalDir, "data");
        }

        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(repoRoot));
        var dataRepo = parent is null ? null : Path.Combine(parent, DataRepoName);
        return dataRepo is not null && directoryExists(dataRepo) ? dataRepo : Path.Combine(repoRoot, "data");
    }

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
