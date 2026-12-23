using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

namespace Mue.Wpf;

public partial class UpdateBlockersDialog : Window
{
    private readonly UpdateBlockerResolution _resolution = new();
    private readonly System.Collections.ObjectModel.ObservableCollection<UpdateBlocker> _history = [];
    // Courte observation des superviseurs après fermeture ; injectable pour les tests de fenêtre.
    internal Func<IReadOnlyList<UpdateBlocker>, Task> WaitForRelaunch { get; set; } = blockers =>
        Task.Delay(blockers.Any(b => b.IsRelay) ? 2500 : 150);
    private string _workKey = "Update_BlockerChecking";
    private UpdateRollbackDiagnosis? _diagnosis;
    public UpdateRollbackDiagnosis? Diagnosis
    {
        get => _diagnosis;
        set { _diagnosis = value; UpdateLabels(); }
    }
    private readonly Func<Task<UpdateBlockerScan>> _refresh;
    private readonly Func<UpdateBlocker, bool, Task<UpdateBlockerCloseResult>> _close;
    private readonly IUpdateLog _log;
    private readonly UpdateShutdownBehavior _shutdownBehavior;
    private readonly bool _requiresConfirmation;
    private bool _scanIncomplete;
    private readonly HashSet<(int Pid, long Started)> _ignored = [];
    public IReadOnlySet<(int Pid, long Started)> IgnoredBlockers => _ignored;
    private bool CanIgnore => _shutdownBehavior != UpdateShutdownBehavior.Refuse;
    private bool Confirming => (_requiresConfirmation || Diagnosis != null) && _blockers.Count == 0;
    private string ConfirmHelpKey => _shutdownBehavior == UpdateShutdownBehavior.Kill ? "Update_ConfirmHelpForced" : "Update_ConfirmHelpAskToQuit";
    private bool _working;
    private bool _incomplete;
    private readonly HashSet<(int Pid, long Started)> _remaining = [];
    private IReadOnlyList<UpdateBlocker> _blockers = [];

