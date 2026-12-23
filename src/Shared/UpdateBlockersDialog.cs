#if MUE_WPF
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Mue.Wpf;
#else
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Mue.Avalonia;
#endif
public partial class UpdateBlockersDialog : Window
{
    private readonly UpdateBlockerResolution _resolution = new();
    private readonly List<UpdateBlocker> _history = [];
    private readonly InstallationView _view;
    private readonly Func<Task<UpdateBlockerScan>> _refresh;
    private readonly Func<UpdateBlocker, bool, Task<UpdateBlockerCloseResult>> _close;
    private readonly IUpdateLog _log;
    private readonly Func<bool> _isExiting;
    private readonly UpdateShutdownBehavior _shutdownBehavior;
    private readonly bool _requiresConfirmation;
    private readonly HashSet<(int Pid, long Started)> _ignored = [];
    private readonly HashSet<(int Pid, long Started)> _remaining = [];
    private IReadOnlyList<UpdateBlocker> _blockers = [];
    private bool _working, _closed, _scanIncomplete, _closing, _installing;
    internal bool RetryWhenResolved { get; set; }

    private int _selected;
    private UpdateRollbackDiagnosis? _diagnosis;
    private UpdateLaunchOutcome? _success;
    private int _step = 1;
    private bool _stepFailed;
    private string _currentVersion = "", _targetVersion = "";
    private bool _reduced = InstallationMotion.Reduced();
#if MUE_WPF
    private readonly System.Windows.Threading.DispatcherTimer _motionClock = new()
    {
        Interval = TimeSpan.FromMilliseconds(500)
    };
#else
    private readonly global::Avalonia.Threading.DispatcherTimer _motionClock = new()
    {
        Interval = TimeSpan.FromMilliseconds(500)
    };
#endif
    internal Func<IReadOnlyList<UpdateBlocker>, Task> WaitForRelaunch { get; set; } = blockers => Task.Delay(blockers.Any(b => b.IsRelay) ? 2500 : 150);
    internal Func<Task<bool>>? ContinueInstallation { get; set; }
    internal bool? Accepted { get; private set; }
    public IReadOnlySet<(int Pid, long Started)> IgnoredBlockers => _ignored;
    internal IReadOnlyList<UpdateBlocker> DisplayedBlockers => _history.Concat(_blockers).GroupBy(b => (b.Pid, b.Started)).Select(g => g.Last()).ToArray();
    private bool CanIgnore => _shutdownBehavior != UpdateShutdownBehavior.Refuse;
    private bool Confirming => (_requiresConfirmation || Diagnosis != null) && _blockers.Count == 0;

    public UpdateRollbackDiagnosis? Diagnosis
    {
        get => _diagnosis;
        set
        {
            _diagnosis = value;
            if (value != null)
            {
                _currentVersion = value.Launch.CurrentVersion;
                _targetVersion = value.Launch.ExpectedVersion ?? "";
            }

            UpdateLabels();
        }
    }

#if MUE_WPF
    private ImageSource? _applicationIcon;
    public ImageSource? ApplicationIcon
    {
        get => _applicationIcon;
        set
        {
            _applicationIcon = value;
            UpdateLabels();
        }
    }

#else
    private IImage? _applicationIcon;
    public IImage? ApplicationIcon
    {
        get => _applicationIcon;
        set
        {
            _applicationIcon = value;
            UpdateLabels();
        }
    }

#endif
    public string CurrentVersion
    {
        get => _currentVersion;
        set
        {
            _currentVersion = value;
            UpdateLabels();
        }
    }

    public string TargetVersion
    {
        get => _targetVersion;
        set
        {
            _targetVersion = value;
            UpdateLabels();
        }
    }

    internal UpdateInstallationPresentation Presentation { get; private set; } = new(UpdateInstallationPhase.Blockers);
    private Button CloseButton => _view.CloseButton;
    private Button RetryButton => _view.RetryButton;
    private Button PostponeButton => _view.PostponeButton;
    private TextBlock ErrorText => _view.ErrorText;

