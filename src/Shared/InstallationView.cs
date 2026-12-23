#if MUE_WPF
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Control = System.Windows.FrameworkElement;

namespace Mue.Wpf;
#else
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Layout;
using Control = Avalonia.Controls.Control;

namespace Mue.Avalonia;
#endif
/// <summary>Structure unique de la maquette : bandeau, contenu défilant et pied, compilée pour les deux plateformes.</summary>
internal sealed class InstallationView : Grid
{
    public TextBlock StateLabel { get; } = InstallationUi.Text("", 11, "Brush.TextDetail", true);
    public TextBlock Heading { get; } = InstallationUi.Text("", 24, "Brush.Text", true);
    public TextBlock Explanation { get; } = InstallationUi.Text("", 13, "Brush.TextDetail");
    public TextBlock HelpText { get; } = InstallationUi.Text("", 12, "Brush.TextDetail");
    public TextBlock PreparationSummary { get; } = InstallationUi.Text("", 12);
    public TextBlock DetectionWarning { get; } = InstallationUi.Text("", 12, "Brush.Warning");
    public TextBlock ErrorText { get; } = InstallationUi.Text("", 12, "Brush.Danger");
    public StackPanel Processes { get; } = new();
    public ScrollViewer DetailsScroll { get; } = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
    };
    public Border ForceWarning { get; } = InstallationUi.Card(InstallationUi.Text(UpdateTexts.T("Update_ForceRisk"), 12), "Brush.DangerBorder", 12);
    public Border Footer { get; } = new()
    {
        Padding = new Thickness(20, 14, 20, 14),
        BorderThickness = new Thickness(0, 1, 0, 0)
    };
    public Button PostponeButton { get; } = new()
    {
        Opacity = 1,
        HorizontalAlignment = HorizontalAlignment.Left,
        IsCancel = true,
        MinHeight = 32,
        Padding = new Thickness(16, 6, 16, 6)
    };
    public Button RetryButton { get; } = new()
    {
        Opacity = 1,
        Content = "↻",
        Width = 36,
        MinHeight = 32,
        Padding = new Thickness(0),
        Margin = new Thickness(0, 0, 8, 0)
    };
    public Button CloseButton { get; } = new()
    {
        Opacity = 1,
        MinWidth = 220,
        MinHeight = 32,
        Padding = new Thickness(16, 6, 16, 6)
    };

    private SuccessNotesPanel? _successNotes;
    private UpdateHistory? _history;
    private UpdateMediaCache? _cache;
    private Window? _notesOwner;
    private readonly StackPanel _counts = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    internal Task NotesReady => _successNotes?.Ready ?? Task.CompletedTask;
    internal void SetHistory(Window owner, UpdateHistory history, UpdateMediaCache cache)
    {
        _history = history; _cache = cache; _notesOwner = owner;
        _successNotes?.Dispose(); _successNotes = new(owner, history.InstalledNotes, cache);
        _notesCard.Child = _successNotes; _notesCard.Padding = new Thickness(0); _notesCard.BorderThickness = new Thickness(0);
        InstallationUi.Resource(_notesCard, "Background", "Brush.Surface");
        _counts.Children.Clear(); _counts.Children.Add(ReleaseNotesUi.Pill(UpdateTexts.F("Notes_NewsCount", history.NewsCount), false));
        _counts.Children.Add(ReleaseNotesUi.Pill(UpdateTexts.F("Notes_FixCount", history.FixCount), true));
        if (_head.ColumnDefinitions.Count == 2) { _head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); InstallationUi.Add(_head, _counts, 0, 2); }
        Resize(_layoutWidth);
    }
    private readonly InstallationRing _ring = new();
    private readonly InstallationMeter _bar = new();
    private readonly TextBlock _barLabel = InstallationUi.Text("", 12, "Brush.TextDetail");
    private readonly Grid _barBox = InstallationUi.Grid("Auto", "*,Auto");
    private readonly StackPanel _body = new();
    private readonly StackPanel _steps = new();
    private readonly Border _stepsCard;
    private readonly StackPanel _notes = new();
    private readonly Border _notesCard;
    private readonly TextBlock _restartNote = InstallationUi.Text("", 12, "Brush.TextDetail");
    private readonly TextBlock _respawnText = InstallationUi.Text("", 12, "Brush.Warning");
    private readonly Border _respawn;
    private readonly TextBlock _cause = InstallationUi.Text("", 14, "Brush.Text", true);
    private readonly Border _failureCard;
    private readonly Grid _failure = new();
    private readonly StackPanel _failurePrograms = new();
    private readonly Grid _head;
    private readonly Grid _footerGrid;
    private readonly Grid _actions;
    private IDisposable? _breathing;
    private string _layoutKey = "";
    private readonly Dictionary<(int, long), Row> _rows = [];
    private readonly List<(CheckBox Selection, UpdateBlockerGroup Group)> _groups = [];
    private bool _updating;
    private bool _wasInstalling;
    private UpdateInstallationPhase? _lastPhase;
    private sealed record Row(InstallationGlyph Icon, TextBlock Name, TextBlock Meta);
    public InstallationView(Window owner)
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        InstallationUi.Resource(this, "Background", "Brush.Surface");
        _head = InstallationUi.Grid("Auto", "184,*");
        _head.Margin = new Thickness(32, 16, 32, 12);
        var ringBox = new Viewbox
        {
            Child = _ring,
            Width = 184,
            Height = 184
        };
        InstallationUi.Add(_head, ringBox);
        var words = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(28, 0, 0, 0)
        };
        StateLabel.Margin = new Thickness(0, 0, 0, 6);
        Heading.Margin = new Thickness(0, 0, 0, 8);
        words.Children.Add(StateLabel);
        words.Children.Add(Heading);
        words.Children.Add(Explanation);
        _barBox.Margin = new Thickness(0, 12, 0, 0);
        _bar.VerticalAlignment = VerticalAlignment.Center;
        InstallationUi.Add(_barBox, _bar);
        _barLabel.Margin = new Thickness(10, 0, 0, 0);
        InstallationUi.Add(_barBox, _barLabel, 0, 1);
        words.Children.Add(_barBox);
        InstallationUi.Add(_head, words, 0, 1);
        InstallationUi.Add(this, _head);
        foreach (var text in new[]
        {
            HelpText,
            PreparationSummary,
            DetectionWarning,
            ErrorText
        }

        )
        {
            text.Margin = new Thickness(0, 0, 0, 10);
            _body.Children.Add(text);
        }

        _body.Children.Add(Processes);
        _respawn = InstallationUi.Card(_respawnText, "Brush.WarningSurface", 12);
        InstallationUi.Resource(_respawn, "Background", "Brush.WarningSurface");
        _body.Children.Add(_respawn);
        _stepsCard = InstallationUi.Card(_steps, padding: 8);
        _body.Children.Add(_stepsCard);
        _restartNote.HorizontalAlignment = HorizontalAlignment.Center;
        _restartNote.Margin = new Thickness(0, 2, 0, 10);
        _body.Children.Add(_restartNote);
        _notesCard = InstallationUi.Card(_notes);
        _body.Children.Add(_notesCard);
        _failure.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _failure.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        InstallationUi.Add(_failure, _cause);
        _failurePrograms.Margin = new Thickness(0, 10, 0, 0);
        InstallationUi.Add(_failure, _failurePrograms, 1);
        _failureCard = InstallationUi.Card(_failure, "Brush.DangerBorder");
        _body.Children.Add(_failureCard);
        DetailsScroll.Content = _body;
        DetailsScroll.Margin = new Thickness(32, 0, 32, 10);
        InstallationUi.Add(this, DetailsScroll, 1);
        _footerGrid = InstallationUi.Grid("Auto,Auto", "*,Auto");
        _actions = InstallationUi.Grid("Auto", "Auto,Auto,Auto");
        InstallationUi.Style(PostponeButton, "SecondaryButton");
        InstallationUi.Style(RetryButton, "SecondaryButton");
        InstallationUi.Style(CloseButton, "PrimaryButton");
        CloseButton.FontWeight = StateLabel.FontWeight;
        RetryButton.FontSize = 16;
        InstallationUi.ActionTemplate(PostponeButton);
        InstallationUi.ActionTemplate(RetryButton, 16);
        PostponeButton.Tag = RetryButton.Tag = false;
        RetryButton.Width = RetryButton.Height = 32;
        InstallationUi.Add(_footerGrid, PostponeButton);
        InstallationUi.Add(_actions, RetryButton);
        InstallationUi.Add(_actions, CloseButton, 0, 1);
        InstallationUi.ActionTemplate(CloseButton);
        InstallationUi.Add(_footerGrid, _actions, 0, 1);
        Footer.Child = _footerGrid;
        InstallationUi.Resource(Footer, "Background", "Brush.Footer");
        InstallationUi.Resource(Footer, "BorderBrush", "Brush.Border");
        InstallationUi.Add(this, Footer, 2);
        // Le risque de fermeture forcée reste fixe au-dessus du pied, même quand la liste défile.
        var content = InstallationUi.Grid("*,Auto");
        Children.Remove(DetailsScroll);
        InstallationUi.Add(content, DetailsScroll);
        ForceWarning.Margin = new Thickness(32, 0, 32, 10);
        InstallationUi.Add(content, ForceWarning, 1);
        InstallationUi.Add(this, content, 1);
        foreach (var(name, control)in new (string, Control)[]
        {
            ("StateLabel", StateLabel),
            ("Heading", Heading),
            ("HelpText", HelpText),
            ("PreparationSummary", PreparationSummary),
            ("DetectionWarning", DetectionWarning),
            ("ErrorText", ErrorText),
            ("Processes", Processes),
            ("DetailsScroll", DetailsScroll),
            ("ForceWarning", ForceWarning),
            ("Footer", Footer),
            ("PostponeButton", PostponeButton),
            ("RetryButton", RetryButton),
            ("CloseButton", CloseButton)
        }

        )
            InstallationUi.Register(owner, control, name);
