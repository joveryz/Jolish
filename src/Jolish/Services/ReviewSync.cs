using System.Diagnostics;
using Jolish.Core;

namespace Jolish.Services;

/// <summary>
/// Commits and pushes the review book when its folder is a git repo (the private jolish-data repo).
/// Changes are batched: a sync runs <see cref="Delay"/> after the last change, in the background and one at a time;
/// <see cref="Flush"/> pushes anything pending before the app exits.
/// </summary>
internal sealed class ReviewSync(Action<string> onError) : IDisposable
{
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan GitTimeout = TimeSpan.FromSeconds(60);

    private readonly object _gate = new();
    private Timer? _timer;
    private string? _pendingDirectory;
    private Task _running = Task.CompletedTask;
    private bool _lastFailed;

    public static bool IsGitRepo(string directory) => Directory.Exists(Path.Combine(directory, ".git"));

    public void Schedule(string directory)
    {
        if (!IsGitRepo(directory))
        {
            return;
        }

        lock (_gate)
        {
            _pendingDirectory = directory;
            _timer ??= new Timer(_ => Start(), null, Timeout.Infinite, Timeout.Infinite);
            _timer.Change(Delay, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Starts any pending sync now and waits for it (bounded), e.g. on exit.</summary>
    public void Flush(TimeSpan timeout)
    {
        lock (_gate)
        {
            _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        }

        Start();
        try
        {
            _running.Wait(timeout);
        }
        catch (Exception ex)
        {
            Log.Error("Review sync on exit failed", ex);
        }
    }

    private void Start()
    {
        lock (_gate)
        {
            var directory = _pendingDirectory;
            _pendingDirectory = null;
            if (directory is not null)
            {
                _running = _running.ContinueWith(_ => SyncAsync(directory), TaskScheduler.Default).Unwrap();
            }
        }
    }

    private async Task SyncAsync(string directory)
    {
        try
        {
            await GitAsync(directory, "add", "--", ReviewStore.DataFileName, ReviewStore.MarkdownFileName);
            // Exit code 1 = staged changes exist.
            if (await GitAsync(directory, allowedExitCodes: [0, 1], "diff", "--cached", "--quiet") == 1)
            {
                await GitAsync(directory, "commit", "-m", $"chore(review): sync {DateTime.Now:yyyy-MM-dd HH:mm}");
            }

            // Push even without a new commit, so a commit left behind by an earlier failed push goes out too.
            await GitAsync(directory, "push", "origin", "HEAD");
            _lastFailed = false;
        }
        catch (Exception ex)
        {
            Log.Error("Review sync failed", ex);
            // Tell the user once per failure streak (e.g. offline), not on every save.
            if (!_lastFailed)
            {
                _lastFailed = true;
                onError($"Could not sync the review book to GitHub: {ex.Message}");
            }
        }
    }

    private static Task<int> GitAsync(string directory, params string[] args) => GitAsync(directory, [0], args);

    private static async Task<int> GitAsync(string directory, int[] allowedExitCodes, params string[] args)
    {
        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        // Never wait on an invisible prompt (credentials, passphrase); fail instead.
        psi.Environment["GIT_TERMINAL_PROMPT"] = "0";
        psi.Environment["GIT_SSH_COMMAND"] = "ssh -o BatchMode=yes";

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start git.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(GitTimeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"git {args[0]} timed out.");
        }

        await stdout;
        var error = (await stderr).Trim();
        if (!allowedExitCodes.Contains(process.ExitCode))
        {
            throw new InvalidOperationException($"git {args[0]} failed: {error}");
        }

        return process.ExitCode;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }
}