    public UpdateBlockersDialog(UpdateBlockerQuery query, UpdateBlockerScan scan, IUpdateDialogHost host, UpdateShutdownBehavior shutdownBehavior, Func<Task<UpdateBlockerScan>>? refresh = null, Func<UpdateBlocker, bool, Task<UpdateBlockerCloseResult>>? close = null, bool incomplete = false, string? summary = null)
    {
        InitializeComponent();
#if MUE_WPF
        MueStyles.Attach(this);
#endif
#if !MUE_WPF
        NameScope.SetNameScope(this, new NameScope());
#endif
        _view = new InstallationView(this);
        LayoutRoot.Children.Add(_view);
        _log = host.Log;
        _isExiting = () => host.IsExiting;
        _shutdownBehavior = shutdownBehavior;
        _requiresConfirmation = summary != null;
        _view.PreparationSummary.Text = summary ?? "";
        _refresh = refresh ?? (() => Task.Run(() => host.Finder.Find(query, host.Classifier)));
        _close = close ?? ((blocker, force) => host.Finder.CloseAsync(blocker, force));
        if (incomplete)
            foreach (var b in scan.Blockers.Where(b => b.Selected))
                _remaining.Add((b.Pid, b.Started));
        RetryButton.Click += async (_, _) => await RetryAsync();
        CloseButton.Click += async (_, _) => await CloseSelectedAsync();
        PostponeButton.Click += (_, _) =>
        {
            if (_success != null)
            {
                AllNotes?.Invoke();
                return;
            }

            Accepted = false;
            Close();
        };
        ShowBlockers(scan);
        _motionClock.Tick += (_, _) =>
        {
            var reduced = InstallationMotion.Reduced();
            if (reduced == _reduced)
                return;
            _reduced = reduced;
            InstallationMotion.FinishAll();
            _view.ResetMotion();
            UpdateLabels();
        };
#if MUE_WPF
        Loaded += (_, _) => _motionClock.Start();
#else
        Opened += (_, _) => _motionClock.Start();
#endif
        UpdateTexts.LanguageChanged += LanguageChanged;
        Closed += (_, _) =>
        {
            _closed = true;
            _motionClock.Stop();
            UpdateTexts.LanguageChanged -= LanguageChanged;
            foreach (var b in _blockers)
                b.PropertyChanged -= BlockerChanged;
        };
    }

#if MUE_WPF
    protected override void OnClosing(CancelEventArgs e)
#else
    protected override void OnClosing(WindowClosingEventArgs e)
#endif
    {
        if ((_working || _installing) && !_isExiting())
            e.Cancel = true;
        base.OnClosing(e);
    }

    private void LanguageChanged(object? sender, EventArgs e)
    {
        _view.InvalidateText();
        UpdateLabels();
    }

    private void BlockerChanged(object? sender, PropertyChangedEventArgs e) => UpdateLabels();
    private void ShowBlockers(UpdateBlockerScan scan)
    {
        foreach (var b in _blockers)
            b.PropertyChanged -= BlockerChanged;
        _blockers = scan.Blockers;
        _view.InvalidateText();
        _scanIncomplete = scan.Incomplete;
        _resolution.Remember(_blockers);
        foreach (var b in _blockers)
            b.PropertyChanged += BlockerChanged;
        _remaining.IntersectWith(_blockers.Select(b => (b.Pid, b.Started)));
        UpdateLabels();
    }

