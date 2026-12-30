using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace YeGoPanel.Controls;

public sealed class LiquidGlassEffect : ShaderEffect
{
    private static readonly PixelShader s_shader = LoadShader();
    private static Stream? s_stream;

    public LiquidGlassEffect()
    {
        PixelShader = s_shader;
        // A WPF default value does not trigger a dependency property change.
        foreach (var property in new[] { SizeProperty, RadiusProperty, BezelWidthProperty,
            RefractionProperty, DispersionProperty, GradeProperty, TintColorProperty,
            SheenStrengthProperty, HoverAmountProperty, BgSpanProperty, BgOriginProperty,
            BendProperty, BackdropProperty })
            UpdateShaderValue(property);
    }

    private static PixelShader LoadShader()
    {
        var info = Application.GetResourceStream(new Uri("pack://application:,,,/YeGoPanel;component/Shaders/LiquidGlass.ps"));
        var ms = new MemoryStream();
        info!.Stream.CopyTo(ms);
        ms.Position = 0;
        s_stream = ms;
        var ps = new PixelShader();
        ps.SetStreamSource(ms);
        return ps;
    }

    private static PropertyChangedCallback C(int reg) => PixelShaderConstantCallback(reg);

    public static readonly DependencyProperty SizeProperty =
        DependencyProperty.Register("Size", typeof(Point), typeof(LiquidGlassEffect), new PropertyMetadata(new Point(100, 100), C(0)));
    public Point Size { get => (Point)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    public static readonly DependencyProperty RadiusProperty =
        DependencyProperty.Register("Radius", typeof(double), typeof(LiquidGlassEffect), new PropertyMetadata(20.0, C(1)));
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    public static readonly DependencyProperty BezelWidthProperty =
        DependencyProperty.Register("BezelWidth", typeof(double), typeof(LiquidGlassEffect), new PropertyMetadata(30.0, C(2)));
    public double BezelWidth { get => (double)GetValue(BezelWidthProperty); set => SetValue(BezelWidthProperty, value); }

    public static readonly DependencyProperty RefractionProperty =
        DependencyProperty.Register("Refraction", typeof(double), typeof(LiquidGlassEffect), new PropertyMetadata(0.55, C(3)));
    public double Refraction { get => (double)GetValue(RefractionProperty); set => SetValue(RefractionProperty, value); }

    public static readonly DependencyProperty DispersionProperty =
        DependencyProperty.Register("Dispersion", typeof(double), typeof(LiquidGlassEffect), new PropertyMetadata(0.14, C(4)));
    public double Dispersion { get => (double)GetValue(DispersionProperty); set => SetValue(DispersionProperty, value); }

    public static readonly DependencyProperty GradeProperty =
        DependencyProperty.Register("Grade", typeof(Point), typeof(LiquidGlassEffect), new PropertyMetadata(new Point(1.26, -0.13), C(5)));
    public Point Grade { get => (Point)GetValue(GradeProperty); set => SetValue(GradeProperty, value); }

    public static readonly DependencyProperty ContrastProperty =
        DependencyProperty.Register("Contrast", typeof(double), typeof(LiquidGlassEffect), new PropertyMetadata(1.2));
    public double Contrast { get => (double)GetValue(ContrastProperty); set => SetValue(ContrastProperty, value); }

    public static readonly DependencyProperty BrightnessProperty =
        DependencyProperty.Register("Brightness", typeof(double), typeof(LiquidGlassEffect), new PropertyMetadata(1.05));
    public double Brightness { get => (double)GetValue(BrightnessProperty); set => SetValue(BrightnessProperty, value); }

    public static readonly DependencyProperty TintColorProperty =
        DependencyProperty.Register("TintColor", typeof(Color), typeof(LiquidGlassEffect), new PropertyMetadata(Color.FromArgb(0, 255, 255, 255), C(6)));
    public Color TintColor { get => (Color)GetValue(TintColorProperty); set => SetValue(TintColorProperty, value); }

    public static readonly DependencyProperty SheenStrengthProperty =
        DependencyProperty.Register("SheenStrength", typeof(double), typeof(LiquidGlassEffect), new PropertyMetadata(1.0, C(7)));
    public double SheenStrength { get => (double)GetValue(SheenStrengthProperty); set => SetValue(SheenStrengthProperty, value); }

    public static readonly DependencyProperty HoverAmountProperty =
        DependencyProperty.Register("HoverAmount", typeof(double), typeof(LiquidGlassEffect), new PropertyMetadata(0.0, C(8)));
    public double HoverAmount { get => (double)GetValue(HoverAmountProperty); set => SetValue(HoverAmountProperty, value); }

    public static readonly DependencyProperty BgSpanProperty =
        DependencyProperty.Register("BgSpan", typeof(Point), typeof(LiquidGlassEffect), new PropertyMetadata(new Point(1, 1), C(9)));
    public Point BgSpan { get => (Point)GetValue(BgSpanProperty); set => SetValue(BgSpanProperty, value); }

    public static readonly DependencyProperty BgOriginProperty =
        DependencyProperty.Register("BgOrigin", typeof(Point), typeof(LiquidGlassEffect), new PropertyMetadata(new Point(0, 0), C(10)));
    public Point BgOrigin { get => (Point)GetValue(BgOriginProperty); set => SetValue(BgOriginProperty, value); }

    public static readonly DependencyProperty BendProperty =
        DependencyProperty.Register("Bend", typeof(Point), typeof(LiquidGlassEffect), new PropertyMetadata(new Point(1, 1), C(11)));
    public Point Bend { get => (Point)GetValue(BendProperty); set => SetValue(BendProperty, value); }

    public static readonly DependencyProperty BackdropProperty =
        RegisterPixelShaderSamplerProperty("Backdrop", typeof(LiquidGlassEffect), 1, SamplingMode.Bilinear);
    public Brush? Backdrop { get => (Brush?)GetValue(BackdropProperty); set => SetValue(BackdropProperty, value); }
}
