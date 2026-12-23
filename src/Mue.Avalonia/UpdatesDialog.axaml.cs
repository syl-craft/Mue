using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;

namespace Mue.Avalonia;

public partial class UpdatesDialog : Window
{
    /// <summary>À appeler une fois au démarrage sur le thread UI, après ouverture de la fenêtre propriétaire.</summary>
    public static Task<UpdateLaunchOutcome> HandleLaunchAsync(UpdateService updates, IUpdateDialogHost host, Window owner)
        => HandleLaunchAsync(updates, host, owner, new UpdatesDialogOptions());

    public static async Task<UpdateLaunchOutcome> HandleLaunchAsync(UpdateService updates, IUpdateDialogHost host, Window owner, UpdatesDialogOptions options)
    {
        var outcome = updates.LastLaunch ?? updates.VerifyLaunch();
        if (outcome.Result == UpdateLaunchResult.Succeeded)
        {
            if (!options.ShowSuccessWindow || !owner.IsVisible) return outcome;
            var history = await updates.GetHistoryAsync(outcome, host.NotesSource);
            if (!owner.IsVisible) return outcome;
            var success = new UpdateBlockersDialog(updates.BlockerQuery, new([]), host, UpdateShutdownBehavior.Refuse)
            { ApplicationIcon = options.ApplicationIcon };
            success.AllNotes = () =>
            {
                if (history.Versions.Count == 0) { OpenLink(host.ReleasePage(outcome.CurrentVersion.TrimStart('v'))); return; }
                var notes = new ReleaseNotesDialog(history, host);
                _ = notes.ShowDialog<bool?>(success);
            };
            success.ShowSuccess(outcome, history, host.MediaCache);
            await success.ShowDialog<bool?>(owner);
            return outcome;
        }
        var diagnosis = await updates.GetRollbackDiagnosisAsync(host);
        if (diagnosis == null || !owner.IsVisible) return outcome;
        var dialog = new UpdateBlockersDialog(updates.BlockerQuery, diagnosis.Scan, host, UpdateShutdownBehavior.Refuse)
        { Diagnosis = diagnosis, ApplicationIcon = options.ApplicationIcon, RetryWhenResolved = true };
        if (await dialog.ShowDialog<bool?>(owner) != true) return diagnosis.Launch;
        var retry = new UpdatesDialog(updates, host, options);
        retry.Show(owner);
        await updates.CheckAsync();
        if (retry.IsVisible) await retry.InstallAsync();
        return diagnosis.Launch;
    }

    private readonly UpdateService _updates;
    private readonly IUpdateDialogHost _host;
    private readonly Func<UpdateBlockersDialog, Task<bool?>> _showBlockers;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly CancellationTokenSource _lifetime = new();
    private UpdateNotes? _renderedNotes;
    private bool _preparing;
    private bool _installing;
    private bool _closed;
    private readonly bool _separateInstallStep;
    private readonly bool _customShowBlockers;
    private UpdatesDialogOptions _options = new();

    public UpdatesDialog(UpdateService updates, IUpdateDialogHost host,
        Func<UpdateBlockersDialog, Task<bool?>>? showBlockers = null)
    {
        InitializeComponent();
        _updates = updates;
        _host = host;
        _customShowBlockers = showBlockers != null;
        _showBlockers = showBlockers ?? (dialog => dialog.ShowDialog<bool?>(this));
        DataContext = updates;
        _updates.PropertyChanged += Updates_Changed;
        _clock.Tick += Clock_Tick;
        _clock.Start();
        Closed += (_, _) =>
        {
            _closed = true;
            _lifetime.Cancel();
            _updates.PropertyChanged -= Updates_Changed;
            _clock.Stop();
            _clock.Tick -= Clock_Tick;
        };
        NameCreditLink();
        UpdateTexts.LanguageChanged += CreditLanguageChanged;
        Closed += (_, _) => UpdateTexts.LanguageChanged -= CreditLanguageChanged;
        // La plume suit le fond réellement dessiné du pied : thème, palette de l'hôte remplacée, variante.
        Footer.PropertyChanged += (_, e) => { if (e.Property == Border.BackgroundProperty) PaintCreditFeather(); };
        Opened += (_, _) => PaintCreditFeather();
        ActualThemeVariantChanged += (_, _) => PaintCreditFeather();
        RefreshDisplay();
    }

    /// <summary>Surcharge de la 0.4.0 : le constructeur 0.3.0 reste inchangé.</summary>
    public UpdatesDialog(UpdateService updates, IUpdateDialogHost host, UpdatesDialogOptions options)
        : this(updates, host, options.ShowBlockers)
    {
        _options = options;
        _separateInstallStep = options.SeparateInstallStep;
        CreditLink.IsVisible = options.ShowCredit;
        RefreshDisplay();
    }

