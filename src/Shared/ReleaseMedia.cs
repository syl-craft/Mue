using System.IO;
using System.Runtime.InteropServices;
using SkiaSharp;
#if MUE_WPF
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace Mue.Wpf;
#else
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.Layout;
namespace Mue.Avalonia;
#endif

// Skia gère palettes, transparence, disposal et délais ; un seul tampon décodé par média.
internal sealed class ReleaseMedia : Border, IDisposable
{
    private readonly Window _owner;
    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DispatcherTimer _timer = new();
    private DecodedMedia? _decoded;
    private bool _busy, _disposed;
    private bool _inViewport = true;
    internal void SetViewportVisible(bool value) { _inViewport = value; Sync(); }
    private int _frame;
    internal int RenderedFrames { get; private set; }
    private int _ticks;
    internal string Diagnostics => $"ticks={_ticks}, busy={_busy}, interval={_timer.Interval}, visible={IsVisible}, frames={_decoded?.Count}, rendered={RenderedFrames}, reduced={InstallationMotion.Reduced()}";
    internal bool IsAnimationRunning => _timer.IsEnabled;
    internal Task Ready { get; }
    public ReleaseMedia(Window owner, UpdateNoteMedia media, UpdateMediaCache cache)
    {
        _owner = owner; CornerRadius = new CornerRadius(12); BorderThickness = new Thickness(1);
        InstallationUi.Resource(this, "BorderBrush", "Brush.Border"); InstallationUi.Resource(this, "Background", "Brush.NotesStage");
        var grid = InstallationUi.Grid("*"); grid.Children.Add(_image); Child = grid;
        InstallationUi.Accessible(_image, media.Alt);
        _timer.Tick += async (_, _) => await TickAsync();
        owner.Closed += OwnerClosed;
#if MUE_WPF
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.LowQuality);
        SizeChanged += (_, _) => Clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), 12, 12);
        Loaded += (_, _) => Sync(); Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) => Sync(); owner.IsVisibleChanged += OwnerVisibility; owner.StateChanged += OwnerVisibility;
#else
        AttachedToVisualTree += (_, _) => Sync(); DetachedFromVisualTree += (_, _) => _timer.Stop();
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) Dispatcher.UIThread.Post(Sync); };
        owner.PropertyChanged += OwnerProperty;
        ClipToBounds = true;
#endif
        InstallationUi.Visible(this, false);
        Ready = LoadAsync(media, cache, grid);
    }
    private void OwnerClosed(object? sender, EventArgs e) => Dispose();
#if MUE_WPF
    private void OwnerVisibility(object? sender, EventArgs e) => Sync();
    private void OwnerVisibility(object? sender, DependencyPropertyChangedEventArgs e) => Sync();
#else
    private void OwnerProperty(object? sender, AvaloniaPropertyChangedEventArgs e) { if (e.Property == IsVisibleProperty || e.Property == Window.WindowStateProperty) Dispatcher.UIThread.Post(Sync); }
#endif
    private bool CanAnimate => _inViewport && !_disposed && _owner.IsVisible && _owner.WindowState != WindowState.Minimized &&
#if MUE_WPF
        IsVisible && SystemParameters.ClientAreaAnimation &&
#else
        IsEffectivelyVisible &&
#endif
        !InstallationMotion.Reduced();
    internal void RefreshMotion() => Sync();
    private void Sync()
    {
        if (InstallationMotion.Reduced() && _frame != 0 && !_busy) { _frame = 0; _ = DecodeAsync(0); }
        if (CanAnimate && _decoded?.Count > 1) _timer.Start(); else _timer.Stop();
    }
    private async Task LoadAsync(UpdateNoteMedia media, UpdateMediaCache cache, Grid grid)
    {
        try
        {
            var file = await cache.GetAsync(media.Url, _lifetime.Token);
            if (file == null || _disposed) return;
            var decoded = await Task.Run(() => DecodedMedia.Open(file), _lifetime.Token);
            if (_disposed) { decoded?.Dispose(); return; }
            _decoded = decoded;
            if (decoded == null) return;
            SetPixels(decoded.Pixels, decoded.Width, decoded.Height);
            InstallationUi.Visible(this, true);
            if (decoded.IsGif)
            {
                var badge = InstallationUi.Card(InstallationUi.Text(UpdateTexts.T("Notes_Gif"), 11, "Brush.Text", true), padding: 5);
                badge.HorizontalAlignment = HorizontalAlignment.Left; badge.VerticalAlignment = VerticalAlignment.Top; badge.Margin = new Thickness(12);
                grid.Children.Add(badge);
            }
            _timer.Interval = TimeSpan.FromMilliseconds(decoded.Delay(0)); Sync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { InstallationUi.Visible(this, false); }
    }
    private async Task TickAsync()
    {
        _ticks++;
        if (_busy || _decoded == null) return;
        if (!CanAnimate) { _timer.Stop(); if (InstallationMotion.Reduced()) { _frame = 0; await DecodeAsync(0); } return; }
        _frame = (_frame + 1) % _decoded.Count;
        await DecodeAsync(_frame);
    }
    private async Task DecodeAsync(int frame)
    {
        var decoded = _decoded; if (decoded == null) return;
        _busy = true;
        try
        {
            var pixels = await Task.Run(() => decoded.Read(frame));
            if (!_disposed) { SetPixels(pixels, decoded.Width, decoded.Height); _timer.Interval = TimeSpan.FromMilliseconds(decoded.Delay(frame)); }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _timer.Stop(); }
        finally { _busy = false; if (_disposed) decoded.Dispose(); }
    }
#if MUE_WPF
    private WriteableBitmap? _bitmap;
    private void SetPixels(byte[] pixels, int width, int height)
    {
        RenderedFrames++;
        _bitmap ??= new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
        _bitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0); _image.Source = _bitmap;
    }
