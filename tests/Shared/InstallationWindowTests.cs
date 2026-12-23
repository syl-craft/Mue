using System.Globalization;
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
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Automation;
using Avalonia.VisualTree;
namespace Mue.Avalonia.Tests;
#endif

// Mêmes scénarios, assertions et données pour les deux adaptateurs.
public sealed class InstallationWindowTests
{
#if MUE_WPF
    [Theory]
    [InlineData(false,1d)] [InlineData(true,1d)]
    [InlineData(false,1.25)] [InlineData(true,1.25)]
    [InlineData(false,1.5)] [InlineData(true,1.5)]
    public Task CaptureRedesign(bool dark,double scale) => WpfTestHost.Run(()=>CaptureScenarios(dark,scale));
#else
    [AvaloniaTheory]
    [InlineData(false, 1d)]
    [InlineData(true, 1d)]
    [InlineData(false, 1.25)]
    [InlineData(true, 1.25)]
    [InlineData(false, 1.5)]
    [InlineData(true, 1.5)]
    public void CaptureRedesign(bool dark, double scale) => CaptureScenarios(dark, scale);
#endif
#if MUE_WPF
    [Fact]
    public Task ReducedMotionUsesFinalValues() => WpfTestHost.Run(CheckMotion);
    [Fact]
    public Task SuccessOptionAndConsumedVerificationAreRespected() => WpfTestHost.Run(()=>WpfTestHost.Pump(CheckSuccessAsync()));
#else
    [AvaloniaFact]
    public void ReducedMotionUsesFinalValues() => CheckMotion();
    [AvaloniaFact]
    public Task SuccessOptionAndConsumedVerificationAreRespected() => CheckSuccessAsync();
#endif
#if MUE_WPF
    [Fact]
    public Task RollbackRetryClosesAnUncheckedCulprit() => WpfTestHost.Run(()=>WpfTestHost.Pump(CheckRollbackAsync()));
#else
    [AvaloniaFact]
    public Task RollbackRetryClosesAnUncheckedCulprit() => CheckRollbackAsync();
#endif
    private static async Task CheckRollbackAsync()
    {
        var b = new UpdateBlocker { Name = "Terminal", Pid = 1, Started = 100, Reason = UpdateBlockerReason.WorkingDirectory };
        var attempts = 0;
        var dialog = new UpdateBlockersDialog(UpdateBlockerQuery.ForDirectory("fixture"), new([b]), new CaptureHost(), UpdateShutdownBehavior.Refuse,
            refresh: () => Task.FromResult(new UpdateBlockerScan([])), close: (_, _) => { attempts++; return Task.FromResult(UpdateBlockerCloseResult.Closed); })
        { WaitForRelaunch = _ => Task.CompletedTask, RetryWhenResolved = true, Diagnosis = new(new(UpdateLaunchResult.RolledBack, "3.0", "2.0"), UpdateRollbackCause.FilesInUse, new([b])) };
        try
        {
#if MUE_WPF
            WpfTestHost.Show(dialog,window=> {Assert.True(Find<Button>(window,"CloseButton").IsEnabled);WpfTestHost.Pump(window.CloseSelectedAsync());});
#else
            dialog.Show(); Assert.True(Find<Button>(dialog, "CloseButton").IsEnabled); await dialog.CloseSelectedAsync();
#endif
            Assert.True(dialog.Accepted); Assert.Equal(1, attempts); Assert.Equal(UpdateBlockerState.Closed, b.State);
        }
        finally { dialog.Close(); }
        await Task.CompletedTask;
    }
    private static void CheckMotion()
    {
        var previous = InstallationMotion.Reduced;
        try
        {
            InstallationMotion.Reduced = () => true;
#if MUE_WPF
            var arc=new System.Windows.Shapes.Ellipse();
#else
            var arc = new global::Avalonia.Controls.Shapes.Ellipse();
#endif
            InstallationMotion.Progress(arc, 22d); Assert.Equal(22d, arc.StrokeDashOffset);
            var dot = new Border(); using var spin = InstallationMotion.Spin(dot, .9); InstallationMotion.Eject(dot, 46, 0); Assert.Equal(0d, dot.Opacity);
            InstallationMotion.Restore(dot); Assert.Equal(1d, dot.Opacity);
            using var breathe = InstallationMotion.Breathe(dot); Assert.Equal(1d, dot.Opacity);
            InstallationMotion.Reduced = () => false; InstallationMotion.Progress(arc, 10d);
#if MUE_WPF
            Assert.True(arc.HasAnimatedProperties);
#else
            Assert.NotEmpty(arc.Transitions!);
#endif
            InstallationMotion.FinishAll(); InstallationMotion.Reduced = () => true; InstallationMotion.Progress(arc, 10d); Assert.Equal(10d, arc.StrokeDashOffset);
        }
        finally { InstallationMotion.FinishAll(); InstallationMotion.Reduced = previous; }
    }
    private static async Task CheckSuccessAsync()
    {
        var store = new MemoryUpdatePendingStore { ExpectedVersion = "3.0", Installation = new("2.0", "3.0", DateTimeOffset.UtcNow.AddSeconds(-11), "- A real release note") };
        using var service = new UpdateService(new FakeUpdateBackend { CurrentVersion = "3.0" }, new() { PendingStore = store });
        var outcome = service.VerifyLaunch(); var owner = new Window(); owner.Show();
        var oldLink = UpdatesDialog.OpenLink; string? opened = null; UpdatesDialog.OpenLink = url => opened = url;
        try
        {
            var options = new UpdatesDialogOptions { ShowSuccessWindow = false };
            Assert.Equal(outcome, await UpdatesDialog.HandleLaunchAsync(service, new CaptureHost(), owner, options));
            Assert.Empty(owner.OwnedWindows.Cast<Window>());
#if MUE_WPF
            _ = owner.Dispatcher.BeginInvoke(()=>CheckAndClose(owner.OwnedWindows.Cast<Window>().OfType<UpdateBlockersDialog>().Single()));
#endif
            var pending = UpdatesDialog.HandleLaunchAsync(service, new CaptureHost(), owner, new UpdatesDialogOptions());
#if !MUE_WPF
            CheckAndClose(owner.OwnedWindows.OfType<UpdateBlockersDialog>().Single());
#endif
            Assert.Equal(UpdateLaunchResult.Succeeded, (await pending).Result);
            Assert.Null(opened);
            void CheckAndClose(UpdateBlockersDialog window)
            {
                Assert.Equal(UpdateInstallationPhase.Succeeded, window.Presentation.Phase);
                Assert.Contains("3.0", window.Title);
                var notes = Find<Button>(window, "PostponeButton"); Assert.False(notes.IsCancel); Assert.True(Find<Button>(window, "CloseButton").IsCancel);
#if MUE_WPF
                _ = window.Dispatcher.BeginInvoke(() => window.OwnedWindows.Cast<Window>().OfType<ReleaseNotesDialog>().Single().Close());
#endif
                notes.RaiseEvent(new
#if MUE_WPF
                    System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent)
#else
                    global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)
#endif
                );
#if !MUE_WPF
                window.OwnedWindows.OfType<ReleaseNotesDialog>().Single().Close();
#endif
                Assert.True(window.IsVisible); window.Close();
            }
        }
        finally { UpdatesDialog.OpenLink = oldLink; owner.Close(); }
    }
    private static void CaptureScenarios(bool dark, double scale)
    {
        var culture = CultureInfo.CurrentUICulture; var name = UpdateTexts.AppName;
        var previousMotion = InstallationMotion.Reduced;
#if MUE_WPF
        var previous=MueStyles.Theme;
#else
        var app = Application.Current!; var previous = app.RequestedThemeVariant;
#endif
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR"); UpdateTexts.AppName = "Notebook"; UpdateTexts.Configure(null); InstallationMotion.Reduced = () => true;
#if MUE_WPF
            MueStyles.SetTheme(Application.Current,dark?MueTheme.Dark:MueTheme.Light);
#else
            app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
#endif
            foreach (var phase in new[] { "recherche", "a-fermer", "fermeture", "relance", "installation", "installe", "echec" })
            {
                var blockers = Data(); if (phase == "echec") blockers = [blockers[4]]; var host = new CaptureHost();
                var dialog = new UpdateBlockersDialog(UpdateBlockerQuery.ForDirectory("fixture"), new(blockers), host, UpdateShutdownBehavior.Refuse,
                    refresh: () => Task.FromResult(new UpdateBlockerScan(blockers)), close: (_, _) => Task.FromResult(UpdateBlockerCloseResult.Closed))
                { CurrentVersion = "2.3.0", TargetVersion = "2.4.0" };
                try
                {
#if MUE_WPF
                    // Capture de la zone cliente comme l'outil --capture du dépôt ; chrome système exclu.
                    dialog.SizeToContent=SizeToContent.WidthAndHeight;dialog.WindowStyle=WindowStyle.None;
                    var root=(FrameworkElement)dialog.Content;root.Width=720;root.Height=628;dialog.Show();dialog.UpdateLayout();
#else
                    dialog.Width = 720; dialog.Height = 628; dialog.Show(); dialog.UpdateLayout();
#endif
                    var p = new UpdateInstallationPresentation(UpdateInstallationPhase.Blockers, "2.3.0", "2.4.0", Selected: 6, Total: 6);
                    if (phase == "recherche") p = p with { Phase = UpdateInstallationPhase.Searching };
                    if (phase == "fermeture") { for (var i = 0; i < 3; i++) blockers[i].State = UpdateBlockerState.Closed; blockers[3].State = UpdateBlockerState.Closing; p = p with { Phase = UpdateInstallationPhase.Closing, Closed = 3 }; }
                    if (phase == "relance") { for (var i = 1; i < 6; i++) blockers[i].State = UpdateBlockerState.Closed; blockers[0].RelaunchedBy = "Codex"; p = p with { Phase = UpdateInstallationPhase.Closing, Closed = 5 }; }
                    if (phase == "installation") p = p with { Phase = UpdateInstallationPhase.Installing, Step = 2 };
                    if (phase == "installe") { dialog.AllNotes = () => { }; dialog.ShowSuccess(new(UpdateLaunchResult.Succeeded, "2.4.0", "2.4.0") { PreviousVersion = "2.3.0", Duration = TimeSpan.FromSeconds(11), Notes = "- La recherche répond au clavier et à la souris.\n- Un bandeau confirme chaque lancement.\n- Le bouton Parcourir est visible." }); p = p with { Phase = UpdateInstallationPhase.Succeeded, Duration = TimeSpan.FromSeconds(11) }; }
                    if (phase == "echec") { dialog.Diagnosis = new(new(UpdateLaunchResult.RolledBack, "2.4.0", "2.3.0"), UpdateRollbackCause.FilesInUse, new(blockers)); p = p with { Phase = UpdateInstallationPhase.Failed }; }
                    dialog.Preview(p);
                    var retry = Find<Button>(dialog, "RetryButton"); Assert.Equal(UpdateTexts.T("Install_SearchAgain"), AutomationProperties.GetName(retry));
                    Assert.Equal(phase == "installe" ? UpdateTexts.T("Notes_Heading") : p.Title, Find<TextBlock>(dialog, "Heading").Text);
                    Assert.Equal(p.Busy ? p.BusyLabel : Find<Button>(dialog, "CloseButton").Content, Find<Button>(dialog, "CloseButton").Content);
                    Assert.Equal(!p.Busy, Find<Button>(dialog, "CloseButton").IsEnabled);
                    Save(dialog, phase, dark, scale);
                }
                finally { dialog.Close(); }
            }
        }
        finally
        {
            InstallationMotion.Reduced = previousMotion; UpdateTexts.AppName = name; CultureInfo.CurrentUICulture = culture; UpdateTexts.Configure(null);
#if MUE_WPF
            MueStyles.SetTheme(Application.Current,previous);
#else
            app.RequestedThemeVariant = previous;
#endif
        }
    }
    private static UpdateBlocker[] Data() => new[] { "codex", "codex", "Claude Code", "Claude Code", "Terminal Control", "FarmDeck" }.Select((name, i) => new UpdateBlocker
    { Pid = 1000 + i, Started = DateTime.Today.AddHours(11).ToFileTimeUtc(), Name = name, IsRelay = i < 4, ParentName = i < 2 ? "Codex" : i < 4 ? "Claude" : null, Selected = true, Reason = i < 4 ? UpdateBlockerReason.OpenFile : UpdateBlockerReason.WorkingDirectory }).ToArray();
    private static T Find<T>(Window window, string name) where T :
