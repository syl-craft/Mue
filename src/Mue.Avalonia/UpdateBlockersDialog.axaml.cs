using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

namespace Mue.Avalonia;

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
    // Une liaison Avalonia ne tient sa source que faiblement : sans ce champ, un groupe peut être collecté
    // et la case décochée n'a plus d'effet.
    private IReadOnlyList<UpdateBlockerGroup> _groups = [];
    private readonly HashSet<(int Pid, long Started)> _remaining = [];
    private IReadOnlyList<UpdateBlocker> _blockers = [];
    private bool _working;
    private bool _closed;
    internal bool? Accepted { get; private set; }

    public UpdateBlockersDialog(UpdateBlockerQuery query, UpdateBlockerScan scan,
        IUpdateDialogHost host, UpdateShutdownBehavior shutdownBehavior,
        Func<Task<UpdateBlockerScan>>? refresh = null,
        Func<UpdateBlocker, bool, Task<UpdateBlockerCloseResult>>? close = null,
        bool incomplete = false, string? summary = null)
    {
        InitializeComponent();
        _log = host.Log;
        _shutdownBehavior = shutdownBehavior;
        _requiresConfirmation = summary != null;
        _refresh = refresh ?? (() => Task.Run(() => host.Finder.Find(query, host.Classifier)));
        _close = close ?? ((blocker, force) => host.Finder.CloseAsync(blocker, force));
        PreparationSummary.Text = summary;
        PreparationSummary.IsVisible = summary != null;
        if (incomplete)
            foreach (var blocker in scan.Blockers.Where(b => b.Selected)) _remaining.Add((blocker.Pid, blocker.Started));
        ShowBlockers(scan);
        UpdateTexts.LanguageChanged += LanguageChanged;
        Closed += (_, _) =>
        {
            _closed = true;
            UpdateTexts.LanguageChanged -= LanguageChanged;
            foreach (var blocker in _blockers) blocker.PropertyChanged -= Blocker_Changed;
        };
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_working) e.Cancel = true;
        base.OnClosing(e);
    }

    private void LanguageChanged(object? sender, EventArgs e) => ShowBlockers(new(_blockers));
    private void Blocker_Changed(object? sender, PropertyChangedEventArgs e) => UpdateLabels();

    private void ShowBlockers(UpdateBlockerScan scan)
    {
        var blockers = scan.Blockers;
        _resolution.Remember(blockers);
        _scanIncomplete = scan.Incomplete;
        foreach (var blocker in _blockers) blocker.PropertyChanged -= Blocker_Changed;
        _blockers = blockers;
        foreach (var blocker in blockers) blocker.PropertyChanged += Blocker_Changed;
        _remaining.IntersectWith(blockers.Select(b => (b.Pid, b.Started)));
        RemainingProcesses.Children.Clear();
        foreach (var blocker in blockers.Where(b => _remaining.Contains((b.Pid, b.Started))))
            RemainingProcesses.Children.Add(ProcessRow(blocker));
        Processes.Children.Clear();
        _groups = UpdateBlockerGroups.Group(blockers.Where(b => !_remaining.Contains((b.Pid, b.Started))).ToArray());
        foreach (var group in _groups)
        {
            var selection = new CheckBox
            {
                Content = new TextBlock { Text = $"{group.Name} · {group.Count}", TextWrapping = TextWrapping.Wrap },
                FontWeight = FontWeight.SemiBold,
            };
            selection.Bind(CheckBox.IsCheckedProperty, new Binding(nameof(UpdateBlockerGroup.Selected)) { Source = group, Mode = BindingMode.TwoWay });
            AutomationProperties.SetName(selection, group.Name);
            var help = new TextBlock { Text = group.Help, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
            help.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension(group.IsRelay ? "Brush.TextLabel" : "Brush.WarnTextAlt"));
            var rows = new StackPanel();
            foreach (var blocker in group.Processes) rows.Children.Add(ProcessRow(blocker));
            var chevron = new global::Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse("M 0,4 L 4,0 L 8,4"), StrokeThickness = 1.4,
                HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center,
            };
            chevron.Bind(global::Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("Brush.AccentText"));
            var disclosure = new ToggleButton { Content = chevron, IsChecked = true, Width = 28, Height = 28, MinHeight = 28, Padding = new Thickness(6) };
            disclosure.Bind(ThemeProperty, new DynamicResourceExtension("SecondaryButton"));
            AutomationProperties.SetName(disclosure, UpdateTexts.T("Update_ExpandGroup"));
            disclosure.IsCheckedChanged += (_, _) =>
            {
                rows.IsVisible = disclosure.IsChecked == true;
                chevron.Data = Geometry.Parse(rows.IsVisible ? "M 0,4 L 4,0 L 8,4" : "M 0,0 L 4,4 L 8,0");
            };
            var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            header.Children.Add(new StackPanel { Spacing = 4, Children = { selection, help } });
            Grid.SetColumn(disclosure, 1);
            header.Children.Add(disclosure);
            var card = new Border
            {
                CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(12),
                Child = new StackPanel { Spacing = 8, Children = { header, rows } },
            };
            card.Bind(Border.BackgroundProperty, new DynamicResourceExtension("Brush.SurfaceCard"));
            card.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("Brush.Border"));
            Processes.Children.Add(card);
        }
        UpdateLabels();
    }

    private static Control ProcessRow(UpdateBlocker blocker)
    {
        var name = new TextBlock { Text = blocker.DisplayName, TextWrapping = TextWrapping.Wrap };
        var reason = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        reason.Bind(TextBlock.TextProperty, new Binding(nameof(UpdateBlocker.ReasonText)) { Source = blocker });
        var relaunch = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        relaunch.Bind(TextBlock.TextProperty, new Binding(nameof(UpdateBlocker.RelaunchText)) { Source = blocker });
        AutomationProperties.SetLiveSetting(relaunch, AutomationLiveSetting.Polite);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        status.Bind(TextBlock.TextProperty, new Binding(nameof(UpdateBlocker.StatusText)) { Source = blocker });
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var detail = new TextBlock { Text = blocker.Detail, FontSize = 11, TextWrapping = TextWrapping.Wrap };
        detail.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Brush.TextDetail"));
        var path = new TextBlock { Text = blocker.File, FontSize = 11, TextWrapping = TextWrapping.Wrap, IsVisible = blocker.File.Length > 0 };
        path.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Brush.TextSubtle"));
        ToolTip.SetTip(path, blocker.File);
        var row = new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 6),
            Child = new StackPanel { Spacing = 3, Children = { name, reason, relaunch, status, detail, path } },
        };
        row.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("Brush.Separator"));
        return row;
    }

    private void UpdateLabels()
    {
        var incomplete = _remaining.Count > 0;
        Title = UpdateTexts.T(Confirming ? "Update_ConfirmTitle" : "Update_BlockedTitle");
        StateLabel.Text = UpdateTexts.T(incomplete ? "Update_IncompleteState" : "Update_StatePreparing").ToUpper(UpdateTexts.Formatting);
        Heading.Text = Confirming ? UpdateTexts.T("Update_ConfirmTitle") : incomplete ? UpdateTexts.F("Update_IncompleteTitle", _remaining.Count) : UpdateTexts.T("Update_BlockedTitle");
        // En confirmation, l'aide reste visible si l'installateur peut arrêter un programme apparu entre-temps.
        HelpText.IsVisible = Confirming == false || _shutdownBehavior != UpdateShutdownBehavior.Refuse;
        HelpText.Text = UpdateTexts.T(Confirming ? ConfirmHelpKey : _shutdownBehavior switch
        {
            UpdateShutdownBehavior.Kill => incomplete ? "Update_IncompleteHelpForced" : "Update_BlockedHelpForced",
            UpdateShutdownBehavior.AskToQuit => incomplete ? "Update_IncompleteHelpAskToQuit" : "Update_BlockedHelpAskToQuit",
            _ => incomplete ? "Update_IncompleteHelp" : "Update_BlockedHelp",
        });
        DetectionWarning.IsVisible = _scanIncomplete;
        DetectionWarning.Text = UpdateTexts.T("Update_ScanIncomplete");
        ForceWarning.IsVisible = RemainingCard.IsVisible = incomplete;
        OtherHeading.IsVisible = incomplete && Processes.Children.Count > 0;
        var selectedCount = _blockers.Where(b => b.Selected).Count();
        CloseButton.Content = Confirming ? UpdateTexts.T("Update_ConfirmInstall") : incomplete ? UpdateTexts.T("Update_ForceInstall")
            : CanIgnore && selectedCount == 0 ? UpdateTexts.T("Update_InstallIgnoring") : UpdateTexts.F("Update_CloseCount", selectedCount);
        CloseButton.Bind(ThemeProperty, new DynamicResourceExtension(incomplete ? "DangerButton" : "PrimaryButton"));
        var canIgnoreAll = CanIgnore && !_blockers.Any(b => b.Started <= 0 || b.Reason.HasFlag(UpdateBlockerReason.WorkingDirectory));
        CloseButton.IsEnabled = !_working && (Confirming || canIgnoreAll || incomplete || selectedCount > 0);
        StateLabel.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension(incomplete ? "Brush.Danger" : "Brush.TextLabel"));
        CloseResults.Children.Clear();
        foreach (var blocker in _history) CloseResults.Children.Add(ProcessRow(blocker));
        CloseResults.IsVisible = _history.Count > 0;
        if (Diagnosis != null)
        {
            Title = Heading.Text = Diagnosis.Heading;
            StateLabel.Text = UpdateTexts.T("Update_StateFailed").ToUpper(UpdateTexts.Formatting);
            StateLabel.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("Brush.Danger"));
            HelpText.Text = Diagnosis.Explanation;
            HelpText.IsVisible = true;
            PostponeButton.Content = UpdateTexts.T("Update_Later");
            if (Confirming) CloseButton.Content = UpdateTexts.T("Update_RetryInstallation");
            else if (!incomplete) CloseButton.Content = UpdateTexts.F("Update_CloseRetryCount", selectedCount);
            DetectionWarning.IsVisible = Diagnosis.ScanFailed || _scanIncomplete;
        }
        if (_blockers.Any(b => b.RespawnLimitReached)) CloseButton.IsEnabled = false;
        if (_working) CloseButton.Content = UpdateTexts.T(_workKey);
    }

    internal Task RetryAsync() => RunAsync(RefreshAsync);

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
        Accepted = true;
        Close(true);
    }

    internal Task CloseSelectedAsync()
    {
        if (_working || _closed) return Task.CompletedTask;
        if (Confirming) { Accept(); return Task.CompletedTask; }
        var force = _remaining.Count > 0;
        var selected = _blockers.Where(b => force ? _remaining.Contains((b.Pid, b.Started)) : b.Selected).ToArray();
        if (!CanIgnore && selected.Length == 0) return Task.CompletedTask;
        _ignored.Clear();
        if (CanIgnore)
            foreach (var blocker in _blockers.Where(b => !b.Selected && b.Started > 0 && !b.Reason.HasFlag(UpdateBlockerReason.WorkingDirectory) && !_remaining.Contains((b.Pid, b.Started))))
                _ignored.Add((blocker.Pid, blocker.Started));
        if (selected.Length == 0)
        {
            if (!UpdateBlockers.HasUnacceptedBlockers(_blockers, _shutdownBehavior, _ignored)) Accept();
            return Task.CompletedTask;
        }
        _resolution.AuthorizeGroups(_blockers, selected);
        return RunAsync(async () =>
        {
            // Le contrôle d'identité est refait par le finder à chaque fermeture.
            await CloseBatchAsync(selected, force);
            _workKey = "Update_BlockerChecking";
            UpdateLabels();
            await WaitForRelaunch(selected);
            await RefreshAsync();
            if (Diagnosis == null && CanIgnore && _blockers.Count > 0 && !UpdateBlockers.HasUnacceptedBlockers(_blockers, _shutdownBehavior, _ignored)) Accept();
        });
    }

    private async Task RunAsync(Func<Task> work)
    {
        if (_working || _closed) return;
        _working = true;
        RetryButton.IsEnabled = CloseButton.IsEnabled = PostponeButton.IsEnabled = Processes.IsEnabled = false;
        _workKey = "Update_BlockerChecking";
        UpdateLabels();
        ErrorText.IsVisible = false;
        try { await work(); }
        catch (Exception ex)
        {
            foreach (var blocker in _blockers.Where(b => b.State is UpdateBlockerState.Checking or UpdateBlockerState.Closing)) blocker.State = UpdateBlockerState.Failed;
            _log.Warn(ex, "Cannot resolve update locks");
            ErrorText.Text = UpdateTexts.T("Update_LockError");
            ErrorText.IsVisible = true;
        }
        finally
        {
            _working = false;
            RetryButton.IsEnabled = PostponeButton.IsEnabled = Processes.IsEnabled = true;
            UpdateLabels();
        }
    }

    private async void Retry_Click(object? sender, RoutedEventArgs e) => await RetryAsync();
    private async void CloseSelected_Click(object? sender, RoutedEventArgs e) => await CloseSelectedAsync();
    private void Postpone_Click(object? sender, RoutedEventArgs e) { Accepted = false; Close(false); }
}
