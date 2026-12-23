#if MUE_WPF
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
namespace Mue.Wpf;
#else
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Threading;
namespace Mue.Avalonia;
#endif

internal static class ReleaseNotesUi
{
    public static Button Button(string label, Action click, bool primary = false)
    {
        var button = new Button { Content = label, MinHeight = 32, Padding = new Thickness(14, 6, 14, 6), Tag = false };
        InstallationUi.Style(button, primary ? "PrimaryButton" : "SecondaryButton");
        InstallationUi.Resource(button, "Foreground", primary ? "Brush.ActionForeground" : "Brush.Text");
        InstallationUi.Resource(button, "Background", primary ? "Brush.Accent" : "Brush.SurfaceCard");
        InstallationUi.Resource(button, "BorderBrush", primary ? "Brush.Accent" : "Brush.Border");
        InstallationUi.ActionTemplate(button); InstallationUi.Accessible(button, label); button.Click += (_, _) => click(); return button;
    }
    public static void Open(string url) { if (UpdateNotes.SafeLink(url)) { try { UpdatesDialog.OpenLink(url); } catch { } } }
    public static Border Pill(string text, bool fixes)
    {
        var pill = InstallationUi.Card(InstallationUi.Text(text, 12, fixes ? "Brush.NotesFixText" : "Brush.NotesNewText", true), padding: 0);
        pill.Padding = new Thickness(10, 3, 10, 3); pill.CornerRadius = new CornerRadius(11); pill.BorderThickness = new Thickness(0); pill.Margin = new Thickness(6, 0, 0, 0);
        InstallationUi.Resource(pill, "Background", fixes ? "Brush.NotesFixSurface" : "Brush.AccentTint"); return pill;
    }
    public static TextBlock RichText(UpdateNoteBlock block)
    {
        var text = InstallationUi.Text("", 15); text.Margin = new Thickness(block.Indent * 6, 0, 0, 0);
#if !MUE_WPF
        text.Inlines = new InlineCollection();
#endif
        foreach (var inline in block.Inlines)
        {
            if (inline.Url != null && UpdateNotes.SafeLink(inline.Url))
            {
                var link = Button(inline.Text, () => Open(inline.Url)); link.Padding = new Thickness(0); link.MinHeight = 0;
                InstallationUi.Resource(link, "Foreground", "Brush.AccentText");
                InstallationUi.Resource(link, "Background", "Brush.NotesCard"); link.BorderThickness = new Thickness(0);
                text.Inlines!.Add(new InlineUIContainer { Child = link }); continue;
            }
            var run = new Run(inline.Text);
#if MUE_WPF
            if (inline.Kind == UpdateInlineKind.Bold) run.FontWeight = FontWeights.SemiBold;
            if (inline.Kind == UpdateInlineKind.Italic) run.FontStyle = FontStyles.Italic;
            if (inline.Kind == UpdateInlineKind.Code) { run.FontFamily = new FontFamily("Consolas"); run.SetResourceReference(TextElement.BackgroundProperty, "Brush.NotesCode"); }
#else
            if (inline.Kind == UpdateInlineKind.Bold) run.FontWeight = FontWeight.SemiBold;
            if (inline.Kind == UpdateInlineKind.Italic) run.FontStyle = FontStyle.Italic;
            if (inline.Kind == UpdateInlineKind.Code) { run.FontFamily = new FontFamily("Consolas"); run.Bind(Run.BackgroundProperty, new global::Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("Brush.NotesCode")); }
#endif
            text.Inlines!.Add(run);
        }
        return text;
    }
    public static StackPanel Render(Window owner, UpdateNotes notes, UpdateMediaCache cache, List<ReleaseMedia> media)
    {
        var panel = new StackPanel();
        foreach (var block in notes.Blocks)
        {
            if (block.Kind is UpdateNoteKind.Heading or UpdateNoteKind.Subheading)
            {
                var heading = InstallationUi.Text(block.Section == UpdateNoteSection.News ? UpdateTexts.T("Notes_News") : block.Section == UpdateNoteSection.Fixes ? UpdateTexts.T("Notes_Fixes") : block.Text,
                    12, block.Section == UpdateNoteSection.Fixes ? "Brush.NotesFixText" : "Brush.NotesNewText", true);
                heading.Text = "●  " + heading.Text?.ToUpper(UpdateTexts.Formatting); heading.Margin = new Thickness(0, 18, 0, 16); panel.Children.Add(heading); continue;
            }
            var item = new StackPanel(); item.Children.Add(RichText(block));
            foreach (var image in block.Media)
            {
                var control = new ReleaseMedia(owner, image, cache) { MaxHeight = 320, Margin = new Thickness(0, 10, 0, 0) };
                media.Add(control); item.Children.Add(control);
            }
            var separator = new Border { Child = item, Padding = new Thickness(0, 0, 0, 16), Margin = new Thickness(0, 0, 0, 16), BorderThickness = new Thickness(0, 0, 0, 1) };
            InstallationUi.Resource(separator, "BorderBrush", "Brush.Separator"); panel.Children.Add(separator);
        }
        return panel;
    }
}

