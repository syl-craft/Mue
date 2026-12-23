#if MUE_WPF
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Automation;
using Control = System.Windows.FrameworkElement;

namespace Mue.Wpf;
#else
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Automation;
using Avalonia.Markup.Xaml.MarkupExtensions;

namespace Mue.Avalonia;
#endif
// Ce fichier est compilé dans les deux adaptateurs : une seule structure et un seul rendu des états.
internal static class InstallationUi
{
    public static void Resource(Control element, string property, string key)
    {
#if MUE_WPF
        var field = element.GetType().GetField(property + "Property", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.FlattenHierarchy)!;
        element.SetResourceReference((DependencyProperty)field.GetValue(null)!, key);
#else
        var field = element.GetType().GetField(property + "Property", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.FlattenHierarchy)!;
        element.Bind((AvaloniaProperty)field.GetValue(null)!, new DynamicResourceExtension(key));
#endif
    }

    public static void Visible(Control control, bool visible)
    {
#if MUE_WPF
        control.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
#else
        control.IsVisible = visible;
#endif
    }

    public static void Accessible(Control control, string name, bool live = false)
    {
        if (AutomationProperties.GetName(control) == name)
            return;
        AutomationProperties.SetName(control, name);
        if (live)
            AutomationProperties.SetLiveSetting(control, AutomationLiveSetting.Polite);
#if MUE_WPF
        if (live)
            (System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(control) ?? System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(control))?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
#endif
    }

    public static void Register(Window owner, Control control, string name)
    {
        control.Name = name;
#if MUE_WPF
        owner.RegisterName(name, control);
#else
        NameScope.GetNameScope(owner)!.Register(name, control);
#endif
    }

    public static Grid Grid(string rows = "Auto", string columns = "*")
    {
        var grid = new Grid();
        foreach (var value in rows.Split(','))
            grid.RowDefinitions.Add(new RowDefinition { Height = Length(value) });
        foreach (var value in columns.Split(','))
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = Length(value) });
        return grid;
    }

    private static GridLength Length(string s) => s == "Auto" ? GridLength.Auto : s == "*" ? new GridLength(1, GridUnitType.Star) : new GridLength(double.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
    public static T Add<T>(Grid parent, T child, int row = 0, int col = 0)
        where T : Control
    {
        SystemGridRow(child, row, col);
        parent.Children.Add(child);
        return child;
    }

    public static void SystemGridRow(Control child, int row, int col)
    {
#if MUE_WPF
        System.Windows.Controls.Grid.SetRow(child, row);
        System.Windows.Controls.Grid.SetColumn(child, col);
#else
        global::Avalonia.Controls.Grid.SetRow(child, row);
        global::Avalonia.Controls.Grid.SetColumn(child, col);
#endif
    }

    public static TextBlock Text(string text = "", double size = 13, string brush = "Brush.Text", bool bold = false)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
#if MUE_WPF
        if (bold)
            block.FontWeight = FontWeights.SemiBold;
#else
        if (bold)
            block.FontWeight = FontWeight.SemiBold;
#endif
        Resource(block, "Foreground", brush);
        return block;
    }

    public static Border Card(Control child, string border = "Brush.Border", double padding = 14)
    {
        var card = new Border
        {
            Child = child,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(padding),
            Margin = new Thickness(0, 0, 0, 10)
        };
        Resource(card, "Background", "Brush.SurfaceCard");
        Resource(card, "BorderBrush", border);
        return card;
    }

    public static void Style(Button button, string key)
    {
#if MUE_WPF
        button.SetResourceReference(FrameworkElement.StyleProperty, key);
#else
        button.Bind(TemplatedControl.ThemeProperty, new DynamicResourceExtension(key));
#endif
    }

    public static void ActionTemplate(Button button, double radius = 4)
    {
#if MUE_WPF
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
        var line = new FrameworkElementFactory(typeof(StackPanel));
        line.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        line.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        var spinner = new FrameworkElementFactory(typeof(InstallationButtonSpinner));
        spinner.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("Tag") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent), Converter = new BooleanToVisibilityConverter() });
        var text = new FrameworkElementFactory(typeof(ContentPresenter));
        text.SetValue(ContentPresenter.ContentSourceProperty, "Content");
        text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        line.AppendChild(spinner);
        line.AppendChild(text);
        border.AppendChild(line);
        var focus = new FrameworkElementFactory(typeof(Border));
        focus.SetValue(Border.BorderBrushProperty, new DynamicResourceExtension("Brush.Text"));
        focus.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        focus.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius + 3));
        focus.SetValue(FrameworkElement.MarginProperty, new Thickness(-3));
        focus.SetValue(UIElement.IsHitTestVisibleProperty, false);
        focus.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("IsKeyboardFocused") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent), Converter = new BooleanToVisibilityConverter() });
        var root = new FrameworkElementFactory(typeof(Grid));
        root.AppendChild(border);
        root.AppendChild(focus);
        button.Template = new ControlTemplate(typeof(Button))
        {
            VisualTree = root
        };
