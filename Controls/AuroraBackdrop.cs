using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using YeGoPanel.Models;

namespace YeGoPanel.Controls;

/// <summary>
/// Full-bleed ambient background: a single pre-baked opaque base (gradient, vignette, depth, grain)
/// with one combined glow bitmap drifting above it on render-thread transforms. Keeping only two
/// full-screen layers per frame avoids WPF multi-static-layer intermediate targets so 4K stays at 60Hz.
/// </summary>
public sealed class AuroraBackdrop : Grid
{
    private static BitmapImage? s_noise;
    private sealed class BakedTheme
    {
        public ImageBrush BaseBrush = null!;
        public BitmapSource GlowBitmap = null!;
        public double MinX, MinY, W, H;
    }
    private static readonly System.Collections.Generic.Dictionary<string, BakedTheme> s_bakedCache = new();

    private ThemePalette _palette = ThemeCatalog.All[0];
    private bool _motion;
    private bool _applied;
    private FrameworkElement? _current;

    private sealed record GlowSpec(Color Color, byte Alpha, double Left, double Top, double Width, double Height);

    public AuroraBackdrop()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public void ApplyPalette(ThemePalette palette, bool animate = true)
    {
        _palette = palette;
        var layer = Build(palette, _motion);
        if (!_applied || !animate || _current == null)
        {
            Children.Clear();
            Children.Add(layer);
            _current = layer;
            _applied = true;
            if (ActualWidth >= 1 && ActualHeight >= 1)
            {
                layer.Measure(new Size(ActualWidth, ActualHeight));
                layer.Arrange(new Rect(0, 0, ActualWidth, ActualHeight));
                LiquidGlassPanel.SnapshotBackdrop(this, layer);
            }
            else LiquidGlassPanel.InvalidateBackdrop(this);
            return;
        }

        var old = _current;
        Children.Add(layer);
        layer.Measure(new Size(ActualWidth, ActualHeight));
        layer.Arrange(new Rect(0, 0, ActualWidth, ActualHeight));
        LiquidGlassPanel.SnapshotBackdrop(this, layer);
        layer.Opacity = 0;
        var fade = new DoubleAnimation(1, TimeSpan.FromMilliseconds(480))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        fade.Completed += (_, _) =>
        {
            if (Children.Contains(old)) Children.Remove(old);
        };
        layer.BeginAnimation(OpacityProperty, fade);
        _current = layer;
    }

    public void SetMotion(bool motion)
    {
        if (_motion == motion) return;
        _motion = motion;
        if (!_applied) return;
        var layer = Build(_palette, _motion);
        Children.Clear();
        Children.Add(layer);
        _current = layer;
        if (ActualWidth > 0 && ActualHeight > 0)
        {
            layer.Measure(RenderSize);
            layer.Arrange(new Rect(RenderSize));
        }
        LiquidGlassPanel.InvalidateBackdrop(this);
    }