#else
    private WriteableBitmap? _bitmap;
    private void SetPixels(byte[] pixels, int width, int height)
    {
        RenderedFrames++;
        _bitmap ??= new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var buffer = _bitmap.Lock();
        for (var y = 0; y < height; y++) Marshal.Copy(pixels, y * width * 4, buffer.Address + y * buffer.RowBytes, width * 4);
        _image.Source = _bitmap;
    }
#endif
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _lifetime.Cancel(); _timer.Stop();
        _owner.Closed -= OwnerClosed;
#if MUE_WPF
        _owner.IsVisibleChanged -= OwnerVisibility; _owner.StateChanged -= OwnerVisibility;
#else
        _owner.PropertyChanged -= OwnerProperty; _bitmap?.Dispose();
#endif
        if (!_busy) _decoded?.Dispose();
        _image.Source = null; _lifetime.Dispose();
    }
    private sealed class DecodedMedia : IDisposable
    {
        private static long _reservedBytes;
        private readonly long _bytes;
        private readonly SKCodec _codec;
        private readonly SKBitmap _bitmap;
        private readonly SKCodecFrameInfo[] _frames;
        private int _last = -1;
        public int Width => _bitmap.Width; public int Height => _bitmap.Height;
        public int Count => Math.Max(1, _frames.Length);
        public bool IsGif => _codec.EncodedFormat == SKEncodedImageFormat.Gif;
        public byte[] Pixels { get; }
        public int Delay(int frame) => _frames.Length == 0 ? 100 : Math.Max(40, _frames[frame].Duration);
        private DecodedMedia(SKCodec codec, long bytes)
        {
            _bytes = bytes; _codec = codec; _frames = codec.FrameCount > 2000 ? [] : codec.FrameInfo;
            _bitmap = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            Pixels = new byte[checked(Width * Height * 4)]; Read(0);
        }
        public static DecodedMedia? Open(string file)
        {
            var codec = SKCodec.Create(file); if (codec == null) return null;
            if (codec.Info.Width <= 0 || codec.Info.Height <= 0 || (long)codec.Info.Width * codec.Info.Height > 8_000_000) { codec.Dispose(); return null; }
            var bytes = (long)codec.Info.Width * codec.Info.Height * 12;
            if (Interlocked.Add(ref _reservedBytes, bytes) > 128 * 1024 * 1024) { Interlocked.Add(ref _reservedBytes, -bytes); codec.Dispose(); return null; }
            try { return new(codec, bytes); } catch { Interlocked.Add(ref _reservedBytes, -bytes); codec.Dispose(); throw; }
        }
        public byte[] Read(int frame)
        {
            var result = _codec.GetPixels(_bitmap.Info, _bitmap.GetPixels(), new SKCodecOptions(frame, frame > 0 && _last == frame - 1 && _frames[_last].DisposalMethod != SKCodecAnimationDisposalMethod.RestorePrevious ? _last : -1));
            if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput) throw new InvalidDataException("Invalid media");
            _last = frame; Marshal.Copy(_bitmap.GetPixels(), Pixels, 0, Pixels.Length); return Pixels;
        }
        private bool _disposed;
        public void Dispose() { if (_disposed) return; _disposed = true; _bitmap.Dispose(); _codec.Dispose(); Interlocked.Add(ref _reservedBytes, -_bytes); }
    }
}
