using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Jolish.Core;
using Jolish.Desktop;
using Jolish.Desktop.UI;

namespace Jolish.Screenshots;

/// <summary>
/// Renders every window off screen and saves Light and Dark PNGs, for reviewing UI changes.
/// Uses a seeded review book in a temp folder and the user's settings (never saved).
/// The Popup and Ask windows call Copilot (about 1-3 AI credits per run) unless --no-ai is given.
/// Usage: dotnet run --project src/Jolish.Screenshots -- [--out DIR] [--no-ai]
/// </summary>
internal static class Program
{
    private const string English = "Can you help to check the PR? I want to tell you the deployment delay to Friday because we found some issue in cluster.";
    private const string Chinese = "我明天想请一天假，手头的工作已经交接给小王了。";
    private const string Question = "怎么礼貌地催别人 review 我的 PR？";
    private static readonly TimeSpan CopilotTimeout = TimeSpan.FromMinutes(3);

    // Called by HeadlessUnitTestSession.StartNew.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .With(Jolish.Desktop.Program.Fonts);

    public static int Main(string[] args)
    {
        var outDir = Path.GetFullPath(ArgValue(args, "--out") ?? "screenshots");
        var withAi = !args.Contains("--no-ai");
        Directory.CreateDirectory(outDir);

        using var session = HeadlessUnitTestSession.StartNew(typeof(Program));
        return session.Dispatch(() => RunAsync(outDir, withAi), CancellationToken.None).GetAwaiter().GetResult();
    }

    private static async Task<int> RunAsync(string outDir, bool withAi)
    {
        var app = App.Current;
        var reviewDir = Directory.CreateTempSubdirectory("jolish-screenshots-").FullName;
        try
        {
            app.Settings = AppSettings.Load();
            app.Review = new ReviewStore(reviewDir);
            await SeedAsync(app.Review);

            var aiWindows = new List<(string Name, Window Window)>();
            if (withAi)
            {
                Console.WriteLine("Calling Copilot for the Popup and Ask windows...");
                await app.Copilot.ConnectAsync();
                var popupEn = Popup(English);
                var popupZh = Popup(Chinese);
                var ask = new AskWindow();
                ask.Show();
                ask.InputBox.Text = Question;
                Click(ask.AskButton);
                aiWindows.Add(("popup-en", popupEn));
                aiWindows.Add(("popup-zh", popupZh));
                aiWindows.Add(("ask", ask));
                await WaitUntilAsync(() => !IsBusy(popupEn) && !IsBusy(popupZh) && ask.AskButton.IsEnabled);
            }

            var settings = new SettingsWindow();
            var review = new ReviewWindow();
            var entry = app.Review.Load().First(e => e.Type == IssueTypes.Expression);
            var edit = new EditEntryWindow(entry, app.Review.GetPolishContext().ScenarioTags);
            var toast = new Toast("Could not save to the review book: the folder is not writable.", isError: true);
            foreach (var window in new Window[] { settings, review, edit, toast })
            {
                window.Show();
            }

            foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
            {
                App.ApplyTheme(theme);
                var prefix = theme.ToString().ToLowerInvariant();
                foreach (var (name, window) in aiWindows)
                {
                    Save(window, outDir, $"{prefix}-{name}");
                }

                Save(settings, outDir, $"{prefix}-settings");
                Click(review.BrowseMode);
                Save(review, outDir, $"{prefix}-review-browse");
                Click(review.FlashcardMode);
                Click(review.ShowAnswerButton);
                Save(review, outDir, $"{prefix}-review-flashcard");
                Save(edit, outDir, $"{prefix}-edit");
                Save(toast, outDir, $"{prefix}-toast");
            }

            Console.WriteLine($"Saved to {outDir}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            await app.Copilot.DisposeAsync();
            Directory.Delete(reviewDir, recursive: true);
        }
    }

    private static PopupWindow Popup(string text)
    {
        var popup = new PopupWindow(text);
        popup.PinButton.IsChecked = true; // stays open when another window takes focus
        popup.Show();
        return popup;
    }

    private static void Click(Control control) => control.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>A popup is busy while any of its sections still shows a progress text.</summary>
    private static bool IsBusy(Window window) =>
        window.GetVisualDescendants().Any(v => ((v as TextBlock)?.Text ?? (v as TextBox)?.Text) is { } text
            && (text.Contains("Translating…") || text.Contains("Polishing…")));

    private static async Task WaitUntilAsync(Func<bool> done)
    {
        var deadline = DateTime.UtcNow + CopilotTimeout;
        while (!done())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Copilot didn't finish in time.");
            }

            await Task.Delay(500);
        }
    }

    private static void Save(Window window, string outDir, string name)
    {
        window.SetRenderScaling(2);
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException($"No frame rendered for {name}.");
        var path = Path.Combine(outDir, name + ".png");
        frame.Save(path, PngBitmapEncoderOptions.Default);
        Console.WriteLine($"  {name}.png ({frame.PixelSize.Width}x{frame.PixelSize.Height})");
    }

    private static string? ArgValue(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static async Task SeedAsync(ReviewStore store)
    {
        static PolishIssue Issue(string type, string tag, string? tagZh, string pattern, string original, string corrected, string explanation, string? translation = null) =>
            new() { Type = type, Tag = tag, TagZh = tagZh, Pattern = pattern, Original = original, Corrected = corrected, Explanation = explanation, Translation = translation };

        var now = DateTimeOffset.Now;
        await store.AddAsync([
            Issue("grammar", "Articles", null, "x → the x", "restart pod", "restart the pod", "特指前面提到的那个 pod 时要加 the。"),
            Issue("grammar", "Tenses", null, "have done x yesterday → did x yesterday", "I have finished it yesterday", "I finished it yesterday", "有 yesterday 这种明确的过去时间时用一般过去时。"),
            Issue("expression", "Asking for help", "请求帮助", "can you help to x → could you take a look at x", "Can you help to check the PR", "Could you take a look at the PR", "help to do 偏中式；请人看 PR 用 take a look at 更自然。"),
            Issue("sentence", "Heads-up", "提前告知", "just a heads-up that x", "I want to tell you the deployment delay to Friday.", "Just a heads-up that the deployment is delayed to Friday.", "", "提前说一声，部署推迟到周五了。"),
        ], now.AddDays(-3));
        await store.AddAsync([Issue("grammar", "Articles", null, "x → the x", "check cluster", "check the cluster", "特指某个 cluster 时要加 the。")], now);
        await store.SetMasteredAsync(store.Load().First(e => e.Tag == "Tenses").Id, true);
    }
}
