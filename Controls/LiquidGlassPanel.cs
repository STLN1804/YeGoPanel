using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Collections.Generic;
using System.Windows.Threading;

namespace YeGoPanel.Controls;

/// <summary>
/// Liquid Glass container (shuding/liquid-glass model): refracts the live window backdrop through an SDF
/// displacement shader instead of flat alpha tinting. Only re-composites when content or backdrop changes.
/// </summary>
public sealed class LiquidGlassPanel : ContentControl
{
    static LiquidGlassPanel()
    {
        PaddingProperty.OverrideMetadata(typeof(LiquidGlassPanel),
            new FrameworkPropertyMetadata(new Thickness(0), (d, e) => ((LiquidGlassPanel)d)._contentArea.Padding = (Thickness)e.NewValue));
        BorderBrushProperty.OverrideMetadata(typeof(LiquidGlassPanel),
            new FrameworkPropertyMetadata(null, (d, e) => ((LiquidGlassPanel)d)._overlayBorder.BorderBrush = (Brush?)e.NewValue));
        BorderThicknessProperty.OverrideMetadata(typeof(LiquidGlassPanel),
            new FrameworkPropertyMetadata(new Thickness(0), (d, e) => ((LiquidGlassPanel)d)._overlayBorder.BorderThickness = (Thickness)e.NewValue));
    }

    private readonly Grid _root;
    private readonly Border _shadowBorder;
    private readonly Rectangle _glassRect;
    private readonly Border _overlayBorder;
    private readonly Border _contentArea;
    private readonly ContentPresenter _presenter;
    private readonly LiquidGlassEffect _effect;
    private Visual? _backdrop;
    private bool _tracking;

