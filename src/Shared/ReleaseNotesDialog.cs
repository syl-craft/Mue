#if MUE_WPF
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Mue.Wpf;
#else
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Layout;
namespace Mue.Avalonia;
#endif

/// <summary>Historique natif des nouveautés. Peut également être ouvert par l’application.</summary>
public sealed class ReleaseNotesDialog : Window
{
    private readonly UpdateHistory _history;
    private readonly IUpdateDialogHost _host;
    private readonly ListBox _versions = new();
    private readonly StackPanel _article = new() { Margin = new Thickness(36, 28, 36, 40) };
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly List<ReleaseMedia> _media = [];
    private readonly Button _github;
    private readonly Button _close;
#if MUE_WPF
    private readonly System.Windows.Threading.DispatcherTimer _motionClock = new() { Interval = TimeSpan.FromMilliseconds(500) };
#else
    private readonly global::Avalonia.Threading.DispatcherTimer _motionClock = new() { Interval = TimeSpan.FromMilliseconds(500) };
#endif
    private bool _reduced = InstallationMotion.Reduced();
    internal Task MediaReady => Task.WhenAll(_media.Select(m => m.Ready));
    internal ListBox VersionList => _versions;
    public ReleaseNotesDialog(UpdateHistory history, IUpdateDialogHost host)
    {
        _history = history; _host = host; Width = 1000; Height = 720; MinWidth = 680; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
#if MUE_WPF
        NameScope.SetNameScope(this, new NameScope());
        MueStyles.Attach(this); FontFamily = new FontFamily("Segoe UI");
#else
        NameScope.SetNameScope(this, new NameScope());
#endif
        InstallationUi.Resource(this, "Background", "Brush.Surface");
        var root = InstallationUi.Grid("*,Auto"); var content = InstallationUi.Grid("*", "236,*"); InstallationUi.Add(root, content);
        _versions.BorderThickness = new Thickness(0); _versions.Padding = new Thickness(12, 18, 12, 12);
        InstallationUi.Resource(_versions, "Background", "Brush.NotesSide"); InstallationUi.Resource(_versions, "Foreground", "Brush.Text");
        InstallationUi.Accessible(_versions, UpdateTexts.T("Notes_Versions")); InstallationUi.Register(this, _versions, "Versions");
        var side = new Border { Child = _versions, BorderThickness = new Thickness(0, 0, 1, 0) }; InstallationUi.Resource(side, "BorderBrush", "Brush.Border"); InstallationUi.Add(content, side);
        _scroll.Content = _article; InstallationUi.Resource(_scroll, "Background", "Brush.NotesCard"); InstallationUi.Add(content, _scroll, 0, 1);
        var footer = new Border { Padding = new Thickness(20, 14, 20, 14), BorderThickness = new Thickness(0, 1, 0, 0) };
        InstallationUi.Resource(footer, "Background", "Brush.Footer"); InstallationUi.Resource(footer, "BorderBrush", "Brush.Border");
        var actions = InstallationUi.Grid("Auto", "*,Auto"); footer.Child = actions;
        _github = ReleaseNotesUi.Button(UpdateTexts.T("Notes_GitHub"), () => ReleaseNotesUi.Open(_versions.SelectedItem is ListBoxItem { Tag: UpdateVersionNotes selected } ? _host.ReleasePage(selected.Version.TrimStart('v')) : _host.LatestReleasePage));
        _github.BorderThickness = new Thickness(0); _github.Padding = new Thickness(0); InstallationUi.Resource(_github, "Background", "Brush.Footer");
        _github.HorizontalAlignment = HorizontalAlignment.Left; InstallationUi.Resource(_github, "Foreground", "Brush.AccentText"); InstallationUi.Add(actions, _github);
        _close = ReleaseNotesUi.Button(UpdateTexts.T("Common_Close"), Close, true); _close.MinWidth = 120; _close.IsCancel = true; InstallationUi.Add(actions, _close, 0, 1);
        InstallationUi.Register(this, footer, "Footer"); InstallationUi.Add(root, footer, 1); Content = root;
        _scroll.ScrollChanged += (_, _) => UpdateMediaViewport();
#if MUE_WPF
        _scroll.SizeChanged += (_, _) => UpdateMediaViewport();
        var itemStyle = new Style(typeof(ListBoxItem));
        var borderFactory = new FrameworkElementFactory(typeof(Border)); borderFactory.Name = "SelectionFrame";
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(8)); borderFactory.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        borderFactory.SetValue(Border.BorderBrushProperty, Brushes.Transparent); borderFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(ListBoxItem.PaddingProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter)); presenter.SetValue(ContentPresenter.ContentSourceProperty, "Content"); borderFactory.AppendChild(presenter);
        var template = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = borderFactory };
        var selectedTrigger = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        selectedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Brush.AccentTint"), "SelectionFrame"));
        selectedTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("Brush.AccentBorderSoft"), "SelectionFrame")); template.Triggers.Add(selectedTrigger);
        var focusTrigger = new Trigger { Property = ListBoxItem.IsKeyboardFocusedProperty, Value = true };
        focusTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("Brush.Text"), "SelectionFrame")); template.Triggers.Add(focusTrigger);
        itemStyle.Setters.Add(new Setter(ListBoxItem.TemplateProperty, template)); _versions.ItemContainerStyle = itemStyle;
