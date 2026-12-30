using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace YeGoPanel.Controls;

/// <summary>
/// A single split-flap digit card. Flips run as render-thread Storyboard animations over
/// cached glyph layers so CFF font outlines and shadows are not re-rasterized every frame.
/// </summary>
public sealed class FlipDigit : Grid
{
    public const double CardWidth = 236;
    public const double CardHeight = 338;
    private const double SeamGap = 4;
    private const double HalfHeight = (CardHeight - SeamGap) / 2.0;
    private const double Corner = 26;

    private static readonly Brush TextBrush = MakeBrush("#F7F3EA");
    private static readonly Brush TopStaticBrush = MakeVerticalGradient("#343845", 0.0, "#262A35", 0.42, "#1E212B", 1.0);
    private static readonly Brush BottomStaticBrush = MakeVerticalGradient("#15171D", 0.0, "#111318", 0.55, "#0C0D12", 1.0);
    private static readonly Brush TopFlapBrush = MakeVerticalGradient("#3B3F4E", 0.0, "#2A2E3A", 0.5, "#222531", 1.0);
    private static readonly Brush BottomFlapBrush = MakeVerticalGradient("#222531", 0.0, "#1A1D25", 0.5, "#12141A", 1.0);
    private static readonly Brush PinFill = MakeBrush("#05060A");
    private static readonly Brush PinStroke = MakeBrush("#40FFFFFF");

    private readonly Image _topStaticImage;
    private readonly Image _bottomStaticImage;
    private readonly Image _topFlapImage;
    private readonly Image _bottomFlapImage;
    private static readonly BitmapSource[] s_digitBitmaps = new BitmapSource[10];
    private readonly Grid _topFlapLayer;
    private readonly Grid _bottomFlapLayer;
    private readonly Border _topFlapShade;
    private readonly Border _bottomFlapShade;
    private readonly ScaleTransform _topScale = new(1, 1);
    private readonly ScaleTransform _bottomScale = new(1, 0.015);

    private int _current = -1;
    private int _animTo;
    private bool _animating;
    private Storyboard? _storyboard;

    public FlipDigit()
    {
        Width = CardWidth;
        Height = CardHeight;
        SnapsToDevicePixels = false;
        UseLayoutRounding = false;
        IsHitTestVisible = false;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);