    private void UpdateLabels()
    {
        if (_view == null || _closed)
            return;
        var incomplete = _remaining.Count > 0;
        var selectedCount = _blockers.Count(b => b.Selected);
        Title = UpdateTexts.T(Confirming ? "Update_ConfirmTitle" : "Install_WindowTitle");
        _view.HelpText.Text = UpdateTexts.T(Confirming ? _shutdownBehavior == UpdateShutdownBehavior.Kill ? "Update_ConfirmHelpForced" : "Update_ConfirmHelpAskToQuit" : _shutdownBehavior switch
        {
            UpdateShutdownBehavior.Kill => incomplete ? "Update_IncompleteHelpForced" : "Update_BlockedHelpForced",
            UpdateShutdownBehavior.AskToQuit => incomplete ? "Update_IncompleteHelpAskToQuit" : "Update_BlockedHelpAskToQuit",
            _ => incomplete ? "Update_IncompleteHelp" : "Update_BlockedHelp"
        });
        if (Confirming && _shutdownBehavior == UpdateShutdownBehavior.Refuse)
            _view.HelpText.Text = "";
        _view.DetectionWarning.Text = UpdateTexts.T("Update_ScanIncomplete");
        InstallationUi.Visible(_view.DetectionWarning, _scanIncomplete || Diagnosis?.ScanFailed == true);
        InstallationUi.Visible(_view.ForceWarning, incomplete && !_installing);
        InstallationUi.Visible(ErrorText, !string.IsNullOrEmpty(ErrorText.Text));
        PostponeButton.IsCancel = _success == null;
        CloseButton.IsCancel = _success != null;
        PostponeButton.Content = UpdateTexts.T(Diagnosis != null ? "Update_Later" : "Update_Postpone");
        CloseButton.Content = Confirming ? UpdateTexts.T("Update_ConfirmInstall") : incomplete ? UpdateTexts.T("Update_ForceInstall") : CanIgnore && selectedCount == 0 ? UpdateTexts.T("Update_InstallIgnoring") : UpdateTexts.F("Update_CloseCount", selectedCount);
        var canIgnoreAll = CanIgnore && !_blockers.Any(b => b.Started <= 0 || b.Reason.HasFlag(UpdateBlockerReason.WorkingDirectory));
        CloseButton.IsEnabled = !_working && !_installing && (Confirming || Diagnosis != null || canIgnoreAll || incomplete || selectedCount > 0) && !_blockers.Any(b => b.RespawnLimitReached);
        if (!CanIgnore && selectedCount == 0 && !Confirming)
            CloseButton.Content = UpdateTexts.T("Install_SelectGroup");
        if (Diagnosis != null)
        {
            Title = Diagnosis.Heading;
            CloseButton.Content = Confirming ? UpdateTexts.T("Update_RetryInstallation") : incomplete ? UpdateTexts.T("Update_ForceInstall") : _blockers.Count == 1 ? UpdateTexts.F("Install_RetryOne", _blockers[0].Name) : UpdateTexts.T("Install_Retry");
        }

        var rows = DisplayedBlockers;
        var phase = _success != null ? UpdateInstallationPhase.Succeeded : _installing ? UpdateInstallationPhase.Installing : _working ? _closing ? UpdateInstallationPhase.Closing : UpdateInstallationPhase.Searching : Diagnosis != null ? UpdateInstallationPhase.Failed : UpdateInstallationPhase.Blockers;
        var closed = rows.Count(b => b.State == UpdateBlockerState.Closed && b.Selected);
        Presentation = new(phase, _currentVersion, _targetVersion, closed, Math.Max(_selected, rows.Count(b => b.Selected)), _blockers.Count, Step: _step, StepFailed: _stepFailed, Duration: _success?.Duration, HasIgnoredBlockers: _ignored.Count>0);
        _view.Show(Presentation, rows, Diagnosis, ApplicationIcon, _success == null ? null : UpdateNotes.Parse(_success.Notes));
        if (_shutdownBehavior == UpdateShutdownBehavior.Refuse && !incomplete)
            InstallationUi.Visible(_view.HelpText, false);
        InstallationUi.Visible(RetryButton, _success == null && Diagnosis == null && phase is UpdateInstallationPhase.Searching or UpdateInstallationPhase.Blockers);
        RetryButton.IsEnabled = PostponeButton.IsEnabled = !_working && !_installing;
        if (Confirming && Diagnosis == null && !_working && !_installing)
        {
            _view.Heading.Text = UpdateTexts.T("Update_ConfirmTitle");
        }

        if (_success != null)
        {
            Title = Presentation.Title;
            CloseButton.Content = UpdateTexts.T("Common_Close");
            CloseButton.IsEnabled = true;
            PostponeButton.Content = UpdateTexts.T("Install_AllNotes");
            InstallationUi.Visible(PostponeButton, AllNotes != null);
        }
        else
            InstallationUi.Visible(PostponeButton, !_installing);
    }