    // Les captures injectent aussi les opérations : aucun clic de fixture ne consulte les vrais processus.
    public UpdateBlockersDialog(UpdateBlockerQuery query, UpdateBlockerScan scan, IUpdateDialogHost host, UpdateShutdownBehavior shutdownBehavior,
        Func<Task<UpdateBlockerScan>>? refresh = null,
        Func<UpdateBlocker, bool, Task<UpdateBlockerCloseResult>>? close = null, bool incomplete = false, string? summary = null)
    {
        InitializeComponent();
        MueStyles.Attach(this);
        _log = host.Log;
        _shutdownBehavior = shutdownBehavior;
        _requiresConfirmation = summary != null;
        PreparationSummary.Text = summary ?? "";
        PreparationSummary.Visibility = summary == null ? Visibility.Collapsed : Visibility.Visible;
        _refresh = refresh ?? (() => Task.Run(() => host.Finder.Find(query, host.Classifier)));
        _close = close ?? ((blocker, force) => host.Finder.CloseAsync(blocker, force));
        if (incomplete)
            foreach (var blocker in scan.Blockers.Where(b => b.Selected)) _remaining.Add((blocker.Pid, blocker.Started));
        WorkResults.ItemsSource = _history;
        ShowBlockers(scan);
        UpdateTexts.LanguageChanged += LanguageChanged;
        Closed += (_, _) =>
        {
            UpdateTexts.LanguageChanged -= LanguageChanged;
            foreach (var blocker in _blockers) blocker.PropertyChanged -= Blocker_PropertyChanged;
        };
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        if (_working) e.Cancel = true;
        base.OnClosing(e);
    }
    private void LanguageChanged(object? sender, EventArgs e)
    {
        ShowBlockers(new(_blockers));
        WorkResults.Items.Refresh();
    }
    private void ShowBlockers(UpdateBlockerScan scan)
    {
        var blockers = scan.Blockers;
        _resolution.Remember(blockers);
        _scanIncomplete = scan.Incomplete;
        foreach (var blocker in _blockers) blocker.PropertyChanged -= Blocker_PropertyChanged;
        _blockers = blockers;
        foreach (var blocker in _blockers) blocker.PropertyChanged += Blocker_PropertyChanged;
        _remaining.IntersectWith(blockers.Select(b => (b.Pid, b.Started)));
        _incomplete = _remaining.Count > 0;
        Processes.ItemsSource = UpdateBlockerGroups.Group(blockers.Where(b => !_remaining.Contains((b.Pid, b.Started))).ToArray());
        RemainingProcesses.ItemsSource = blockers.Where(b => _remaining.Contains((b.Pid, b.Started))).ToArray();
        UpdateLabels();
    }
    private void Blocker_PropertyChanged(object? sender, PropertyChangedEventArgs e) => UpdateLabels();
    private void UpdateLabels()
    {
        Title = UpdateTexts.T(Confirming ? "Update_ConfirmTitle" : "Update_BlockedTitle");
        StateLabel.Text = UpdateTexts.T(_incomplete ? "Update_IncompleteState" : "Update_StatePreparing").ToUpper(UpdateTexts.Formatting);
        Heading.Text = Confirming ? UpdateTexts.T("Update_ConfirmTitle") : _incomplete ? UpdateTexts.F("Update_IncompleteTitle", _remaining.Count) : UpdateTexts.T("Update_BlockedTitle");
        // En confirmation, l'aide reste visible si l'installateur peut arrêter un programme apparu entre-temps.
        HelpText.Visibility = Confirming && _shutdownBehavior == UpdateShutdownBehavior.Refuse ? Visibility.Collapsed : Visibility.Visible;
        ScanIncomplete.Visibility = _scanIncomplete ? Visibility.Visible : Visibility.Collapsed;
        HelpText.Text = UpdateTexts.T(Confirming ? ConfirmHelpKey : _shutdownBehavior switch
        {
            UpdateShutdownBehavior.Kill => _incomplete ? "Update_IncompleteHelpForced" : "Update_BlockedHelpForced",
            UpdateShutdownBehavior.AskToQuit => _incomplete ? "Update_IncompleteHelpAskToQuit" : "Update_BlockedHelpAskToQuit",
            _ => _incomplete ? "Update_IncompleteHelp" : "Update_BlockedHelp",
        });
        ForceWarning.Visibility = _incomplete ? Visibility.Visible : Visibility.Collapsed;
        RemainingCard.Visibility = _incomplete ? Visibility.Visible : Visibility.Collapsed;
        // Les programmes encore ouverts sans qu'on ait tenté de les fermer passent sous les restants, avec leur titre.
        OtherHeading.Visibility = _incomplete && Processes.HasItems ? Visibility.Visible : Visibility.Collapsed;
        Processes.Visibility = Visibility.Visible;
        var selectedCount = _blockers.Where(b => b.Selected).Count();
        CloseButton.Content = Confirming ? UpdateTexts.T("Update_ConfirmInstall") : _incomplete ? UpdateTexts.T("Update_ForceInstall")
            : CanIgnore && selectedCount == 0 ? UpdateTexts.T("Update_InstallIgnoring") : UpdateTexts.F("Update_CloseCount", selectedCount);
        CloseButton.SetResourceReference(StyleProperty, _incomplete ? "DangerButton" : "PrimaryButton");
        // Un bloqueur sans heure de démarrage ne peut pas être ignoré : voir UpdateBlockers.HasUnacceptedBlockers.
        var canIgnoreAll = CanIgnore && !_blockers.Any(b => b.Started <= 0 || b.Reason.HasFlag(UpdateBlockerReason.WorkingDirectory));
        CloseButton.IsEnabled = !_working && (Confirming || canIgnoreAll || _incomplete || selectedCount > 0);
        StateLabel.SetResourceReference(TextBlock.ForegroundProperty, _incomplete ? "Brush.Danger" : "Brush.TextLabel");
        if (Diagnosis != null)
        {
            Title = Heading.Text = Diagnosis.Heading;
            StateLabel.Text = UpdateTexts.T("Update_StateFailed").ToUpper(UpdateTexts.Formatting);
            StateLabel.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Danger");
            HelpText.Text = Diagnosis.Explanation;
            HelpText.Visibility = Visibility.Visible;
            PostponeButton.Content = UpdateTexts.T("Update_Later");
            if (Confirming) CloseButton.Content = UpdateTexts.T("Update_RetryInstallation");
            else if (!_incomplete) CloseButton.Content = UpdateTexts.F("Update_CloseRetryCount", selectedCount);
            ScanIncomplete.Visibility = Diagnosis.ScanFailed || _scanIncomplete ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_blockers.Any(b => b.RespawnLimitReached)) CloseButton.IsEnabled = false;
        if (_working) CloseButton.Content = UpdateTexts.T(_workKey);
    }
    private async Task CloseBatchAsync(IReadOnlyList<UpdateBlocker> blockers, bool force)
    {
        _workKey = "Update_BlockerClosing";
        foreach (var blocker in blockers)
        {
            var previous = _history.FirstOrDefault(b => b.Pid == blocker.Pid && b.Started == blocker.Started);
            if (previous == null) _history.Add(blocker);
            else if (!ReferenceEquals(previous, blocker)) _history[_history.IndexOf(previous)] = blocker;
        }
        UpdateLabels();
        await Task.WhenAll(blockers.Select(async blocker =>
        {
            await _resolution.CloseAsync(blocker, force, _close);
            _remaining.Add((blocker.Pid, blocker.Started));
        }));
    }