#endif
        _versions.SelectionChanged += (_, _) => RenderSelection();
        _motionClock.Tick += (_, _) =>
        {
            var reduced = InstallationMotion.Reduced(); if (reduced == _reduced) return; _reduced = reduced;
            foreach (var media in _media) media.RefreshMotion();
        };
#if MUE_WPF
        IsVisibleChanged += (_, _) => { if (IsVisible) _motionClock.Start(); else _motionClock.Stop(); };
#else
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) { if (IsVisible) _motionClock.Start(); else _motionClock.Stop(); } };
#endif
        UpdateTexts.LanguageChanged += LanguageChanged;
        Closed += (_, _) => { _motionClock.Stop(); UpdateTexts.LanguageChanged -= LanguageChanged; foreach (var media in _media) media.Dispose(); };
        Rebuild();
    }
    private void LanguageChanged(object? sender, EventArgs e) => Rebuild();
    private void Rebuild()
    {
        Title = UpdateTexts.T("Notes_WindowTitle");
        InstallationUi.Accessible(_versions, UpdateTexts.T("Notes_Versions"));
        var selected = (_versions.SelectedItem as ListBoxItem)?.Tag as UpdateVersionNotes;
        _versions.Items.Clear();
        void Label(string text) => _versions.Items.Add(new ListBoxItem { Content = InstallationUi.Text(text.ToUpper(UpdateTexts.Formatting), 11, "Brush.TextDetail", true), IsEnabled = false, Focusable = false, Padding = new Thickness(10, 4, 0, 10) });
        Label(_history.PreviousVersion == null ? UpdateTexts.T("Notes_Versions") : UpdateTexts.F("Notes_Since", _history.PreviousVersion));
        var older = false; ListBoxItem? selection = null;
        foreach (var version in _history.Versions)
        {
            if (!older && !_history.IsNew(version)) { Label(UpdateTexts.T("Notes_Older")); older = true; }
            var notes = version.Parse(); var stack = new StackPanel(); var row = InstallationUi.Grid("Auto", "Auto,Auto,*");
            InstallationUi.Add(row, InstallationUi.Text(version.Version, 14, "Brush.Text", true));
            if (UpdateHistory.Compare(version.Version, _history.InstalledVersion) == 0)
            {
                var badge = ReleaseNotesUi.Pill(UpdateTexts.T("Notes_Installed"), true); ((TextBlock)badge.Child!).FontSize = 9;
                badge.Padding = new Thickness(5, 1, 5, 1); InstallationUi.Add(row, badge, 0, 1);
            }
            if (notes.Date is { } date)
            {
                var text = InstallationUi.Text(date.ToString("dd MMM", UpdateTexts.Formatting), 10, "Brush.TextDetail"); text.HorizontalAlignment = HorizontalAlignment.Right;
                text.Margin = new Thickness(4, 0, 0, 0); InstallationUi.Add(row, text, 0, 2);
            }
            stack.Children.Add(row);
            var counts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            if (notes.NewsCount > 0) counts.Children.Add(InstallationUi.Text("● " + UpdateTexts.F("Notes_NewsCount", notes.NewsCount), 11, "Brush.NotesNewText"));
            if (notes.FixCount > 0) { var text = InstallationUi.Text("● " + UpdateTexts.F("Notes_FixCount", notes.FixCount), 11, "Brush.NotesFixText"); text.Margin = new Thickness(8, 0, 0, 0); counts.Children.Add(text); }
            stack.Children.Add(counts);
            var item = new ListBoxItem { Content = stack, Tag = version, MinHeight = 52, Padding = new Thickness(10, 8, 10, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            InstallationUi.Accessible(item, version.Version + ", " + UpdateTexts.F("Notes_NewsCount", notes.NewsCount) + ", " + UpdateTexts.F("Notes_FixCount", notes.FixCount));
#if !MUE_WPF
            item.Template = new global::Avalonia.Controls.Templates.FuncControlTemplate<ListBoxItem>((parent, _) =>
            {
                var border = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = parent.Padding,
                    Child = new global::Avalonia.Controls.Presenters.ContentPresenter { Content = parent.Content } };
                border.Bind(Border.BackgroundProperty, new global::Avalonia.Data.Binding("Background") { Source = parent });
                border.Bind(Border.BorderBrushProperty, new global::Avalonia.Data.Binding("BorderBrush") { Source = parent });
                return border;
            });
            item.GotFocus += (_, _) => InstallationUi.Resource(item, "BorderBrush", "Brush.Text");
            item.LostFocus += (_, _) => PaintSelection();
#endif
            _versions.Items.Add(item); if (selected?.Version == version.Version || selection == null) selection = item;
        }
        _versions.SelectedItem = selection; _github.Content = UpdateTexts.T("Notes_GitHub"); _close.Content = UpdateTexts.T("Common_Close");
    }
    private void UpdateMediaViewport()
    {
        foreach (var media in _media)
        {
#if MUE_WPF
            if (!media.IsVisible) continue;
            var point = media.TranslatePoint(new Point(), _scroll);
            media.SetViewportVisible(point.Y + media.ActualHeight > 0 && point.Y < _scroll.ActualHeight);
#else
            var point = media.TranslatePoint(default, _scroll);
            media.SetViewportVisible(point is { } p && p.Y + media.Bounds.Height > 0 && p.Y < _scroll.Bounds.Height);
#endif
        }
    }
    private void PaintSelection()
    {
#if !MUE_WPF
        foreach (var item in _versions.Items.OfType<ListBoxItem>().Where(i => i.Tag is UpdateVersionNotes))
        {
            InstallationUi.Resource(item, "Background", ReferenceEquals(_versions.SelectedItem, item) ? "Brush.AccentTint" : "Brush.NotesSide");
            InstallationUi.Resource(item, "BorderBrush", ReferenceEquals(_versions.SelectedItem, item) ? "Brush.AccentBorderSoft" : "Brush.NotesSide");
        }
#endif
    }
    private void RenderSelection()
    {
        PaintSelection();
        foreach (var media in _media) media.Dispose(); _media.Clear(); _article.Children.Clear();
        if (_versions.SelectedItem is not ListBoxItem { Tag: UpdateVersionNotes version }) return;
        var notes = version.Parse();
        var header = new WrapPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(InstallationUi.Text(UpdateTexts.F("Notes_VersionTitle", version.Version), 28, "Brush.Text", true));
        if (notes.Date is { } date) { var text = InstallationUi.Text(date.ToString(UpdateTexts.Formatting.DateTimeFormat.LongDatePattern.Replace("dddd", "").Trim(',', ' '), UpdateTexts.Formatting), 13, "Brush.TextDetail"); text.Margin = new Thickness(12, 12, 0, 0); header.Children.Add(text); }
        _article.Children.Add(header);
        _article.Children.Add(ReleaseNotesUi.Render(this, notes, _host.MediaCache ?? new UpdateMediaCache(), _media));
#if MUE_WPF
        _scroll.ScrollToTop();
#else
        _scroll.Offset = default;
#endif
    }
}