#else
        button.Template = new global::Avalonia.Controls.Templates.FuncControlTemplate<Button>((parent, scope) =>
        {
            var spinner = new InstallationButtonSpinner();
            spinner.Bind(Control.IsVisibleProperty, new global::Avalonia.Data.Binding("Tag") { Source = parent });
            var content = new global::Avalonia.Controls.Presenters.ContentPresenter
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Bind(global::Avalonia.Controls.Presenters.ContentPresenter.ContentProperty, new global::Avalonia.Data.Binding("Content") { Source = parent });
            var line = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            line.Children.Add(spinner);
            line.Children.Add(content);
            var border = new Border
            {
                Child = line,
                CornerRadius = new CornerRadius(radius),
                BorderThickness = new Thickness(1)
            };
            border.Bind(Border.BackgroundProperty, new global::Avalonia.Data.Binding("Background") { Source = parent });
            border.Bind(Border.BorderBrushProperty, new global::Avalonia.Data.Binding("BorderBrush") { Source = parent });
            border.Bind(Border.BorderThicknessProperty, new global::Avalonia.Data.Binding("BorderThickness") { Source = parent });
            border.Bind(Border.PaddingProperty, new global::Avalonia.Data.Binding("Padding") { Source = parent });
            var focus = new Border
            {
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(radius + 3),
                Margin = new Thickness(-3),
                IsHitTestVisible = false
            };
            Resource(focus, "BorderBrush", "Brush.Text");
            focus.Bind(Control.IsVisibleProperty, new global::Avalonia.Data.Binding("IsFocused") { Source = parent });
            var root = new Grid();
            root.Children.Add(border);
            root.Children.Add(focus);
            return root;
        });
#endif
    }
}

internal class InstallationGlyph : Grid
{
    private readonly string? _ink;
    private UpdateInstallationStatus? _status;
    private IDisposable? _motion;
    public InstallationGlyph(double size = 16, string? ink = null)
    {
        _ink = ink;
        Width = Height = size;
#if MUE_WPF
        Unloaded += (_, _) =>
        {
            _motion?.Dispose();
            _motion = null;
            _status = null;
        };
#else
        DetachedFromVisualTree += (_, _) =>
        {
            _motion?.Dispose();
            _motion = null;
            _status = null;
        };
#endif
    }

    protected void StopMotion()
    {
        _motion?.Dispose();
        _motion = null;
        _status = null;
    }

