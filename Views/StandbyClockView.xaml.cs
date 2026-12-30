using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using YeGoPanel.Models;
using YeGoPanel.Services;

namespace YeGoPanel.Views;

public partial class StandbyClockView : UserControl
{
    private const double ProgressTrackWidth = 520.0;
    private static readonly string[] Weekdays = { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };

    private readonly Run _amPmRun;
    private readonly Run _mainRun;
    private readonly Run _secondsRun;
    private readonly SolidColorBrush _accentBrush = new(Colors.White);

    public StandbyClockView()
    {
        InitializeComponent();

        _amPmRun = new Run("")
        {
            FontFamily = (FontFamily)FindResource("FontUI"),
            FontSize = 66,
            FontWeight = FontWeights.Medium,
            Foreground = new SolidColorBrush(Color.FromArgb(210, 255, 255, 255))
        };
        _mainRun = new Run("09:41") { FontWeight = FontWeights.Bold };
        _secondsRun = new Run(" 26")
        {
            FontSize = 184,
            FontWeight = FontWeights.SemiBold,
            Foreground = _accentBrush
        };

        TimeText.Inlines.Add(_amPmRun);
        TimeText.Inlines.Add(_mainRun);
        TimeText.Inlines.Add(_secondsRun);
    }

    public void ApplyPalette(ThemePalette palette)
    {
        _accentBrush.Color = palette.Accent;
        LunarDot.Fill = _accentBrush;
        ProgressPercentText.Foreground = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)) { Opacity = 0.95 };
        var stops = ProgressBrush.GradientStops;
        stops[0].Color = palette.Accent;
        stops[1].Color = palette.Accent2;
    }

    public void Update(DateTime now, AppSettings settings)
    {
        bool use24 = settings.Use24Hour;
        _amPmRun.Text = use24 ? "" : (now.Hour < 12 ? "上午 " : "下午 ");
        int hour = use24 ? now.Hour : (now.Hour % 12 == 0 ? 12 : now.Hour % 12);
        string hourText = use24 ? hour.ToString("00", CultureInfo.InvariantCulture) : hour.ToString(CultureInfo.InvariantCulture);
        _mainRun.Text = $"{hourText}:{now.Minute:00}";
        _secondsRun.Text = settings.ShowSeconds ? " " + now.Second.ToString("00", CultureInfo.InvariantCulture) : "";

        SolarDateText.Text = $"{now:yyyy年M月d日} {Weekdays[(int)now.DayOfWeek]}";

        bool showLunar = settings.ShowLunar;
        string lunar = showLunar ? LunarFormatter.Format(now) : "";
        LunarDot.Visibility = lunar.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        LunarDateText.Visibility = lunar.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        LunarDateText.Text = lunar;

        ProgressPanel.Visibility = settings.ShowProgress ? Visibility.Visible : Visibility.Collapsed;
        if (settings.ShowProgress)
        {
            double seconds = now.Hour * 3600 + now.Minute * 60 + now.Second;
            double fraction = seconds / 86400.0;
            ProgressPercentText.Text = $"{(int)Math.Floor(fraction * 100)}%";
            ProgressFill.Width = Math.Max(0.0, ProgressTrackWidth * fraction);
        }
    }
}