    private async Task CloseBatchAsync(IReadOnlyList<UpdateBlocker> blockers, bool force)
    {
        _closing = true;
        foreach (var b in blockers)
        {
            var old = _history.FindIndex(p => p.Pid == b.Pid && p.Started == b.Started);
            if (old < 0)
                _history.Add(b);
            else
                _history[old] = b;
        }

        UpdateLabels();
        // Les demandes restent concurrentes : un programme lent ne retarde pas les autres.
        await Task.WhenAll(blockers.Select(async b =>
        {
            await _resolution.CloseAsync(b, force, _close);
            _remaining.Add((b.Pid, b.Started));
        }));
    }

    private async Task RefreshAsync()
    {
        while (true)
        {
            UpdateLabels();
            var previous = _blockers.ToDictionary(b => (b.Pid, b.Started));
            foreach (var b in _blockers.Where(b => b.State == UpdateBlockerState.Idle))
                b.State = UpdateBlockerState.Checking;
            var scan = await _refresh();
            foreach (var b in scan.Blockers)
                if (previous.TryGetValue((b.Pid, b.Started), out var old))
                {
                    b.Selected = old.Selected;
                    UpdateBlockerResolution.RestoreCloseResult(b, old);
                    b.State = _remaining.Contains((b.Pid, b.Started)) ? UpdateBlockerState.Failed : UpdateBlockerState.Idle;
                }

            var renewed = _resolution.Observe(scan);
            ShowBlockers(scan);
            if (renewed.Count == 0)
            {
                if (scan.Blockers.Count == 0 && !_requiresConfirmation && (Diagnosis == null || RetryWhenResolved))
                    await AcceptAsync();
                return;
            }

            // L'état relancé est rendu avant la demande de fermeture, sans délai artificiel.
            await YieldRenderAsync();
            await CloseBatchAsync(renewed, false);
            UpdateLabels();
            await WaitForRelaunch(renewed);
        }
    }