    public void Show(UpdateInstallationStatus status)
    {
        if (_status == status)
            return;
        _status = status;
        _motion?.Dispose();
        _motion = null;
        Children.Clear();
        var color = _ink ?? (status switch
        {
            UpdateInstallationStatus.Done => "Brush.Success",
            UpdateInstallationStatus.Relaunched => "Brush.Warning",
            UpdateInstallationStatus.Failed => "Brush.Danger",
            _ => "Brush.Accent"
        });
        var shape = new Ellipse
        {
            StrokeThickness = status == UpdateInstallationStatus.Waiting ? 1.5 : 2,
            Margin = new Thickness(status == UpdateInstallationStatus.Waiting ? Width * .23 : 1)
        };
        InstallationUi.Resource(shape, "Stroke", status == UpdateInstallationStatus.Waiting ? "Brush.TextDetail" : color);
        Children.Add(shape);
        if (status is UpdateInstallationStatus.Done or UpdateInstallationStatus.Failed)
        {
            InstallationUi.Resource(shape, "Fill", color);
            var mark = InstallationUi.Text(status == UpdateInstallationStatus.Done ? "✓" : "×", Width * .76, "Brush.ActionForeground", true);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            Children.Add(mark);
            _motion = InstallationMotion.Pop(this);
        }
        else if (status is UpdateInstallationStatus.Working or UpdateInstallationStatus.Relaunched)
        {
            if (status == UpdateInstallationStatus.Relaunched)
            {
                Children.Clear();
                var mark = InstallationUi.Text("↻", Width + 2, color, true);
                mark.HorizontalAlignment = HorizontalAlignment.Center;
                Children.Add(mark);
            }
            else
            {
                var track = new Ellipse
                {
                    StrokeThickness = 2,
                    Margin = new Thickness(1),
                    Opacity = _ink == null ? 1 : .35
                };
                InstallationUi.Resource(track, "Stroke", _ink ?? "Brush.ProgressTrack");
                Children.Insert(0, track);
#if MUE_WPF
                shape.StrokeDashArray = new DoubleCollection
                {
                    5,
                    14
                };
#else
                shape.StrokeDashArray = new global::Avalonia.Collections.AvaloniaList<double>
                {
                    5,
                    14
                };
#endif
            }

            _motion = InstallationMotion.Spin(this, .9);
        }
    }
}

internal sealed class InstallationRing : Grid
{
    private readonly Ellipse _arc = new()
    {
        Width = 148,
        Height = 148,
        StrokeThickness = 6
    };
    private readonly Ellipse _sweep = new()
    {
        Width = 148,
        Height = 148,
        StrokeThickness = 6
    };
    private readonly Canvas _dots = new()
    {
        Width = 184,
        Height = 184
    };
    private readonly StackPanel _center = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _label = InstallationUi.Text("", 12, "Brush.Text", true);
    private readonly Dictionary<(int, long), (Border Dot, UpdateInstallationStatus Status, bool Out)> _known = [];
    private IDisposable? _sweeping;
    private readonly Dictionary<(int, long), IDisposable> _pulses = [];
    private bool _searching;
    private double _progress;
    private UpdateInstallationPhase? _phase;
    private object? _icon;
    public InstallationRing()
    {
        Width = Height = 184;
        var track = new Ellipse
        {
            Width = 148,
            Height = 148,
            StrokeThickness = 6
        };
        InstallationUi.Resource(track, "Stroke", "Brush.ProgressTrack");
        Children.Add(track);
        InstallationUi.Resource(_arc, "Stroke", "Brush.Accent");
#if MUE_WPF
        _arc.StrokeStartLineCap = _arc.StrokeEndLineCap = PenLineCap.Round;
        _sweep.StrokeStartLineCap = _sweep.StrokeEndLineCap = PenLineCap.Round;
        _arc.StrokeDashArray = new DoubleCollection
        {
            77.493,
            77.493
        };
        _arc.StrokeDashOffset = 77.493;
        _arc.RenderTransform = new RotateTransform(-90);
        _arc.RenderTransformOrigin = new Point(.5, .5);
        _sweep.StrokeDashArray = new DoubleCollection
        {
            11.667,
            65.833
        };
#else
        _arc.StrokeLineCap = _sweep.StrokeLineCap = PenLineCap.Round;
        _arc.StrokeDashArray = new global::Avalonia.Collections.AvaloniaList<double>
        {
            77.493,
            77.493
        };
        _arc.StrokeDashOffset = 77.493;
        _arc.RenderTransform = new RotateTransform(-90);
        _arc.RenderTransformOrigin = new RelativePoint(.5, .5, RelativeUnit.Relative);
        _sweep.StrokeDashArray = new global::Avalonia.Collections.AvaloniaList<double>
        {
            11.667,
            65.833
        };
#endif
        Children.Add(_arc);
        InstallationUi.Resource(_sweep, "Stroke", "Brush.Accent");
        Children.Add(_sweep);
        var center = new Ellipse
        {
            Width = 116,
            Height = 116,
            StrokeThickness = 1
        };
        InstallationUi.Resource(center, "Fill", "Brush.SurfaceCard");
        InstallationUi.Resource(center, "Stroke", "Brush.Border");
        Children.Add(center);
        Children.Add(_dots);
        Children.Add(_center);
        _label.MaxWidth = 116;
        _label.HorizontalAlignment = HorizontalAlignment.Center;
        _label.Margin = new Thickness(0, 6, 0, 0);
#if MUE_WPF
        Unloaded += (_, _) => Stop();
#else
        DetachedFromVisualTree += (_, _) => Stop();
#endif
    }