    private async Task RefreshAsync()
    {
        while (true)
        {
            _workKey = "Update_BlockerChecking";
            UpdateLabels();
            var previous = _blockers.ToDictionary(b => (b.Pid, b.Started));
            foreach (var blocker in _blockers.Where(b => b.State == UpdateBlockerState.Idle)) blocker.State = UpdateBlockerState.Checking;
            var scan = await _refresh();
            foreach (var blocker in scan.Blockers)
                if (previous.TryGetValue((blocker.Pid, blocker.Started), out var old))
                {
                    blocker.Selected = old.Selected;
                    blocker.State = _remaining.Contains((blocker.Pid, blocker.Started)) ? UpdateBlockerState.Failed : UpdateBlockerState.Idle;
                }
            var renewed = _resolution.Observe(scan);
            ShowBlockers(scan);
            if (renewed.Count == 0)
            {
                if (scan.Blockers.Count == 0 && !_requiresConfirmation && Diagnosis == null) Accept();
                return;
            }
            await CloseBatchAsync(renewed, false);
            _workKey = "Update_BlockerChecking";
            UpdateLabels();
            await WaitForRelaunch(renewed);
        }
    }
    private void Accept()
    {
        _working = false;
        DialogResult = true;
    }
    private async void Retry_Click(object sender, RoutedEventArgs e) => await RunAsync(RefreshAsync);
    private async void CloseSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        if (Confirming) { Accept(); return; }
        var selected = _blockers.Where(b => _incomplete ? _remaining.Contains((b.Pid, b.Started)) : b.Selected).ToArray();
        if (!CanIgnore && selected.Length == 0) return;
        _ignored.Clear();
        if (CanIgnore)
            foreach (var blocker in _blockers.Where(b => !b.Selected && b.Started > 0 && !b.Reason.HasFlag(UpdateBlockerReason.WorkingDirectory) && !_remaining.Contains((b.Pid, b.Started))))
                _ignored.Add((blocker.Pid, blocker.Started));
        if (selected.Length == 0)
        {
            if (!UpdateBlockers.HasUnacceptedBlockers(_blockers, _shutdownBehavior, _ignored)) Accept();
            return;
        }
        _resolution.AuthorizeGroups(_blockers, selected);
        await RunAsync(async () =>
        {
            // Le contrôle d'identité est refait par le finder à chaque fermeture.
            await CloseBatchAsync(selected, _incomplete);
            _workKey = "Update_BlockerChecking";
            UpdateLabels();
            await WaitForRelaunch(selected);
            await RefreshAsync();
            if (Diagnosis == null && CanIgnore && _blockers.Count > 0 && !UpdateBlockers.HasUnacceptedBlockers(_blockers, _shutdownBehavior, _ignored)) Accept();
        });
    }
    private async Task RunAsync(Func<Task> work)
    {
        if (_working) return;
        _working = true;
        RetryButton.IsEnabled = CloseButton.IsEnabled = PostponeButton.IsEnabled = Processes.IsEnabled = false;
        _workKey = "Update_BlockerChecking";
        UpdateLabels();
        ErrorText.Text = "";
        try { await work(); }
        catch (Exception ex)
        {
            foreach (var blocker in _blockers.Where(b => b.State is UpdateBlockerState.Checking or UpdateBlockerState.Closing)) blocker.State = UpdateBlockerState.Failed;
            _log.Warn(ex, "Cannot resolve update locks");
            ErrorText.Text = UpdateTexts.T("Update_LockError");
        }
        finally
        {
            _working = false;
            RetryButton.IsEnabled = PostponeButton.IsEnabled = Processes.IsEnabled = true;
            UpdateLabels();
        }
    }
}
