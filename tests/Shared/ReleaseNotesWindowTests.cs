using System.Globalization;
using System.Diagnostics;
#if MUE_WPF
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using Mue.Wpf;
namespace Mue.Tests;
#else
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Automation;
using Avalonia.VisualTree;
namespace Mue.Avalonia.Tests;
#endif

public sealed class ReleaseNotesWindowTests
{
#if MUE_WPF
    [Theory] [InlineData(false)] [InlineData(true)]
    public Task CaptureAndNavigate(bool dark) => WpfTestHost.Run(() => WpfTestHost.Pump(CheckAsync(dark)));
    [Fact] public Task MeasureAnimationCpu() => WpfTestHost.Run(() => WpfTestHost.Pump(MeasureAsync()));
    [Fact] public Task EmptyNotesKeepHostLink() => WpfTestHost.Run(() => WpfTestHost.Pump(CheckFallbackAsync()));
#else
    [AvaloniaTheory] [InlineData(false)] [InlineData(true)]
    public Task CaptureAndNavigate(bool dark) => CheckAsync(dark);
    [AvaloniaFact] public Task MeasureAnimationCpu() => MeasureAsync();
    [AvaloniaFact] public Task EmptyNotesKeepHostLink() => CheckFallbackAsync();
#endif
    private static string Output => Environment.GetEnvironmentVariable("MUE_NEWS_CAPTURES") ?? Path.Combine(Path.GetTempPath(), "Mue-news-captures");
    private static string Framework =>
#if MUE_WPF
        "wpf";
#else
        "avalonia";
#endif
    private static UpdateHistory MediaHistory()
    {
        var versions = UpdateHistory.ParseChangelog(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "DockPad-1.36.md"))).ToArray();
        var first = versions[0];
        var markdown = first.Markdown
            .Replace("- **Raccourcis", "  ![Fenêtre Nouvelle tuile](https://media.test/tile.png)\n\n- **Raccourcis")
            .Replace("- **Déposer", "  ![Grille avec les modes Raccourcis et Favoris](https://media.test/grid.png)\n\n- **Déposer")
            .Replace("- **Découvrir", "  ![Un dossier déposé depuis l’Explorateur devient une tuile](https://media.test/drop.gif)\n\n- **Découvrir")
            + "\n  ![Panneau Découvrir DockPad](https://media.test/discovery.png)\n";
        versions[0] = first with { Markdown = markdown }; return new(versions, "1.36.0", "1.35.0");
    }
    private static UpdateMediaCache SeedCache()
    {
        var cache = new UpdateMediaCache(Path.Combine(Path.GetTempPath(), "mue-fixture-media")); Directory.CreateDirectory(cache.DirectoryPath);
        var mediaRoot = Environment.GetEnvironmentVariable("MUE_NEWS_MEDIA");
        foreach (var (url, relative) in new[] { ("tile.png", "captures/creation-tuile/tile-new-light.png"), ("grid.png", "captures/creation-tuile/grid-cell-drop.png"), ("drop.gif", "videos/12-explorer-drop-light.gif"), ("discovery.png", "captures/creation-tuile/discovery-open-light.png") })
        {
            var original = mediaRoot == null ? "" : Path.Combine(mediaRoot, relative);
            File.Copy(File.Exists(original) ? original : Path.Combine(AppContext.BaseDirectory, "Fixtures", "two-frames.gif"), cache.FilePath("https://media.test/" + url), true);
        }
        return cache;
    }
    private static async Task CheckAsync(bool dark)
    {
        var culture = CultureInfo.CurrentUICulture; var name = UpdateTexts.AppName; var motion = InstallationMotion.Reduced;
#if MUE_WPF
        var previous = MueStyles.Theme;
#else
        var app = Application.Current!; var previous = app.RequestedThemeVariant;
#endif
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR"); UpdateTexts.AppName = "DockPad"; UpdateTexts.Configure(null); InstallationMotion.Reduced = () => true;
#if MUE_WPF
            MueStyles.SetTheme(Application.Current, dark ? MueTheme.Dark : MueTheme.Light);
#else
            app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
#endif
            var history = MediaHistory(); var host = new NotesHost { MediaCache = SeedCache() };
            var success = new UpdateBlockersDialog(UpdateBlockerQuery.ForDirectory("fixture"), new([]), host, UpdateShutdownBehavior.Refuse);
            success.AllNotes = () => { }; success.ShowSuccess(new(UpdateLaunchResult.Succeeded, "1.36.0", "1.36.0") { PreviousVersion = "1.35.0" }, history, host.MediaCache);
            try
            {
                Show(success, 720, 668); await success.NotesReady; success.UpdateLayout();
                Assert.Equal(UpdateTexts.T("Notes_Heading"), Find<TextBlock>(success, "Heading").Text);
                Save(success, "termine", dark, 720, 668);
            }
            finally { success.Close(); }
            var notes = new ReleaseNotesDialog(history, host);
            try
            {
                Show(notes, 1000, 688); await notes.MediaReady; notes.UpdateLayout(); Save(notes, "nouveautes", dark, 1000, 688);
                Assert.Equal(UpdateTexts.T("Notes_Versions"), AutomationProperties.GetName(notes.VersionList));
                var items = notes.VersionList.Items.Cast<object>().OfType<ListBoxItem>().Where(i => i.Tag is UpdateVersionNotes).ToArray();
                Assert.Equal(5, items.Length); notes.VersionList.SelectedItem = items[3]; await notes.MediaReady;
                Assert.Equal("1.35.1", ((UpdateVersionNotes)((ListBoxItem)notes.VersionList.SelectedItem!).Tag!).Version);
                notes.VersionList.SelectedItem = items[0]; await notes.MediaReady;
            }
            finally { notes.Close(); }
            var panelOwner = new Window(); var panel = new SuccessNotesPanel(panelOwner, history.InstalledNotes, host.MediaCache); panelOwner.Content = panel;
            Show(panelOwner, 720, 600); await panel.Ready; Assert.False(panel.AutoAdvance); panel.Go(1); Assert.Equal(1, panel.Index);
            panelOwner.Close(); Assert.False(panel.AutoAdvance);
            var textOwner = new Window(); var text = new SuccessNotesPanel(textOwner, UpdateNotes.Parse("### Corrections\n- **Correction.** Le texte reste disponible."), host.MediaCache); textOwner.Content = text;
            Show(textOwner, 720, 600); await text.Ready; Assert.False(text.HasSlides); Assert.False(text.AutoAdvance); textOwner.Close();
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture; UpdateTexts.AppName = name; UpdateTexts.Configure(null); InstallationMotion.Reduced = motion;
#if MUE_WPF
            MueStyles.SetTheme(Application.Current, previous);
#else
            app.RequestedThemeVariant = previous;
#endif
        }
    }
    private static async Task MeasureAsync()
    {
        if (Environment.GetEnvironmentVariable("MUE_NEWS_MEASURE") != "1") return;
        var motion = InstallationMotion.Reduced; InstallationMotion.Reduced = () => false;
        var owner = new Window(); var cache = SeedCache(); var media = new ReleaseMedia(owner, new("https://media.test/drop.gif", "Animation"), cache) { Height = 330 }; owner.Content = media;
        try
        {
            Show(owner, 720, 500); await media.Ready; await PumpDelayAsync(1000);
            Assert.True(media.IsAnimationRunning, "Timer: " + media.Diagnostics);
            Assert.True(media.RenderedFrames > 1, "Trames: " + media.Diagnostics);
            using var process = Process.GetCurrentProcess(); var results = new List<string>();
            foreach (var phase in new[] { "gif", "reduit", "masque" })
            {
                if (phase == "reduit") InstallationMotion.Reduced = () => true;
                if (phase == "masque") owner.Hide();
                await PumpDelayAsync(200); process.Refresh(); var start = process.TotalProcessorTime; var clock = Stopwatch.StartNew(); await PumpDelayAsync(4000); process.Refresh();
                var core = (process.TotalProcessorTime - start).TotalMilliseconds / clock.Elapsed.TotalMilliseconds * 100;
                results.Add($"{phase}: {core:F2}% d’un cœur ; {core / Environment.ProcessorCount:F3}% total ({Environment.ProcessorCount} processeurs logiques)");
            }
            owner.Close(); Assert.False(media.IsAnimationRunning); var frames = media.RenderedFrames; await PumpDelayAsync(150); Assert.Equal(frames, media.RenderedFrames); Directory.CreateDirectory(Output); File.WriteAllLines(Path.Combine(Output, Framework + "-processeur.txt"), results);
        }
        finally { owner.Close(); InstallationMotion.Reduced = motion; }
    }
    private static async Task CheckFallbackAsync()
    {
        var store = new MemoryUpdatePendingStore { ExpectedVersion = "2.0.0" };
        using var updates = new UpdateService(new FakeUpdateBackend { CurrentVersion = "2.0.0" }, new() { PendingStore = store });
        var owner = new Window(); owner.Show(); var previous = UpdatesDialog.OpenLink; string? opened = null;
        UpdatesDialog.OpenLink = url => opened = url;
        try
        {
            void ClickAndClose()
            {
                var success = owner.OwnedWindows.Cast<Window>().OfType<UpdateBlockersDialog>().Single();
                try
                {
                    var button = Find<Button>(success, "PostponeButton");
#if MUE_WPF
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
#else
                    button.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
#endif
                }
                finally { success.Close(); }
            }
#if MUE_WPF
            _ = owner.Dispatcher.BeginInvoke(ClickAndClose);
#endif
            var pending = UpdatesDialog.HandleLaunchAsync(updates, new NotesHost(), owner);
#if !MUE_WPF
            ClickAndClose();
#endif
            await pending; Assert.Equal("https://example.test/releases/2.0.0", opened);
        }
        finally { UpdatesDialog.OpenLink = previous; owner.Close(); }
    }
    private static async Task PumpDelayAsync(int milliseconds)
    {
#if MUE_WPF
        await Task.Delay(milliseconds);
#else
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < milliseconds)
        {
            await Task.Delay(20);
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            global::Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
#endif
    }
    private static void Show(Window window, int width, int height)
    {
#if MUE_WPF
        window.WindowStyle = WindowStyle.None; window.SizeToContent = SizeToContent.WidthAndHeight; var root = (FrameworkElement)window.Content; root.Width = width; root.Height = height;
#else
        window.Width = width; window.Height = height;
#endif
        window.Show(); window.UpdateLayout();
    }
    private static T Find<T>(Window window, string name) where T :