    private static FrameworkElement Build(ThemePalette p, bool motion)
    {
        var layer = new Grid { ClipToBounds = true };

        if (!s_bakedCache.TryGetValue(p.Id, out var baked))
        {
            baked = new BakedTheme();
            var baseBmp = BuildBaseBitmap(p);
            var baseBrush = new ImageBrush(baseBmp) { Stretch = Stretch.Fill };
            baseBrush.Freeze();
            baked.BaseBrush = baseBrush;

            var glows = new[]
            {
                new GlowSpec(p.GlowA, 180, -300, -430, 1320, 1260),
                new GlowSpec(p.GlowB, 172, 990, 130, 1320, 1260),
                new GlowSpec(p.GlowC, 122, 1270, -390, 1060, 960),
                new GlowSpec(p.GlowA, 96, -370, 510, 1060, 960),
                new GlowSpec(p.GlowB, 108, 210, 660, 980, 740),
                new GlowSpec(p.GlowA, 96, 1080, 660, 980, 740),
                new GlowSpec(Colors.White, 22, 360, 100, 1200, 800)
            };

            double bMinX = double.MaxValue, bMinY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var g in glows)
            {
                bMinX = Math.Min(bMinX, g.Left); bMinY = Math.Min(bMinY, g.Top);
                maxX = Math.Max(maxX, g.Left + g.Width); maxY = Math.Max(maxY, g.Top + g.Height);
            }
            double bw = maxX - bMinX, bh = maxY - bMinY;
            var host = new Canvas { Width = bw, Height = bh };
            foreach (var spec in glows)
            {
                var brush = new RadialGradientBrush { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.5, RadiusY = 0.5 };
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(spec.Alpha, spec.Color.R, spec.Color.G, spec.Color.B), 0.0));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(spec.Alpha * 0.56), spec.Color.R, spec.Color.G, spec.Color.B), 0.38));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(spec.Alpha * 0.20), spec.Color.R, spec.Color.G, spec.Color.B), 0.70));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, spec.Color.R, spec.Color.G, spec.Color.B), 1.0));
                brush.Freeze();
                var ellipse = new Ellipse { Width = spec.Width, Height = spec.Height, Fill = brush };
                Canvas.SetLeft(ellipse, spec.Left - bMinX);
                Canvas.SetTop(ellipse, spec.Top - bMinY);
                host.Children.Add(ellipse);
            }
            host.Measure(new Size(bw, bh));
            host.Arrange(new Rect(0, 0, bw, bh));
            const double texScale = 0.5;
            var rt = new RenderTargetBitmap((int)(bw * texScale), (int)(bh * texScale), 96 * texScale, 96 * texScale, PixelFormats.Pbgra32);
            rt.Render(host);
            baked.GlowBitmap = ToFrozenBitmap(rt);
            baked.MinX = bMinX; baked.MinY = bMinY; baked.W = bw; baked.H = bh;
            s_bakedCache[p.Id] = baked;
        }

        layer.Background = baked.BaseBrush;
        var canvas = new Canvas { Width = 1920, Height = 1080 };
        double w = baked.W, h = baked.H, minX = baked.MinX, minY = baked.MinY;
        var glowBitmap = baked.GlowBitmap;
        var glowImage = new Image
        {
            Source = glowBitmap,
            Width = w,
            Height = h,
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapScalingMode(glowImage, BitmapScalingMode.Linear);
        Canvas.SetLeft(glowImage, minX);
        Canvas.SetTop(glowImage, minY);
        canvas.Children.Add(glowImage);

        layer.Children.Add(new Viewbox { Stretch = Stretch.Fill, Child = canvas });

        if (motion)
        {
            var transform = new TranslateTransform();
            glowImage.RenderTransform = transform;
            transform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, 95, TimeSpan.FromSeconds(28))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            });
            transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -42, TimeSpan.FromSeconds(34))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            });
        }

        return layer;
    }

    private static BitmapSource BuildBaseBitmap(ThemePalette p)
    {
        var host = new Grid { Width = 1920, Height = 1080 };
        host.Children.Add(new Border { Background = p.CreateBackgroundBrush() });

        var vignette = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.46),
            RadiusX = 0.74,
            RadiusY = 0.82
        };
        vignette.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.0));
        vignette.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.52));
        vignette.GradientStops.Add(new GradientStop(Color.FromArgb(84, 0, 0, 0), 0.82));
        vignette.GradientStops.Add(new GradientStop(Color.FromArgb(212, 0, 0, 0), 1.0));
        host.Children.Add(new Border { Background = vignette });

        var depth = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        depth.GradientStops.Add(new GradientStop(Color.FromArgb(16, 255, 255, 255), 0.0));
        depth.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.28));
        depth.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.62));
        depth.GradientStops.Add(new GradientStop(Color.FromArgb(70, 0, 0, 0), 1.0));
        host.Children.Add(new Border { Background = depth });

        try
        {
            var noise = s_noise;
            if (noise == null)
            {
                noise = new BitmapImage(new Uri("pack://application:,,,/YeGoPanel;component/Assets/noise.png", UriKind.Absolute));
                noise.Freeze();
                s_noise = noise;
            }
            var grain = new ImageBrush(noise)
            {
                TileMode = TileMode.Tile,
                Stretch = Stretch.None,
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, 192, 192),
                Opacity = 0.022
            };
            grain.Freeze();
            host.Children.Add(new Border { Background = grain });
        }
        catch
        {
            // Grain is pure decoration.
        }

        host.Measure(new Size(1920, 1080));
        host.Arrange(new Rect(0, 0, 1920, 1080));
        var rt = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
        rt.Render(host);
        return ToFrozenBitmap(rt);
    }

    private static BitmapSource ToFrozenBitmap(BitmapSource source)
    {
        int pw = source.PixelWidth, ph = source.PixelHeight, stride = pw * 4;
        var pixels = new byte[stride * ph];
        source.CopyPixels(pixels, stride, 0);
        var bmp = BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        bmp.Freeze();
        return bmp;
    }
}