    private void Clock_Tick(object? sender, EventArgs e) => LastChecked.Text = _updates.LastChecked;
    private void Updates_Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(RefreshDisplay); return; }
        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        if (_closed) return;
        InstallButton.Content = UpdateTexts.T(_updates.Presentation.PrimaryKey == "Common_Close" ? "Update_CloseWindow" : _updates.Presentation.PrimaryKey);
        // En deux étapes, une version disponible se télécharge d'abord : « Download » au lieu de « Download and install ».
        if (_separateInstallStep && _updates.State == UpdateState.Available) InstallButton.Content = UpdateTexts.T("Update_Download");
        SecondaryButton.Content = UpdateTexts.T(_updates.Presentation.SecondaryKey == "Common_Close" ? "Update_CloseWindow" : _updates.Presentation.SecondaryKey);
        if (_updates.State == UpdateState.Checking) SetPreparationSummary(null);
        InstallButton.Bind(ThemeProperty, new DynamicResourceExtension(_updates.PrimaryAccent ? "PrimaryButton" : "SecondaryButton"));
        StateLabel.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension(_updates.State == UpdateState.Failed ? "Brush.Danger" : "Brush.TextLabel"));
        StatusBanner.Bind(Border.BackgroundProperty, new DynamicResourceExtension(_updates.State switch
        {
            UpdateState.Ready => "Brush.AccentTint",
            UpdateState.Failed => "Brush.DangerSurface",
            _ => "Brush.SurfaceCard",
        }));
        StatusBanner.Bind(Border.BorderBrushProperty, new DynamicResourceExtension(_updates.State switch
        {
            UpdateState.Ready => "Brush.AccentBorderSoft",
            UpdateState.Failed => "Brush.DangerBorder",
            _ => "Brush.Border",
        }));
        RenderNotes();
    }

    private void SetPreparationSummary(string? summary)
    {
        PreparationSummary.Text = summary;
        PreparationSummary.IsVisible = summary != null;
    }

    private void RenderNotes()
    {
        if (ReferenceEquals(_renderedNotes, _updates.ParsedNotes)) return;
        _renderedNotes = _updates.ParsedNotes;
        NotesBlocks.Children.Clear();
        foreach (var block in _renderedNotes.Blocks)
        {
            var text = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                Margin = new Thickness(block.Kind == UpdateNoteKind.Bullet ? 18 + block.Indent * 6 : 0,
                    block.Kind is UpdateNoteKind.Heading or UpdateNoteKind.Subheading ? 10 : 0, 8, 6),
            };
            if (block.Kind is UpdateNoteKind.Heading or UpdateNoteKind.Subheading) text.FontWeight = FontWeight.SemiBold;
            var inlines = new InlineCollection();
            if (block.Kind == UpdateNoteKind.Bullet) inlines.Add(new Run("•  "));
            foreach (var inline in block.Inlines)
            {
                var run = new Run(inline.Text);
                if (inline.Kind == UpdateInlineKind.Bold) run.FontWeight = FontWeight.SemiBold;
                if (inline.Kind == UpdateInlineKind.Italic) run.FontStyle = FontStyle.Italic;
                if (inline.Kind == UpdateInlineKind.Code) run.FontFamily = new FontFamily("Consolas");
                inlines.Add(run);
            }
            text.Inlines = inlines;
            NotesBlocks.Children.Add(text);
        }
    }

    private async void Secondary_Click(object? sender, RoutedEventArgs e) => await ExecuteAsync(_updates.Presentation.Secondary);
    private async void Primary_Click(object? sender, RoutedEventArgs e) => await ExecuteAsync(_updates.Presentation.Primary);
    private async Task ExecuteAsync(UpdateAction action)
    {
        switch (action)
        {
            case UpdateAction.Check: await _updates.CheckAsync(); break;
            case UpdateAction.Close: Close(); break;
            case UpdateAction.Stop: _updates.CancelDownload(); break;
            case UpdateAction.Install: await InstallAsync(); break;
            case UpdateAction.DownloadLatest: OpenReleasePage(_host.LatestReleasePage); break;
        }
    }

    /// <summary>Ouverture du lien de crédit ; remplacée par les tests pour ne pas lancer de navigateur.</summary>
    internal static Action<string> OpenLink { get; set; } = url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    private void Credit_Click(object? sender, RoutedEventArgs e)
    {
        try { OpenLink(UpdateCredit.Url); }
        catch (Exception ex) { _host.Log.Warn(ex, "Cannot open the Mue page"); }
    }

    private void CreditLanguageChanged(object? sender, EventArgs e) => Dispatcher.UIThread.Post(NameCreditLink);

    /// <summary>Nom annoncé par les lecteurs d'écran : le texte traduit et l'adresse ouverte.</summary>
    private void NameCreditLink() =>
        AutomationProperties.SetName(CreditLink, $"{UpdateTexts.T("Update_Credit")}, {UpdateCredit.Url.Replace("https://", "")}");

    /// <summary>Plume lisible sur le pied réellement dessiné (WCAG 1.4.11, 3:1) : tons du logo sur fond sombre, tons foncés sur fond clair.</summary>
    internal void PaintCreditFeather()
    {
        var footer = Footer.Background as ISolidColorBrush;
        var (dark, light) = CreditFeatherColors(footer?.Color ?? Colors.White);
        Resources["Mue.Credit.FeatherDark"] = new SolidColorBrush(dark);
        Resources["Mue.Credit.FeatherLight"] = new SolidColorBrush(light);
    }

    internal static (Color Dark, Color Light) CreditFeatherColors(Color background)
    {
        var luminance = (0.2126 * background.R + 0.7152 * background.G + 0.0722 * background.B) / 255;
        return luminance < 0.5
            ? (Color.FromRgb(0xD9, 0x77, 0x1A), Color.FromRgb(0xF0, 0xA2, 0x3A))
            : (Color.FromRgb(0xB3, 0x5C, 0x0A), Color.FromRgb(0xC9, 0x70, 0x0F));
    }

    private void GitHub_Click(object? sender, RoutedEventArgs e) =>
        OpenReleasePage(_host.ReleasePage((_updates.Release?.Version ?? _updates.CurrentVersion).TrimStart('v')));

    private void OpenReleasePage(string page)
    {
        try { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true }); }
        catch (Exception ex) { _host.Log.Warn(ex, "Cannot open release page"); _host.ShowError(ex.Message, this); }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_preparing && !_host.IsExiting) e.Cancel = true;
        if (!e.Cancel) _updates.CancelDownload();
        base.OnClosing(e);
    }

    internal async Task InstallAsync()
    {
        if (_installing || _closed) return;
        _installing = true;
        try
        {
            var downloadedBefore = _updates.State == UpdateState.Ready;
            if (!await _updates.DownloadAsync() || _closed) return;
            // En deux étapes, le téléchargement s'arrête sur « New version ready » : l'installation est un second clic.
            if (_separateInstallStep && downloadedBefore == false) return;
            _preparing = true;
            _updates.BeginPreparation();
            var check = await _host.CheckAsync(this, _lifetime.Token);
            SetPreparationSummary(check.Summary);
            if (!check.CanContinue) return;
            if (!_customShowBlockers && IsVisible)
            {
                var flow = new UpdateBlockersDialog(_updates.BlockerQuery, new([]), _host, _updates.ShutdownBehavior, summary: check.Summary)
                { CurrentVersion = _updates.CurrentVersion, TargetVersion = _updates.NewVersion, ApplicationIcon = _options.ApplicationIcon };
                flow.ContinueInstallation = async () =>
                {
                    try
                    {
                        var final = await Task.Run(() => _host.Finder.Find(_updates.BlockerQuery, _host.Classifier, enrich: false));
                        if (UpdateBlockers.HasUnacceptedBlockers(final.Blockers, _updates.ShutdownBehavior, flow.IgnoredBlockers))
                            throw new IOException(UpdateTexts.T("Update_LockError"));
                        if (!await _host.PrepareAsync(flow, _lifetime.Token)) return false;
                        _lifetime.Token.ThrowIfCancellationRequested();
                        await flow.ShowInstallationStepAsync(2);
                        _host.BeforeApply();
                        try { _updates.Apply(); }
                        catch { _host.ApplyFailed(); throw; }
                        _host.ExitAfterApply();
                        return true;
                    }
                    catch (OperationCanceledException) { return false; }
                    catch (Exception ex) { flow.MarkInstallationFailed(); _host.Log.Warn(ex, "Cannot apply update"); _host.ShowError(ex.Message, flow); return false; }
                };
                flow.Opened += async (_, _) => await flow.RetryAsync();
                await flow.ShowDialog<bool?>(this);
                return;
            }
            var scan = await Task.Run(() => _host.Finder.Find(_updates.BlockerQuery, _host.Classifier), _lifetime.Token);
            IReadOnlySet<(int Pid, long Started)> ignored = new HashSet<(int Pid, long Started)>();
            if (scan.Blockers.Count > 0 || check.Summary != null)
            {
                var dialog = new UpdateBlockersDialog(_updates.BlockerQuery, scan, _host,
                    _updates.ShutdownBehavior, summary: check.Summary)
                { CurrentVersion = _updates.CurrentVersion, TargetVersion = _updates.NewVersion, ApplicationIcon = _options.ApplicationIcon };
                if (await _showBlockers(dialog) != true) return;
                ignored = dialog.IgnoredBlockers;
            }
            // Le contrôle final reste sans enrichissement ; l'installeur arbitre ensuite le remplacement.
            var finalScan = await Task.Run(() => _host.Finder.Find(_updates.BlockerQuery, _host.Classifier, enrich: false), _lifetime.Token);
            if (UpdateBlockers.HasUnacceptedBlockers(finalScan.Blockers, _updates.ShutdownBehavior, ignored)) throw new IOException(UpdateTexts.T("Update_LockError"));
            if (!await _host.PrepareAsync(this, _lifetime.Token)) return;
            _lifetime.Token.ThrowIfCancellationRequested();
            _host.BeforeApply();
            try { _updates.Apply(); }
            catch { _host.ApplyFailed(); throw; }
            _host.ExitAfterApply();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _host.Log.Warn(ex, "Cannot apply update"); _host.ShowError(ex.Message, this); }
        finally
        {
            _updates.CancelPreparation();
            _preparing = false;
            _installing = false;
        }
    }
}