#if MUE_WPF
        FrameworkElement => (T)window.FindName(name);
#else
        Control => window.FindControl<T>(name)!;
#endif
    private static void Save(Window window, string screen, bool dark, int width, int height)
    {
        Directory.CreateDirectory(Output); var file = Path.Combine(Output, $"{Framework}-{screen}-{(dark ? "sombre" : "clair")}-fr.png");
#if MUE_WPF
        var root = (FrameworkElement)window.Content; var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(root);
        using var stream = File.Create(file); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); encoder.Save(stream);
#else
        using var bitmap = new global::Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96)); bitmap.Render(window); bitmap.Save(file, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
#endif
        var footer = Find<Border>(window, "Footer");
#if MUE_WPF
        Assert.InRange(footer.TranslatePoint(new Point(), (FrameworkElement)window.Content).Y + footer.ActualHeight, height - 2, height + 1);
#else
        Assert.InRange(footer.TranslatePoint(default, window)!.Value.Y + footer.Bounds.Height, height - 2, height + 1);
#endif
    }
    private sealed class NotesHost : IUpdateDialogHost
    {
        public UpdateMediaCache? MediaCache { get; init; }
        public IUpdateLog Log => new SilentUpdateLog(); public IUpdateBlockerClassifier Classifier => new ProgramClassifier(); public IUpdateBlockerFinder Finder => throw new InvalidOperationException();
        public bool IsExiting => false; public string LatestReleasePage => "https://example.test/releases"; public string ReleasePage(string version) => "https://example.test/releases/" + version;
        public Task<UpdatePreparationCheck> CheckAsync(object owner, CancellationToken token) => throw new InvalidOperationException(); public Task<bool> PrepareAsync(object owner, CancellationToken token) => throw new InvalidOperationException();
        public void BeforeApply() { } public void ApplyFailed() { } public void ExitAfterApply() { } public void ShowError(string message, object owner) { }
    }
}