#if MUE_WPF
        InstallationUi.Register(owner, DetectionWarning, "ScanIncomplete");
        SizeChanged += (_, _) => Resize(ActualWidth);
        Unloaded += (_, _) => _breathing?.Dispose();
#else
        SizeChanged += (_, _) => Resize(Bounds.Width);
        DetachedFromVisualTree += (_, _) => _breathing?.Dispose();
#endif
        Resize(720);
    }

    private double _layoutWidth = 720;
    private void Resize(double width)
    {
        _layoutWidth = width;
        var success = _lastPhase == UpdateInstallationPhase.Succeeded;
        InstallationUi.Visible(_counts, success && width >= 620);
        if (success)
        {
            _head.Margin = new Thickness(32, 18, 32, 14); _head.ColumnDefinitions[0].Width = new GridLength(64);
            var successRing = (Viewbox)_head.Children[0]; successRing.Width = successRing.Height = 64;
            Heading.FontSize = 22; Explanation.Text = ""; _actions.Margin = new Thickness(0); CloseButton.MinWidth = 140;
            return;
        }
        var compact = width < 620;
        _head.Margin = new Thickness(compact ? 20 : 32, 16, compact ? 20 : 32, 12);
        _head.ColumnDefinitions[0].Width = new GridLength(compact ? 112 : 184);
        var ring = (Viewbox)_head.Children[0];
        ring.Width = ring.Height = compact ? 112 : 184;
        Heading.FontSize = compact ? 19 : 24;
        _actions.Margin = new Thickness(0, compact ? 8 : 0, 0, 0);
        InstallationUi.SystemGridRow(_actions, compact ? 1 : 0, compact ? 0 : 1);
#if MUE_WPF
        Grid.SetColumnSpan(_actions, compact ? 2 : 1);
#else
        global::Avalonia.Controls.Grid.SetColumnSpan(_actions, compact ? 2 : 1);
#endif
        _actions.HorizontalAlignment = HorizontalAlignment.Right;
    }

    public void Show(UpdateInstallationPresentation p, IReadOnlyList<UpdateBlocker> rows, UpdateRollbackDiagnosis? diagnosis,
#if MUE_WPF
    ImageSource?
#else
    IImage?
#endif
    icon, UpdateNotes? notes = null)
    {
        if (_lastPhase != p.Phase)
        {
            InstallationMotion.Rise(Heading);
            if (p.Phase == UpdateInstallationPhase.Installing)
                InstallationMotion.Rise(_stepsCard);
            if (p.Phase == UpdateInstallationPhase.Succeeded)
                InstallationMotion.Rise(_notesCard);
            if (p.Phase == UpdateInstallationPhase.Failed)
                InstallationMotion.Rise(_failureCard);
            _lastPhase = p.Phase;
        }

        StateLabel.Text = p.Eyebrow;
        Heading.Text = p.Title;
        Explanation.Text = p.Explanation;
        InstallationUi.Resource(StateLabel, "Foreground", p.Phase is UpdateInstallationPhase.Succeeded or UpdateInstallationPhase.Failed ? p.ColorKey : "Brush.TextDetail");
        InstallationUi.Accessible(Heading, p.Title, true);
        _ring.Show(p, rows, icon);
        _bar.Show(p.BarProgress, p.ColorKey);
        _barLabel.Text = p.BarLabel;
        InstallationUi.Visible(_barBox, p.ShowBar);
        InstallationUi.Visible(Processes, p.ShowList);
        InstallationUi.Visible(_stepsCard, p.Phase == UpdateInstallationPhase.Installing);
        InstallationUi.Visible(_restartNote, p.Phase == UpdateInstallationPhase.Installing);
        InstallationUi.Visible(_notesCard, p.Phase == UpdateInstallationPhase.Succeeded);
        InstallationUi.Visible(_failureCard, p.Phase == UpdateInstallationPhase.Failed);
        InstallationUi.Visible(HelpText, p.ShowList && !string.IsNullOrEmpty(HelpText.Text));
        InstallationUi.Visible(PreparationSummary, p.ShowList && !string.IsNullOrEmpty(PreparationSummary.Text));
        var relaunched = rows.LastOrDefault(b => b.RelaunchedBy != null);
        InstallationUi.Visible(_respawn, p.ShowList && relaunched != null);
        if (relaunched != null)
            _respawnText.Text = UpdateTexts.F("Install_RespawnNote", relaunched.RelaunchedBy);
        InstallationUi.Accessible(RetryButton, UpdateTexts.T("Install_SearchAgain"));
#if MUE_WPF
        RetryButton.ToolTip = UpdateTexts.T("Install_SearchAgain");
#else
        ToolTip.SetTip(RetryButton, UpdateTexts.T("Install_SearchAgain"));
#endif
        CloseButton.Tag = p.Busy;
        // Le bouton garde sa couleur pendant l'opération et contient son tourniquet dans le modèle natif.
        InstallationUi.Resource(CloseButton, "Background", p.Phase == UpdateInstallationPhase.Failed ? "Brush.Danger" : "Brush.Accent");
        InstallationUi.Resource(CloseButton, "Foreground", p.Phase == UpdateInstallationPhase.Failed ? "Brush.DangerForeground" : "Brush.ActionForeground");
        InstallationUi.Resource(CloseButton, "BorderBrush", p.Phase == UpdateInstallationPhase.Failed ? "Brush.Danger" : "Brush.Accent");
        if (!p.Busy && !CloseButton.IsEnabled && p.Phase != UpdateInstallationPhase.Succeeded)
        {
            InstallationUi.Resource(CloseButton, "Background", "Brush.SurfaceMuted");
            InstallationUi.Resource(CloseButton, "Foreground", "Brush.TextDetail");
            InstallationUi.Resource(CloseButton, "BorderBrush", "Brush.Border");
        }

        if (p.Busy)
            CloseButton.Content = p.BusyLabel;
        if (p.Phase == UpdateInstallationPhase.Installing)
        {
            _steps.Children.Clear();
            foreach (var step in p.Steps)
            {
                var line = InstallationUi.Grid("Auto", "20,*");
                line.Margin = new Thickness(8, 9, 8, 9);
                var glyph = new InstallationGlyph(20);
                glyph.Show(step.Status);
                InstallationUi.Add(line, glyph);
                var text = InstallationUi.Text(step.Label, 13, step.Status == UpdateInstallationStatus.Waiting ? "Brush.TextDetail" : step.Status == UpdateInstallationStatus.Failed ? "Brush.Danger" : "Brush.Text", step.Status == UpdateInstallationStatus.Working);
                text.Margin = new Thickness(12, 0, 0, 0);
                InstallationUi.Add(line, text, 0, 1);
                InstallationUi.Accessible(text, step.Label + ", " + step.StatusText);
                _steps.Children.Add(line);
            }

            _restartNote.Text = UpdateTexts.T("Install_RestartNote");
            if (!_wasInstalling)
                _breathing = InstallationMotion.Breathe(_restartNote);
        }
        else
        {
            _breathing?.Dispose();
            _breathing = null;
        }

        _wasInstalling = p.Phase == UpdateInstallationPhase.Installing;
        if (p.Phase == UpdateInstallationPhase.Succeeded && _successNotes == null)
        {
            _notes.Children.Clear();
            _notes.Children.Add(InstallationUi.Text(UpdateTexts.F("Install_NotesTitle", UpdateInstallationPresentation.Version(p.TargetVersion)), 11, "Brush.TextDetail", true));
            foreach (var note in UpdateInstallationPresentation.Highlights(notes ?? UpdateNotes.Parse("")))
            {
                var line = InstallationUi.Grid("Auto", "14,*");
                line.Margin = new Thickness(0, 10, 0, 0);
                InstallationUi.Add(line, InstallationUi.Text("●", 10, "Brush.Success"));
                InstallationUi.Add(line, InstallationUi.Text(note), 0, 1);
                _notes.Children.Add(line);
            }

            InstallationUi.Visible(_notesCard, _notes.Children.Count > 1);
        }

        if (p.Phase == UpdateInstallationPhase.Failed)
        {
            _cause.Text = diagnosis?.Scan.Blockers.Any(b => b.Reason.HasFlag(UpdateBlockerReason.WorkingDirectory)) == true ? UpdateTexts.T("Install_RollbackDirectory") : diagnosis?.Explanation ?? ErrorText.Text;
            _failurePrograms.Children.Clear();
            foreach (var b in diagnosis?.Scan.Blockers ?? rows)
            {
                var line = InstallationUi.Grid("Auto", "8,*,Auto");
                line.MinHeight = 26;
                var dot = new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    VerticalAlignment = VerticalAlignment.Center
                };
                InstallationUi.Resource(dot, "Background", "Brush.Danger");
                InstallationUi.Add(line, dot);
                var name = InstallationUi.Text(b.Name, 13);
                name.Margin = new Thickness(10, 0, 10, 0);
                InstallationUi.Add(line, name, 0, 1);
                InstallationUi.Accessible(name, b.Name + ", " + b.ReasonText);
                var meta = InstallationUi.Text(b.Detail, 12, "Brush.TextDetail");
                meta.MaxWidth = 300;
                InstallationUi.Add(line, meta, 0, 2);
                var separator = new Border
                {
                    Child = line,
                    BorderThickness = new Thickness(0, 1, 0, 0),
                    Padding = new Thickness(0, 6, 0, 0)
                };
                InstallationUi.Resource(separator, "BorderBrush", "Brush.Separator");
                _failurePrograms.Children.Add(separator);
            }
        }

        if (p.Phase == UpdateInstallationPhase.Succeeded && _successNotes != null)
        {
            Heading.Text = UpdateTexts.T("Notes_Heading");
            StateLabel.Text = string.IsNullOrEmpty(p.CurrentVersion) ? p.Eyebrow : UpdateTexts.F("Notes_FinishedTransition", p.CurrentVersion.TrimStart('v'), p.TargetVersion.TrimStart('v')).ToUpper(UpdateTexts.Formatting);
            ((Viewbox)_head.Children[0]).Child = new InstallationSuccessMark();
            Explanation.Text = ""; InstallationUi.Visible(_notesCard, true); Resize(_layoutWidth);
        }
        ShowRows(rows, p.Busy);
    }

    public void ResetMotion()
    {
        _ring.ResetMotion();
        _successNotes?.RefreshMotion();
        _layoutKey = "";
        _wasInstalling = false;
        _breathing?.Dispose();
        _breathing = null;
    }

    public void InvalidateText()
    {
        _layoutKey = "";
        if (_history != null && _cache != null && _notesOwner != null) SetHistory(_notesOwner, _history, _cache);
    }
    private void ShowRows(IReadOnlyList<UpdateBlocker> blockers, bool busy)
    {
        var key = "rows:" + string.Join(";", blockers.Select(b => $"{b.Pid}:{b.Started}"));
        if (key != _layoutKey)
        {
            Processes.Children.Clear();
            _rows.Clear();
            _groups.Clear();
            foreach (var group in UpdateInstallationPresentation.Groups(blockers))
            {
                var contents = new StackPanel();
                var head = InstallationUi.Grid("Auto,Auto", "20,*,Auto");
                var selection = new CheckBox
                {
                    Width = 18,
                    Height = 18,
                    MinWidth = 0,
                    MinHeight = 0,
                    IsChecked = group.Selected,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                InstallationUi.Accessible(selection, group.Name);
#if MUE_WPF
                RoutedEventHandler selectionChanged = (_, _) =>
                {
                    if (!_updating)
                        group.Selected = selection.IsChecked;
                };
                selection.Checked += selectionChanged;
                selection.Unchecked += selectionChanged;
                selection.Indeterminate += selectionChanged;
#else
                selection.IsCheckedChanged += (_, _) =>
                {
                    if (!_updating)
                        group.Selected = selection.IsChecked;
                };
#endif
                InstallationUi.Add(head, selection);
                var title = InstallationUi.Text(group.Name, 14, "Brush.Text", true);
                title.Margin = new Thickness(10, 0, 8, 0);
                title.MaxWidth = 300;
                var groupTitle = new WrapPanel
                {
                    Orientation = Orientation.Horizontal
                };
                groupTitle.Children.Add(title);
                InstallationUi.Add(head, groupTitle, 0, 1);
                var count = InstallationUi.Card(InstallationUi.Text(group.Count.ToString(UpdateTexts.Formatting), 11, "Brush.Text", true), padding: 3);
                count.Margin = new Thickness(0);
                count.CornerRadius = new CornerRadius(9);
                InstallationUi.Resource(count, "Background", "Brush.SurfaceMuted");
                count.Padding = new Thickness(7, 1, 7, 1);
                count.BorderThickness = new Thickness(0);
                count.VerticalAlignment = VerticalAlignment.Center;
                groupTitle.Children.Add(count);
                var reason = InstallationUi.Grid("Auto", "8,*");
                reason.Margin = new Thickness(10, 3, 0, 0);
                var dot = new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4)
                };
                InstallationUi.Resource(dot, "Background", UpdateInstallationPresentation.GroupColor(group));
                InstallationUi.Add(reason, dot);
                var reasonText = InstallationUi.Text(UpdateInstallationPresentation.GroupReason(group), 12, "Brush.TextDetail");
                reasonText.Margin = new Thickness(6, 0, 0, 0);
                InstallationUi.Add(reason, reasonText, 0, 1);
                InstallationUi.Add(head, reason, 1, 1);
#if MUE_WPF
                Grid.SetColumnSpan(reason, 2);
#else
                global::Avalonia.Controls.Grid.SetColumnSpan(reason, 2);
#endif
                contents.Children.Add(head);
                var firstRow = true;
                foreach (var blocker in group.Processes)
                {
                    var line = InstallationUi.Grid("Auto,Auto", "16,*,Auto");
                    line.MinHeight = 28;
                    line.Margin = new Thickness(30, 0, 0, 0);
                    var status = new InstallationGlyph();
                    InstallationUi.Add(line, status);
                    var name = InstallationUi.Text(blocker.Name, 13);
                    name.Margin = new Thickness(10, 0, 10, 0);
                    InstallationUi.Add(line, name, 0, 1);
                    var meta = InstallationUi.Text("", 12, "Brush.TextDetail");
                    meta.MaxWidth = 300;
                    InstallationUi.Add(line, meta, 0, 2);
                    _rows[(blocker.Pid, blocker.Started)] = new(status, name, meta);
                    var separator = new Border
                    {
                        Child = line,
                        BorderThickness = new Thickness(0, 1, 0, 0),
                        Margin = new Thickness(0, firstRow ? 8 : 0, 0, 0)
                    };
                    InstallationUi.Resource(separator, "BorderBrush", "Brush.Separator");
                    contents.Children.Add(separator);
                    firstRow = false;
                }

                var card = InstallationUi.Card(contents);
                card.Padding = new Thickness(16, 12, 16, 12);
                Processes.Children.Add(card);
                InstallationMotion.Rise(card);
                _groups.Add((selection, group));
            }

            _layoutKey = key;
        }

        _updating = true;
        foreach (var pair in _groups)
        {
            pair.Selection.IsChecked = pair.Group.Selected;
            pair.Selection.IsEnabled = !busy;
        }

        _updating = false;
        foreach (var b in blockers)
        {
            var row = _rows[(b.Pid, b.Started)];
            var state = UpdateInstallationPresentation.Status(b);
            row.Icon.Show(state);
            row.Name.Text = b.Name;
            row.Meta.Text = UpdateInstallationPresentation.RowMeta(b);
            InstallationUi.Resource(row.Name, "Foreground", b.State == UpdateBlockerState.Closed ? "Brush.TextDetail" : "Brush.Text");
            InstallationUi.Resource(row.Meta, "Foreground", b.State == UpdateBlockerState.Closed ? "Brush.Success" : b.State == UpdateBlockerState.Failed ? "Brush.Danger" : b.RelaunchedBy != null ? "Brush.Warning" : "Brush.TextDetail");
            InstallationUi.Accessible(row.Name, b.Name + ", " + (b.State is UpdateBlockerState.Closing or UpdateBlockerState.Checking or UpdateBlockerState.Failed ? b.StatusText : b.State == UpdateBlockerState.Idle && b.RelaunchedBy == null ? UpdateTexts.T("Install_Waiting") : row.Meta.Text), true);
        }
    }
}