    public LiquidGlassPanel()
    {
        _effect = new LiquidGlassEffect();
        _shadowBorder = new Border
        {
            IsHitTestVisible = false,
            Background = new SolidColorBrush(Color.FromRgb(12, 14, 20)),
            Effect = new DropShadowEffect
            {
                BlurRadius = ShadowBlur,
                ShadowDepth = ShadowDepth,
                Direction = 270,
                Opacity = ShadowOpacity,
                Color = Colors.Black,
                RenderingBias = RenderingBias.Performance
            }
        };

        _glassRect = new Rectangle
        {
            IsHitTestVisible = false,
            Fill = Brushes.White,
            Effect = _effect
        };

        _overlayBorder = new Border
        {
            IsHitTestVisible = false,
            Background = Brushes.Transparent,
            BorderThickness = BorderThickness,
            BorderBrush = BorderBrush
        };

        _presenter = new ContentPresenter();
        _contentArea = new Border
        {
            Background = Brushes.Transparent,
            Child = _presenter,
            Padding = Padding
        };

        _root = new Grid();
        _root.Children.Add(_shadowBorder);
        _root.Children.Add(_glassRect);
        _root.Children.Add(_overlayBorder);
        _root.Children.Add(_contentArea);
        AddVisualChild(_root);

        SizeChanged += (_, _) => UpdateBackdropAndEffectSize();
        Loaded += (_, _) => HookBackdropTracking();
        Unloaded += (_, _) => UnhookBackdropTracking();

        SyncCornerRadius();
        SyncEffectParams();
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? _root : throw new ArgumentOutOfRangeException(nameof(index));

    protected override Size MeasureOverride(Size constraint)
    {
        _root.Measure(constraint);
        return _root.DesiredSize;
    }

    protected override Size ArrangeOverride(Size arrangeBounds)
    {
        _root.Arrange(new Rect(arrangeBounds));
        return arrangeBounds;
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        _presenter.Content = newContent;
    }

    private void HookBackdropTracking()
    {
        _tracking = true;
        ResolveBackdrop();
        UpdateBackdropAndEffectSize();
        LayoutUpdated += OnLayoutUpdated;
        BackdropInvalidated += OnBackdropInvalidated;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
        {
            if (IsLoaded && _backdrop != null) UpdateBackdropViewbox(true);
        }));
    }

    private void UnhookBackdropTracking()
    {
        _tracking = false;
        LayoutUpdated -= OnLayoutUpdated;
        BackdropInvalidated -= OnBackdropInvalidated;
        if (_backdrop is FrameworkElement bf) bf.SizeChanged -= OnBackdropSizeChanged;
        _backdrop = null;
        _effect.Backdrop = null;
    }

    private void OnLayoutUpdated(object? sender, EventArgs e) => UpdateBackdropViewbox(false);
    private void OnBackdropSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_backdrop != null) ScheduleBackdropRefresh(_backdrop);
        UpdateBackdropViewbox(false, allowBrushResize: false);
    }

    private static readonly HashSet<Visual> s_pendingBackdropRefresh = new();

    private static void ScheduleBackdropRefresh(Visual backdrop)
    {
        if (!s_pendingBackdropRefresh.Add(backdrop)) return;
        backdrop.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            s_pendingBackdropRefresh.Remove(backdrop);
            if (backdrop is FrameworkElement element && s_backdropCache.TryGetValue(backdrop, out var cached)
                && cached.Width == element.ActualWidth && cached.Height == element.ActualHeight) return;
            InvalidateBackdrop(backdrop);
        }));
    }

    private void OnBackdropInvalidated(Visual v)
    {
        if (ReferenceEquals(v, _backdrop)) UpdateBackdropViewbox(true);
    }

    private void ResolveBackdrop()
    {
        if (!_tracking) return;
        var next = BackdropSource ?? (Window.GetWindow(this)?.FindName("Backdrop") as Visual);
        if (!ReferenceEquals(next, _backdrop))
        {
            if (_backdrop is FrameworkElement oldBf) oldBf.SizeChanged -= OnBackdropSizeChanged;
            _backdrop = next;
            _effect.Backdrop = null;
            if (_backdrop is FrameworkElement bf) bf.SizeChanged += OnBackdropSizeChanged;
        }
        UpdateBackdropViewbox(true);
    }

    private void UpdateBackdropAndEffectSize()
    {
        var size = new Point(RenderSize.Width, RenderSize.Height);
        if (_effect.Size != size) _effect.Size = size;
        SyncClips();
        UpdateBackdropViewbox(true, allowBrushResize: false);
    }

    private void UpdateBackdropViewbox(bool force = false, bool allowBrushResize = true)
    {
        if (_backdrop is not FrameworkElement bf || !IsLoaded) return;
        double bw = bf.ActualWidth, bh = bf.ActualHeight;
        if (bw < 1 || bh < 1 || ActualWidth < 1 || ActualHeight < 1) return;

        Point origin, corner;
        try
        {
            var t = TransformToVisual(_backdrop);
            origin = t.Transform(new Point(0, 0));
            corner = t.Transform(new Point(ActualWidth, ActualHeight));
        }
        catch (InvalidOperationException)
        {
            return;
        }

        var span = new Point((corner.X - origin.X) / bw, (corner.Y - origin.Y) / bh);
        var bgOrigin = new Point(origin.X / bw, origin.Y / bh);
        if (force || !IsClose(_effect.BgOrigin.X, bgOrigin.X) || !IsClose(_effect.BgOrigin.Y, bgOrigin.Y))
            _effect.BgOrigin = bgOrigin;
        if (force || !IsClose(_effect.BgSpan.X, span.X) || !IsClose(_effect.BgSpan.Y, span.Y))
            _effect.BgSpan = span;

        // Bound displacement in DIPs so wide panels do not stretch the entire wallpaper.
        var bend = new Point(span.X * Math.Min(1, 2 * BezelWidth / ActualWidth),
                             span.Y * Math.Min(1, 2 * BezelWidth / ActualHeight));
        if (_effect.Bend != bend) _effect.Bend = bend;

        var brush = GetBackdropBrush(_backdrop, bf, allowBrushResize);
        if (!ReferenceEquals(_effect.Backdrop, brush)) _effect.Backdrop = brush;
    }

    private static bool IsClose(double a, double b) => Math.Abs(a - b) < 0.00002;

    private void SyncCornerRadius()
    {
        var cr = CornerRadius;
        _effect.Radius = cr.TopLeft;
        _shadowBorder.CornerRadius = cr;
        _overlayBorder.CornerRadius = cr;
        SyncClips();
    }

    private void SyncClips()
    {
        double w = RenderSize.Width, h = RenderSize.Height;
        if (w < 1 || h < 1) return;
        var cr = CornerRadius;
        var g = new RectangleGeometry(new Rect(0, 0, w, h), Math.Min(cr.TopLeft, h * 0.5), Math.Min(cr.TopLeft, h * 0.5));
        _glassRect.Clip = g;
        _contentArea.Clip = new RectangleGeometry(new Rect(0, 0, w, h), Math.Min(cr.TopLeft, h * 0.5), Math.Min(cr.TopLeft, h * 0.5));
    }

    private void SyncEffectParams()
    {
        _effect.BezelWidth = BezelWidth;
        UpdateBackdropViewbox();
        _effect.Refraction = Refraction;
        _effect.Dispersion = Dispersion;
        _effect.TintColor = TintColor;
        _effect.SheenStrength = SheenStrength;
        double c = _effect.Contrast, b = _effect.Brightness;
        _effect.Grade = new Point(c * b, 0.5 * (b - c * b));
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (!EnableMouseSheen) return;
        AnimateHover(1.0, 160);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (!EnableMouseSheen) return;
        AnimateHover(0.0, 260);
    }

    private void AnimateHover(double to, int ms)
    {
        _effect.BeginAnimation(LiquidGlassEffect.HoverAmountProperty,
            new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private static void OnCornerChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((LiquidGlassPanel)d).SyncCornerRadius();
    private static void OnParamsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((LiquidGlassPanel)d).SyncEffectParams();

    private static void OnShadowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((LiquidGlassPanel)d).UpdateShadow();
    private static void OnBackdropSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((LiquidGlassPanel)d).ResolveBackdrop();

    private void UpdateShadow()
    {
        if (_shadowBorder.Effect is DropShadowEffect ds)
        {
            ds.BlurRadius = ShadowBlur;
            ds.ShadowDepth = ShadowDepth;
            ds.Opacity = ShadowOpacity;
        }
    }

    private sealed class BackdropCacheEntry
    {
        public ImageBrush? Brush;
        public double Width, Height;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Visual, BackdropCacheEntry> s_backdropCache = new();
    private static event Action<Visual>? BackdropInvalidated;

    public static void InvalidateBackdrop(Visual backdrop)
    {
        s_backdropCache.Remove(backdrop);
        BackdropInvalidated?.Invoke(backdrop);
    }

    public static void SnapshotBackdrop(Visual backdrop, Visual snapshotSource)
    {
        if (backdrop is not FrameworkElement bf || bf.ActualWidth < 1 || bf.ActualHeight < 1)
        {
            InvalidateBackdrop(backdrop);
            return;
        }
        var brush = RenderBackdropBrush(bf, snapshotSource);
        s_backdropCache.AddOrUpdate(backdrop, new BackdropCacheEntry { Brush = brush, Width = bf.ActualWidth, Height = bf.ActualHeight });
        BackdropInvalidated?.Invoke(backdrop);
    }

    private static ImageBrush? GetBackdropBrush(Visual backdrop, FrameworkElement bf, bool allowResize = true)
    {
        if (s_backdropCache.TryGetValue(backdrop, out var entry) && entry.Brush != null)
        {
            if (Math.Abs(entry.Width - bf.ActualWidth) < 0.5 && Math.Abs(entry.Height - bf.ActualHeight) < 0.5)
                return entry.Brush;
            if (!allowResize)
            {
                ScheduleBackdropRefresh(backdrop);
                return entry.Brush;
            }
        }

        if (bf.ActualWidth < 1 || bf.ActualHeight < 1) return null;
        var brush = RenderBackdropBrush(bf, backdrop);
        s_backdropCache.AddOrUpdate(backdrop, new BackdropCacheEntry { Brush = brush, Width = bf.ActualWidth, Height = bf.ActualHeight });
        return brush;
    }

    private static ImageBrush RenderBackdropBrush(FrameworkElement bf, Visual source)
    {
        double w = bf.ActualWidth, h = bf.ActualHeight;
        var dpi = VisualTreeHelper.GetDpi(bf);
        double scale = Math.Min(dpi.DpiScaleX, 1920.0 / Math.Max(w, h));
        if (scale < 0.25) scale = 0.25;
        var rt = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        rt.Render(source);

        int pw = rt.PixelWidth, ph = rt.PixelHeight, stride = pw * 4;
        var pixels = new byte[stride * ph];
        rt.CopyPixels(pixels, stride, 0);
        var texture = BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        texture.Freeze();

        var brush = new ImageBrush(texture) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    }

    public static readonly DependencyProperty CornerRadiusProperty =
        DependencyProperty.Register("CornerRadius", typeof(CornerRadius), typeof(LiquidGlassPanel), new PropertyMetadata(new CornerRadius(20), OnCornerChanged));
    public CornerRadius CornerRadius { get => (CornerRadius)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }



    public static readonly DependencyProperty BezelWidthProperty =
        DependencyProperty.Register("BezelWidth", typeof(double), typeof(LiquidGlassPanel), new PropertyMetadata(28.0, OnParamsChanged));
    public double BezelWidth { get => (double)GetValue(BezelWidthProperty); set => SetValue(BezelWidthProperty, value); }

    public static readonly DependencyProperty RefractionProperty =
        DependencyProperty.Register("Refraction", typeof(double), typeof(LiquidGlassPanel), new PropertyMetadata(0.55, OnParamsChanged));
    public double Refraction { get => (double)GetValue(RefractionProperty); set => SetValue(RefractionProperty, value); }

    public static readonly DependencyProperty DispersionProperty =
        DependencyProperty.Register("Dispersion", typeof(double), typeof(LiquidGlassPanel), new PropertyMetadata(0.14, OnParamsChanged));
    public double Dispersion { get => (double)GetValue(DispersionProperty); set => SetValue(DispersionProperty, value); }

    public static readonly DependencyProperty TintColorProperty =
        DependencyProperty.Register("TintColor", typeof(Color), typeof(LiquidGlassPanel), new PropertyMetadata(Color.FromArgb(0, 255, 255, 255), OnParamsChanged));
    public Color TintColor { get => (Color)GetValue(TintColorProperty); set => SetValue(TintColorProperty, value); }

    public static readonly DependencyProperty SheenStrengthProperty =
        DependencyProperty.Register("SheenStrength", typeof(double), typeof(LiquidGlassPanel), new PropertyMetadata(1.0, OnParamsChanged));
    public double SheenStrength { get => (double)GetValue(SheenStrengthProperty); set => SetValue(SheenStrengthProperty, value); }

    public static readonly DependencyProperty ShadowOpacityProperty =
        DependencyProperty.Register("ShadowOpacity", typeof(double), typeof(LiquidGlassPanel), new PropertyMetadata(0.35, OnShadowChanged));
    public double ShadowOpacity { get => (double)GetValue(ShadowOpacityProperty); set => SetValue(ShadowOpacityProperty, value); }

    public static readonly DependencyProperty ShadowBlurProperty =
        DependencyProperty.Register("ShadowBlur", typeof(double), typeof(LiquidGlassPanel), new PropertyMetadata(44.0, OnShadowChanged));
    public double ShadowBlur { get => (double)GetValue(ShadowBlurProperty); set => SetValue(ShadowBlurProperty, value); }

    public static readonly DependencyProperty ShadowDepthProperty =
        DependencyProperty.Register("ShadowDepth", typeof(double), typeof(LiquidGlassPanel), new PropertyMetadata(16.0, OnShadowChanged));
    public double ShadowDepth { get => (double)GetValue(ShadowDepthProperty); set => SetValue(ShadowDepthProperty, value); }

    public static readonly DependencyProperty EnableMouseSheenProperty =
        DependencyProperty.Register("EnableMouseSheen", typeof(bool), typeof(LiquidGlassPanel), new PropertyMetadata(true));
    public bool EnableMouseSheen { get => (bool)GetValue(EnableMouseSheenProperty); set => SetValue(EnableMouseSheenProperty, value); }

    public static readonly DependencyProperty BackdropSourceProperty =
        DependencyProperty.Register("BackdropSource", typeof(Visual), typeof(LiquidGlassPanel), new PropertyMetadata(null, OnBackdropSourceChanged));
    public Visual? BackdropSource { get => (Visual?)GetValue(BackdropSourceProperty); set => SetValue(BackdropSourceProperty, value); }
}