internal sealed class SuccessNotesPanel : StackPanel, IDisposable
{
    private readonly Window _owner;
    private readonly UpdateMediaCache _cache;
    private readonly UpdateNoteBlock[] _features;
    private readonly Grid _stage = InstallationUi.Grid("*");
    private readonly Grid _tracks = InstallationUi.Grid();
    private readonly TextBlock _title = InstallationUi.Text("", 16, "Brush.Text", true);
    private readonly TextBlock _line = InstallationUi.Text("", 13, "Brush.TextDetail");
    private readonly TextBlock _number = InstallationUi.Text("", 13, "Brush.NotesNewText", true);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly List<ProgressBar> _bars = [];
    private readonly List<ReleaseMedia> _media = [];
    private readonly StackPanel _fallback;
    private readonly Grid _carousel;
    private DateTime _started;
    internal int Index { get; private set; }
    internal bool AutoAdvance => _timer.IsEnabled;
    internal bool HasSlides => _slides.Count > 0;
    internal Task Ready { get; }
    public SuccessNotesPanel(Window owner, UpdateNotes notes, UpdateMediaCache cache)
    {
        _owner = owner; _cache = cache;
        _features = notes.Blocks.Where(b => b.Kind == UpdateNoteKind.Bullet && b.Indent == 0 && b.Section is UpdateNoteSection.News or UpdateNoteSection.Other).ToArray();
        _fallback = ReleaseNotesUi.Render(owner, notes with { Blocks = (_features.Length > 0 ? _features : notes.Blocks).Select(b => b with { Media = [] }).ToArray() }, cache, _media);
        Children.Add(_fallback);
        _carousel = InstallationUi.Grid("Auto,Auto,Auto"); Children.Add(_carousel); InstallationUi.Visible(_carousel, false);
        var frame = InstallationUi.Card(_stage, padding: 0); frame.Height = 330; frame.Margin = new Thickness(0); InstallationUi.Resource(frame, "Background", "Brush.NotesStage");
        InstallationUi.Add(_carousel, frame);
        var previous = ReleaseNotesUi.Button("‹", () => Go(Index - 1)); var next = ReleaseNotesUi.Button("›", () => Go(Index + 1));
        InstallationUi.Accessible(previous, UpdateTexts.T("Notes_Previous")); InstallationUi.Accessible(next, UpdateTexts.T("Notes_Next"));
        previous.Width = previous.Height = next.Width = next.Height = 44; previous.Padding = next.Padding = new Thickness(0);
        previous.HorizontalAlignment = HorizontalAlignment.Left; next.HorizontalAlignment = HorizontalAlignment.Right;
        previous.VerticalAlignment = next.VerticalAlignment = VerticalAlignment.Center; previous.Margin = next.Margin = new Thickness(10);
        InstallationUi.ActionTemplate(previous, 22); InstallationUi.ActionTemplate(next, 22);
        _stage.Children.Add(previous); _stage.Children.Add(next);
        _tracks.Margin = new Thickness(0, 6, 0, 6); InstallationUi.Add(_carousel, _tracks, 1);
        var caption = InstallationUi.Grid("Auto", "Auto,*");
        var number = ReleaseNotesUi.Pill("", false); number.Child = _number; number.Padding = new Thickness(8, 10, 8, 10); number.Margin = new Thickness(0, 0, 14, 0); number.VerticalAlignment = VerticalAlignment.Top;
        InstallationUi.Add(caption, number); var words = new StackPanel(); words.Children.Add(_title); _line.Margin = new Thickness(0, 3, 0, 0); words.Children.Add(_line); InstallationUi.Add(caption, words, 0, 1); InstallationUi.Add(_carousel, caption, 2);
        _timer.Tick += (_, _) => Tick(); owner.Closed += Closed;
#if MUE_WPF
        IsVisibleChanged += (_, _) => Sync(); owner.IsVisibleChanged += VisibilityChanged; owner.StateChanged += StateChanged;
#else
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) Sync(); }; owner.PropertyChanged += StateChanged;
#endif
        Ready = InitializeAsync();
    }
    private readonly List<(UpdateNoteBlock Note, ReleaseMedia Media)> _slides = [];
    private async Task InitializeAsync()
    {
        // Le cache est partagé ; seules les nouveautés avec un média effectivement décodable font des diapositives.
        foreach (var feature in _features)
        {
            if (_disposed) return;
            if (feature.Media.FirstOrDefault() is not { } image) continue;
            var media = new ReleaseMedia(_owner, image, _cache); _media.Add(media);
            await media.Ready;
#if MUE_WPF
            var available = media.Visibility == Visibility.Visible;
#else
            var available = media.IsVisible;
#endif
            if (available) _slides.Add((feature, media)); else media.Dispose();
        }
        if (_disposed || _slides.Count == 0) return;
        foreach (var control in _media.Where(m => !_slides.Any(s => s.Media == m))) control.Dispose();
        _fallback.Children.Clear(); InstallationUi.Visible(_fallback, false); InstallationUi.Visible(_carousel, true);
        _tracks.ColumnDefinitions.Clear();
        for (var i = 0; i < _slides.Count; i++)
        {
            var index = i; _tracks.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var bar = new ProgressBar { Minimum = 0, Maximum = 1, Height = 4, BorderThickness = new Thickness(0) };
            InstallationUi.Resource(bar, "Foreground", "Brush.Accent"); InstallationUi.Resource(bar, "Background", "Brush.ProgressTrack"); _bars.Add(bar);
            var pick = ReleaseNotesUi.Button(_slides[i].Note.Title, () => Go(index)); pick.Content = bar; pick.Padding = new Thickness(0, 8, 0, 8); pick.MinHeight = 20; pick.Margin = new Thickness(0, 0, i == _slides.Count - 1 ? 0 : 6, 0);
#if MUE_WPF
            var factory = new FrameworkElementFactory(typeof(Border)); factory.SetValue(Border.PaddingProperty, new Thickness(0, 8, 0, 8)); factory.Name = "TrackFocus";
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter)); presenter.SetValue(ContentPresenter.ContentSourceProperty, "Content"); factory.AppendChild(presenter);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = factory };
            var focus = new Trigger { Property = Button.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("Brush.Text"), "TrackFocus"));
            focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "TrackFocus")); template.Triggers.Add(focus); pick.Template = template;