    public void ResetMotion()
    {
        Stop();
        _phase = null;
        _progress = -1;
        foreach (var id in _known.Keys.ToArray())
        {
            var entry = _known[id];
            _known[id] = (entry.Dot, entry.Status, false);
        }
    }

    public void Stop()
    {
        _sweeping?.Dispose();
        _sweeping = null;
        foreach (var pulse in _pulses.Values)
            pulse.Dispose();
        _pulses.Clear();
        _searching = false;
    }

    public void Show(UpdateInstallationPresentation p, IReadOnlyList<UpdateBlocker> rows,
#if MUE_WPF
    ImageSource?
#else
    IImage?
#endif
    icon)
    {
        InstallationUi.Resource(_arc, "Stroke", p.ColorKey);
        if (Math.Abs(_progress - p.Progress) > .0001)
        {
            InstallationMotion.Progress(_arc, 77.493 * (1 - p.Progress));
            _progress = p.Progress;
        }

        var searching = p.Phase == UpdateInstallationPhase.Searching;
        InstallationUi.Visible(_sweep, searching);
        if (_searching != searching)
        {
            _sweeping?.Dispose();
            _sweeping = searching ? InstallationMotion.Spin(_sweep, 1.6) : null;
            _searching = searching;
        }

        if (_phase != p.Phase || !ReferenceEquals(_icon, icon) || _center.Children.Count == 0)
        {
            _center.Children.Clear();
            if (p.Phase is UpdateInstallationPhase.Succeeded or UpdateInstallationPhase.Failed)
            {
                if (p.Phase == UpdateInstallationPhase.Succeeded)
                {
                    var glyph = new InstallationGlyph(52);
                    glyph.Show(UpdateInstallationStatus.Done);
                    _center.Children.Add(glyph);
                }
                else
                {
                    var mark = InstallationUi.Text("!", 34, "Brush.DangerForeground", true);
                    mark.HorizontalAlignment = HorizontalAlignment.Center;
                    var badge = new Border
                    {
                        Width = 52,
                        Height = 52,
                        CornerRadius = new CornerRadius(26),
                        Child = mark,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    InstallationUi.Resource(badge, "Background", "Brush.Danger");
                    _center.Children.Add(badge);
                }
            }
            else if (icon != null)
                _center.Children.Add(new Image { Source = icon, Width = 44, Height = 44 });
            else
            {
                var neutral = InstallationUi.Text("▦", 42, "Brush.Accent", true);
                neutral.HorizontalAlignment = HorizontalAlignment.Center;
                _center.Children.Add(neutral);
            }

            _center.Children.Add(_label);
            _phase = p.Phase;
            _icon = icon;
        }

        _label.Text = p.CenterLabel;
        var groups = UpdateInstallationPresentation.Groups(rows);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var id = (row.Pid, row.Started);
            var status = UpdateInstallationPresentation.Status(row);
            var a = (-90 + i * 360d / Math.Max(1, rows.Count)) * Math.PI / 180;
            var x = Math.Cos(a);
            var y = Math.Sin(a);
            if (!_known.TryGetValue(id, out var entry))
            {
                var dot = new Border
                {
                    Width = 20,
                    Height = 20,
                    CornerRadius = new CornerRadius(10),
                    BorderThickness = new Thickness(3)
                };
                InstallationUi.Resource(dot, "BorderBrush", "Brush.Surface");
                _dots.Children.Add(dot);
                entry = (dot, UpdateInstallationStatus.Waiting, false);
                _known[id] = entry;
            }

            Canvas.SetLeft(entry.Dot, 92 + 74 * x - 10);
            Canvas.SetTop(entry.Dot, 92 + 74 * y - 10);
            InstallationUi.Accessible(entry.Dot, row.Name + ", " + UpdateInstallationPresentation.RowMeta(row));
            var group = groups.First(g => g.Processes.Contains(row));
            InstallationUi.Resource(entry.Dot, "Background", status == UpdateInstallationStatus.Relaunched ? "Brush.Warning" : status == UpdateInstallationStatus.Working ? "Brush.Accent" : UpdateInstallationPresentation.GroupColor(group));
            var eject = status == UpdateInstallationStatus.Done || !p.ShowList;
            if (entry.Status != status)
            {
                if (_pulses.Remove(id, out var motion))
                    motion.Dispose();
            }

            if (!eject && entry.Out)
                InstallationMotion.Restore(entry.Dot);
            if (!eject && status is UpdateInstallationStatus.Working or UpdateInstallationStatus.Relaunched && !_pulses.ContainsKey(id))
                _pulses[id] = InstallationMotion.Pulse(entry.Dot);
            if (eject && !entry.Out)
            {
                if (_pulses.Remove(id, out var motion))
                    motion.Dispose();
                InstallationMotion.Eject(entry.Dot, 46 * x, 46 * y);
            }

            _known[id] = (entry.Dot, status, eject);
        }
    }
}

