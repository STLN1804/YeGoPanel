using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using YeGoPanel.Models;
using YeGoPanel.Services;

namespace YeGoPanel.Views;

public partial class LiquidGlassClockView : UserControl
{
    private const double ProgressTrackWidth = 520.0;
    private static readonly string[] Weekdays = { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };

    private readonly SolidColorBrush _accentBrush = new(Colors.White);
    private bool _initialized;

    public LiquidGlassClockView()
    {
        InitializeComponent();
    }

    public void ApplyPalette(ThemePalette palette)
    {
        _accentBrush.Color = palette.Accent;
        LunarDot.Fill = _accentBrush;
        Colon1Top.Fill = _accentBrush;
        Colon1Bottom.Fill = _accentBrush;
        Colon2Top.Fill = _accentBrush;
        Colon2Bottom.Fill = _accentBrush;
        ProgressBrush.GradientStops[0].Color = palette.Accent;
        ProgressBrush.GradientStops[1].Color = palette.Accent2;

        Color tint = Color.FromArgb(20, palette.Accent.R, palette.Accent.G, palette.Accent.B);
        HourCard.TintColor = tint;
        MinuteCard.TintColor = tint;
        SecondCard.TintColor = tint;
    }

    public void Update(DateTime now, AppSettings settings, bool animate)
    {
        int hour = settings.Use24Hour ? now.Hour : (now.Hour % 12 == 0 ? 12 : now.Hour % 12);
        string hs = hour.ToString(settings.Use24Hour ? "00" : "0", CultureInfo.InvariantCulture);
        string ms = now.Minute.ToString("00", CultureInfo.InvariantCulture);
        string ss = now.Second.ToString("00", CultureInfo.InvariantCulture);

        SetText(HourText, hs, animate && _initialized);
        SetText(MinuteText, ms, animate && _initialized);
        SetText(SecondText, ss, animate && _initialized);
        _initialized = true;

        var secVis = settings.ShowSeconds ? Visibility.Visible : Visibility.Collapsed;
        if (SecondCard.Visibility != secVis) SecondCard.Visibility = secVis;
        if (SecondColon.Visibility != secVis) SecondColon.Visibility = secVis;

        SolarDateText.Text = $"{now:yyyy年M月d日} {Weekdays[(int)now.DayOfWeek]}";
        string lunar = settings.ShowLunar ? LunarFormatter.Format(now) : "";
        var lunarVis = lunar.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        LunarDot.Visibility = lunarVis;
        LunarDateText.Visibility = lunarVis;
        if (LunarDateText.Text != lunar) LunarDateText.Text = lunar;

        AmPmText.Visibility = settings.Use24Hour ? Visibility.Collapsed : Visibility.Visible;
        AmPmText.Text = now.Hour < 12 ? "上午" : "下午";

        ProgressPanel.Visibility = settings.ShowProgress ? Visibility.Visible : Visibility.Collapsed;
        if (settings.ShowProgress)
        {
            double fraction = (now.Hour * 3600 + now.Minute * 60 + now.Second) / 86400.0;
            ProgressPercentText.Text = $"{(int)Math.Floor(fraction * 100)}%";
            ProgressFill.Width = Math.Max(0.0, ProgressTrackWidth * fraction);
        }
    }

    private static void SetText(TextBlock tb, string value, bool animate)
    {
        if (tb.Text == value) return;
        tb.Text = value;
        if (!animate) return;
        tb.BeginAnimation(OpacityProperty, new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(320))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }
}