#else
            pick.Template = new global::Avalonia.Controls.Templates.FuncControlTemplate<Button>((parent, _) =>
            {
                var border = new Border { Padding = new Thickness(0, 8, 0, 8), BorderThickness = new Thickness(0), Child = new global::Avalonia.Controls.Presenters.ContentPresenter { Content = parent.Content } };
                InstallationUi.Resource(border, "BorderBrush", "Brush.Text");
                parent.GotFocus += (_, _) => border.BorderThickness = new Thickness(1); parent.LostFocus += (_, _) => border.BorderThickness = new Thickness(0); return border;
            });
#endif
            InstallationUi.Add(_tracks, pick, 0, i);
        }
        Go(0);
    }
    internal void Go(int index)
    {
        if (_slides.Count == 0 || _disposed) return;
        if (_stage.Children.Count > 2) _stage.Children.RemoveAt(0);
        Index = ((index % _slides.Count) + _slides.Count) % _slides.Count;
        var slide = _slides[Index]; _stage.Children.Insert(0, slide.Media);
        _title.Text = slide.Note.Title;
        var summary = slide.Note.Summary; var end = summary.IndexOf(". ", StringComparison.Ordinal); _line.Text = end >= 0 ? summary[..(end + 1)] : summary;
        _number.Text = UpdateTexts.F("Notes_Position", Index + 1, _slides.Count);
        _started = DateTime.UtcNow;
        for (var i = 0; i < _bars.Count; i++) _bars[i].Value = i <= Index ? 1 : 0;
        Tick(); Sync();
    }
    private bool Visible => _owner.IsVisible && _owner.WindowState != WindowState.Minimized &&
#if MUE_WPF
        IsVisible &&
#else
        IsEffectivelyVisible &&
#endif
        !InstallationMotion.Reduced();
    internal void RefreshMotion() { foreach (var media in _media) media.RefreshMotion(); Sync(); }
    private void Sync() { _timer.Stop(); _started = DateTime.UtcNow; if (!_disposed && Visible && _slides.Count > 1) _timer.Start(); }
    private void Tick()
    {
        if (!Visible) { _timer.Stop(); return; }
        var elapsed = (DateTime.UtcNow - _started).TotalSeconds / 6;
        if (elapsed >= 1) { Go(Index + 1); return; }
        for (var i = 0; i < _bars.Count; i++) _bars[i].Value = i < Index ? 1 : i == Index ? elapsed : 0;
    }
#if MUE_WPF
    private void VisibilityChanged(object? sender, DependencyPropertyChangedEventArgs e) => Sync();
    private void StateChanged(object? sender, EventArgs e) => Sync();
#else
    private void StateChanged(object? sender, AvaloniaPropertyChangedEventArgs e) { if (e.Property == IsVisibleProperty || e.Property == Window.WindowStateProperty) Sync(); }
#endif
    private void Closed(object? sender, EventArgs e) => Dispose();
    private bool _disposed;
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _timer.Stop(); _owner.Closed -= Closed;
#if MUE_WPF
        _owner.IsVisibleChanged -= VisibilityChanged; _owner.StateChanged -= StateChanged;
#else
        _owner.PropertyChanged -= StateChanged;
#endif
        foreach (var media in _media) media.Dispose();
    }
}