internal sealed class InstallationButtonSpinner : InstallationGlyph
{
    public InstallationButtonSpinner() : base(14, "Brush.ActionForeground")
    {
        Margin = new Thickness(0, 0, 8, 0);
#if MUE_WPF
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
                Show(UpdateInstallationStatus.Working);
            else
                StopMotion();
        };
#else
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
            {
                if (IsVisible)
                    Show(UpdateInstallationStatus.Working);
                else
                    StopMotion();
            }
        };
        if (IsVisible)
            Show(UpdateInstallationStatus.Working);
#endif
    }
}

internal sealed class InstallationMeter : Grid
{
    private readonly ScaleTransform _scale = new(0, 1);
    private readonly Border _fill = new()
    {
        CornerRadius = new CornerRadius(2)
    };
    public InstallationMeter()
    {
        Height = 4;
        var track = new Border
        {
            CornerRadius = new CornerRadius(2)
        };
        InstallationUi.Resource(track, "Background", "Brush.ProgressTrack");
        Children.Add(track);
        _fill.RenderTransform = _scale;
#if MUE_WPF
        _fill.RenderTransformOrigin = new Point(0, .5);
#else
        _fill.RenderTransformOrigin = new RelativePoint(0, .5, RelativeUnit.Relative);
#endif
        Children.Add(_fill);
    }

    public void Show(double value, string color)
    {
        InstallationUi.Resource(_fill, "Background", color);
        InstallationMotion.Meter(_scale, value);
    }
}

internal sealed class InstallationSuccessMark : Grid
{
    public InstallationSuccessMark()
    {
        Width = Height = 64;
        var outer = new Ellipse { Width = 56, Height = 56, StrokeThickness = 4 };
        var inner = new Ellipse { Width = 40, Height = 40 };
        InstallationUi.Resource(outer, "Stroke", "Brush.Success"); InstallationUi.Resource(inner, "Fill", "Brush.Success");
        Children.Add(outer); Children.Add(inner);
        var check = InstallationUi.Text("✓", 28, "Brush.ActionForeground", true); check.HorizontalAlignment = HorizontalAlignment.Center;
        // La coche blanche reste lisible sur le vert en clair et en sombre.
        InstallationUi.Resource(check, "Foreground", "Brush.NotesCheck"); Children.Add(check);
    }
}