#if MUE_WPF
        FrameworkElement => (T)window.FindName(name);
#else
        Control => window.FindControl<T>(name) ?? throw new InvalidOperationException(name);
#endif
    private static void Save(Window window, string state, bool dark, double scale)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory); while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Mue.sln"))) directory = directory.Parent;
        var folder = Path.Combine(directory!.FullName, "artifacts", "redesign",
#if MUE_WPF
            "wpf",
#else
            "avalonia",
#endif
            "net" + Environment.Version.Major, $"{(dark ? "sombre" : "clair")}-{scale.ToString("0.##", CultureInfo.InvariantCulture)}"); Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, state + ".png");
#if MUE_WPF
        window.UpdateLayout();var root=(FrameworkElement)window.Content;var bitmap=new RenderTargetBitmap((int)Math.Round(root.ActualWidth*scale),(int)Math.Round(root.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);bitmap.Render(root);
        using var stream=File.Create(file);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));encoder.Save(stream);
        var footer=Find<Border>(window,"Footer");Assert.True(footer.ActualHeight>0);Assert.True(footer.TranslatePoint(new Point(),root).Y+footer.ActualHeight<=628.1);
#else
        window.UpdateLayout();
        using var bitmap = new global::Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)(720 * scale), (int)(628 * scale)), new Vector(96 * scale, 96 * scale)); bitmap.Render(window); bitmap.Save(file, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        var footer = Find<Border>(window, "Footer"); Assert.True(footer.Bounds.Height > 0); Assert.True(footer.TranslatePoint(default, window)!.Value.Y + footer.Bounds.Height <= 628.1);
#endif
    }
    private sealed class CaptureHost : IUpdateDialogHost
    {
        public IUpdateLog Log { get; } = new SilentUpdateLog(); public IUpdateBlockerClassifier Classifier { get; } = new ProgramClassifier(); public IUpdateBlockerFinder Finder => throw new InvalidOperationException("Fixture must inject operations");
        public bool IsExiting => false; public string LatestReleasePage => "unused"; public string ReleasePage(string version) => "unused";
        public Task<UpdatePreparationCheck> CheckAsync(object owner, CancellationToken token) => throw new InvalidOperationException(); public Task<bool> PrepareAsync(object owner, CancellationToken token) => throw new InvalidOperationException();
        public void BeforeApply() => throw new InvalidOperationException(); public void ApplyFailed() => throw new InvalidOperationException(); public void ExitAfterApply() => throw new InvalidOperationException(); public void ShowError(string message, object owner) => throw new InvalidOperationException();
    }
}