        // Soft depth shadow drawn as plain geometry instead of a per-frame bitmap effect.
        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(Corner),
            Background = MakeBrush("#59000000"),
            Margin = new Thickness(0, 12, 0, -4)
        });

        var backplate = new Border
        {
            CornerRadius = new CornerRadius(Corner),
            Background = MakeBrush("#08090D")
        };
        Children.Add(backplate);

        // Bottom static half (shows old value while the new flap unfolds over it).
        var bottomStatic = CreateHalfContainer(top: false);
        bottomStatic.Children.Add(CreateHalfBackground(top: false, staticLayer: true));
        _bottomStaticImage = AddDigitImage(bottomStatic, top: false);
        Children.Add(bottomStatic);

        // Top static half (new value, revealed as the old top flap falls).
        var topStatic = CreateHalfContainer(top: true);
        topStatic.Children.Add(CreateHalfBackground(top: true, staticLayer: true));
        _topStaticImage = AddDigitImage(topStatic, top: true);
        Children.Add(topStatic);

        // Top flap layer (old value folding down toward the seam).
        _topFlapLayer = CreateHalfContainer(top: true);
        _topFlapLayer.RenderTransform = _topScale;
        _topFlapLayer.RenderTransformOrigin = new Point(0.5, 1);
        _topFlapLayer.Visibility = Visibility.Collapsed;
        _topFlapLayer.Children.Add(CreateHalfBackground(top: true, staticLayer: false));
        _topFlapImage = AddDigitImage(_topFlapLayer, top: true);
        _topFlapShade = new Border
        {
            Background = MakeBrush("#D9080A0F"),
            CornerRadius = new CornerRadius(Corner, Corner, 0, 0),
            Opacity = 0
        };
        _topFlapLayer.Children.Add(_topFlapShade);
        Children.Add(_topFlapLayer);

        // Bottom flap layer (new value unfolding from the seam downward).
        _bottomFlapLayer = CreateHalfContainer(top: false);
        _bottomFlapLayer.RenderTransform = _bottomScale;
        _bottomFlapLayer.RenderTransformOrigin = new Point(0.5, 0);
        _bottomFlapLayer.Visibility = Visibility.Collapsed;
        _bottomFlapLayer.Children.Add(CreateHalfBackground(top: false, staticLayer: false));
        _bottomFlapImage = AddDigitImage(_bottomFlapLayer, top: false);
        _bottomFlapShade = new Border
        {
            Background = MakeBrush("#D9080A0F"),
            CornerRadius = new CornerRadius(0, 0, Corner, Corner),
            Opacity = 0.6
        };
        _bottomFlapLayer.Children.Add(_bottomFlapShade);
        Children.Add(_bottomFlapLayer);

        AddPin(horizontalAlignment: HorizontalAlignment.Left);
        AddPin(horizontalAlignment: HorizontalAlignment.Right);

        PreWarmDigits();
        SetValue(0, animate: false);
    }

    public int Value => _current;

    public void SetValue(int value, bool animate)
    {
        value = Math.Clamp(value, 0, 9);
        if (value == _current) return;

        if (!animate || _current < 0)
        {
            StopAnimation();
            _current = value;
            ApplyRest(value);
            return;
        }

        if (_animating)
        {
            StopAnimation();
            ApplyRest(_animTo);
            _current = _animTo;
            if (value == _current) return;
        }

        int from = _current;
        _current = value;
        _animTo = value;
        StartAnimation(from, value);
    }

    public void SnapTo(int value)
    {
        value = Math.Clamp(value, 0, 9);
        StopAnimation();
        _current = value;
        ApplyRest(value);
    }

    private void ApplyRest(int value)
    {
        var bmp = GetDigitBitmap(value);
        _topStaticImage.Source = bmp;
        _bottomStaticImage.Source = bmp;
        _topFlapImage.Source = bmp;
        _bottomFlapImage.Source = bmp;
        _topFlapLayer.Visibility = Visibility.Collapsed;
        _bottomFlapLayer.Visibility = Visibility.Collapsed;
        _topScale.ScaleY = 1;
        _bottomScale.ScaleY = 1;
        _topFlapShade.Opacity = 0;
        _bottomFlapShade.Opacity = 0;
    }

    private void StartAnimation(int from, int to)
    {
        _topStaticImage.Source = GetDigitBitmap(to);
        _bottomStaticImage.Source = GetDigitBitmap(from);
        _topFlapImage.Source = GetDigitBitmap(from);
        _bottomFlapImage.Source = GetDigitBitmap(to);

        _topScale.ScaleY = 1;
        _bottomScale.ScaleY = 0.012;
        _topFlapShade.Opacity = 0;
        _bottomFlapShade.Opacity = 0.62;
        _topFlapLayer.Visibility = Visibility.Visible;
        _bottomFlapLayer.Visibility = Visibility.Visible;

        // Target FrameworkElement layers via RenderTransform property path: targeting ScaleTransform
        // instances directly does not bind in code-only Storyboards, while direct BeginAnimation
        // on a transform does not raise AnimationTimeline.Completed.
        var sb = new Storyboard { FillBehavior = FillBehavior.Stop };
        AddAnimation(sb, _topFlapLayer, "(UIElement.RenderTransform).(ScaleTransform.ScaleY)", 1, 0.012, 0.0, 0.26, new QuadraticEase { EasingMode = EasingMode.EaseIn });
        AddAnimation(sb, _topFlapShade, nameof(Opacity), 0, 0.65, 0.0, 0.26, new QuadraticEase { EasingMode = EasingMode.EaseIn });
        AddAnimation(sb, _bottomFlapLayer, "(UIElement.RenderTransform).(ScaleTransform.ScaleY)", 0.012, 1, 0.24, 0.31, new CubicEase { EasingMode = EasingMode.EaseOut });
        AddAnimation(sb, _bottomFlapShade, nameof(Opacity), 0.62, 0, 0.24, 0.31, new CubicEase { EasingMode = EasingMode.EaseOut });

        sb.Completed += OnStoryboardCompleted;
        _storyboard = sb;
        _animating = true;
        sb.Begin(this);
    }

    private static void AddAnimation(Storyboard sb, DependencyObject target, string propertyPath, double from, double to, double delaySeconds, double durationSeconds, IEasingFunction ease)
    {
        var anim = new DoubleAnimation(from, to, new Duration(TimeSpan.FromSeconds(durationSeconds)))
        {
            BeginTime = TimeSpan.FromSeconds(delaySeconds),
            EasingFunction = ease
        };
        Storyboard.SetTarget(anim, target);
        Storyboard.SetTargetProperty(anim, new PropertyPath(propertyPath));
        sb.Children.Add(anim);
    }

    private void OnStoryboardCompleted(object? sender, EventArgs e)
    {
        StopAnimation();
        ApplyRest(_animTo);
    }

    private void StopAnimation()
    {
        if (_storyboard != null)
        {
            _storyboard.Completed -= OnStoryboardCompleted;
            _storyboard.Remove(this);
            _storyboard = null;
        }
        _animating = false;
    }

    private static Grid CreateHalfContainer(bool top)
    {
        return new Grid
        {
            Width = CardWidth,
            Height = HalfHeight,
            ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom
        };
    }

    private static Border CreateHalfBackground(bool top, bool staticLayer)
    {
        Brush fill = top
            ? (staticLayer ? TopStaticBrush : TopFlapBrush)
            : (staticLayer ? BottomStaticBrush : BottomFlapBrush);
        return new Border
        {
            Background = fill,
            CornerRadius = top ? new CornerRadius(Corner, Corner, 0, 0) : new CornerRadius(0, 0, Corner, Corner)
        };
    }

    private static Image AddDigitImage(Grid halfHost, bool top)
    {
        // Pre-rendered digit bitmaps swap without font rasterization, layout or BitmapCache rebuilds.
        var image = new Image
        {
            Width = CardWidth,
            Height = CardHeight,
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom,
            Source = GetDigitBitmap(0)
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.Linear);
        halfHost.Children.Add(image);
        return image;
    }

    public static void PreWarmDigits()
    {
        for (int i = 0; i < 10; i++) GetDigitBitmap(i);
    }

    private static BitmapSource GetDigitBitmap(int digit)
    {
        var cached = s_digitBitmaps[digit];
        if (cached != null) return cached;

        var host = new Grid { Width = CardWidth, Height = CardHeight };
        var text = new TextBlock
        {
            Text = digit.ToString(),
            FontFamily = ResolveFont(),
            FontSize = 246,
            FontWeight = FontWeights.Bold,
            Foreground = TextBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight
        };
        host.Children.Add(text);
        host.Measure(new Size(CardWidth, CardHeight));
        host.Arrange(new Rect(0, 0, CardWidth, CardHeight));

        const double scale = 2.0;
        var bmp = new RenderTargetBitmap(
            (int)Math.Round(CardWidth * scale),
            (int)Math.Round(CardHeight * scale),
            96 * scale, 96 * scale,
            PixelFormats.Pbgra32);
        bmp.Render(host);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;
        var plain = new BitmapImage();
        plain.BeginInit();
        plain.CacheOption = BitmapCacheOption.OnLoad;
        plain.StreamSource = stream;
        plain.EndInit();
        plain.Freeze();
        s_digitBitmaps[digit] = plain;
        return plain;
    }

    private void AddPin(HorizontalAlignment horizontalAlignment)
    {
        var pin = new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = PinFill,
            Stroke = PinStroke,
            StrokeThickness = 1,
            HorizontalAlignment = horizontalAlignment,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = horizontalAlignment == HorizontalAlignment.Left
                ? new Thickness(11, CardHeight / 2 - 4, 0, 0)
                : new Thickness(0, CardHeight / 2 - 4, 11, 0)
        };
        Children.Add(pin);
    }

    private static FontFamily ResolveFont()
    {
        if (Application.Current?.TryFindResource("FontDisplay") is FontFamily family)
            return family;
        return new FontFamily("Segoe UI");
    }

    private static SolidColorBrush MakeBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush MakeVerticalGradient(string c0, double o0, string c1, double o1, string c2, double o2)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c0)!, o0));
        b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c1)!, o1));
        b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c2)!, o2));
        b.Freeze();
        return b;
    }
}