    private static async Task YieldRenderAsync()
    {
#if MUE_WPF
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
#else
        await global::Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
        {
        }, global::Avalonia.Threading.DispatcherPriority.Background);
#endif
    }

    private async Task AcceptAsync()
    {
        if (ContinueInstallation != null)
        {
            _installing = true;
            _working = false;
            _step = 1;
            UpdateLabels();
            await YieldRenderAsync();
            try
            {
                var completed = await ContinueInstallation();
                if (_closed)
                    return;
                if (completed)
                {
                    _installing = false;
                    _working = false;
                    Accepted = true;
#if MUE_WPF
                    DialogResult = true;
#else
                    Close(true);
#endif
                    return;
                }
            }
            catch (Exception ex)
            {
                _log.Warn(ex, "Cannot apply update");
                ErrorText.Text = ex.Message;
            }

            _installing = false;
            _working = false;
            Accepted = false;
#if MUE_WPF
            DialogResult = false;
#else
            Close(false);
#endif
            return;
        }

        _working = false;
        Accepted = true;
#if MUE_WPF
        DialogResult = true;
#else
        Close(true);
#endif
    }

    internal Task RetryAsync() => RunAsync(RefreshAsync);
    internal async Task CloseSelectedAsync()
    {
        if (_success != null)
        {
            Close();
            return;
        }

        if (_working || _installing || _closed)
            return;
        if (Confirming)
        {
            await AcceptAsync();
            return;
        }

        var force = _remaining.Count > 0;
        var selected = _blockers.Where(b => force ? _remaining.Contains((b.Pid, b.Started)) : Diagnosis != null || b.Selected).ToArray();
        if (!CanIgnore && selected.Length == 0)
            return;
        _ignored.Clear();
        if (CanIgnore)
            foreach (var b in _blockers.Where(b => !b.Selected && b.Started > 0 && !b.Reason.HasFlag(UpdateBlockerReason.WorkingDirectory) && !_remaining.Contains((b.Pid, b.Started))))
                _ignored.Add((b.Pid, b.Started));
        if (selected.Length == 0)
        {
            if (!UpdateBlockers.HasUnacceptedBlockers(_blockers, _shutdownBehavior, _ignored))
                await AcceptAsync();
            return;
        }

        foreach (var b in selected)
            b.Selected = true;
        _selected = selected.Length;
        _resolution.AuthorizeGroups(_blockers, selected);
        await RunAsync(async () =>
        {
            await CloseBatchAsync(selected, force);
            UpdateLabels();
            await WaitForRelaunch(selected);
            await RefreshAsync();
            if (Diagnosis == null && CanIgnore && _blockers.Count > 0 && !UpdateBlockers.HasUnacceptedBlockers(_blockers, _shutdownBehavior, _ignored))
                await AcceptAsync();
        });
    }

    private async Task RunAsync(Func<Task> work)
    {
        if (_working || _closed || _installing)
            return;
        _working = true;
        _closing = false;
        ErrorText.Text = "";
        UpdateLabels();
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            foreach (var b in _blockers.Where(b => b.State is UpdateBlockerState.Checking or UpdateBlockerState.Closing))
                b.State = UpdateBlockerState.Failed;
            _log.Warn(ex, "Cannot resolve update locks");
            ErrorText.Text = UpdateTexts.T("Update_LockError");
        }
        finally
        {
            _working = false;
            UpdateLabels();
        }
    }

    internal void SetInstallationStep(int step)
    {
        _step = step;
        UpdateLabels();
    }

    internal async Task ShowInstallationStepAsync(int step)
    {
        SetInstallationStep(step);
        await YieldRenderAsync();
    }

    internal void MarkInstallationFailed()
    {
        _stepFailed = true;
        UpdateLabels();
    }

    internal Action? AllNotes { get; set; }

    internal Task NotesReady => _view.NotesReady;

    internal void ShowSuccess(UpdateLaunchOutcome outcome, UpdateHistory? history = null, UpdateMediaCache? cache = null)
    {
        _success = outcome;
        _currentVersion = outcome.PreviousVersion ?? "";
        _targetVersion = outcome.CurrentVersion;
        Height = 700;
        _view.SetHistory(this, history ?? new UpdateHistory(outcome.History.Concat(new[] { new UpdateVersionNotes(outcome.CurrentVersion, outcome.Notes) }), outcome.CurrentVersion, outcome.PreviousVersion), cache ?? new UpdateMediaCache());
        UpdateLabels();
    }

    // Les captures utilisent exactement le rendu de production, uniquement avec des données et opérations injectées.
    internal void Preview(UpdateInstallationPresentation presentation)
    {
        Presentation = presentation;
        CloseButton.IsEnabled = PostponeButton.IsEnabled = RetryButton.IsEnabled = !presentation.Busy;
        _view.Show(presentation, DisplayedBlockers, Diagnosis, ApplicationIcon, _success == null ? null : UpdateNotes.Parse(_success.Notes));
        CloseButton.Content = presentation.Busy ? presentation.BusyLabel : CloseButton.Content;
        InstallationUi.Visible(RetryButton, presentation.Phase is UpdateInstallationPhase.Searching or UpdateInstallationPhase.Blockers);
        InstallationUi.Visible(PostponeButton, presentation.Phase != UpdateInstallationPhase.Installing);
        if (_shutdownBehavior == UpdateShutdownBehavior.Refuse)
            InstallationUi.Visible(_view.HelpText, false);
    }
}
