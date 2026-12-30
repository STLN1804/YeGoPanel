using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using YeGoPanel.Controls;
using YeGoPanel.Models;
using YeGoPanel.Services;

namespace YeGoPanel.Views;

public partial class FlipClockView : UserControl
{
    private const double ProgressTrackWidth = 520.0;
    private const double GroupWidth = FlipDigit.CardWidth * 2 + 14;
    private const double LabelRowHeight = 36;
    private const double ColonWidth = 78;

    private static readonly string[] Weekdays = { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };

    private readonly FlipDigit _hourTens = new();
    private readonly FlipDigit _hourOnes = new();
    private readonly FlipDigit _minuteTens = new();
    private readonly FlipDigit _minuteOnes = new();
    private readonly FlipDigit _secondTens = new();
    private readonly FlipDigit _secondOnes = new();
    private readonly List<Ellipse> _colonDots = new();
    private readonly SolidColorBrush _accentBrush = new(Colors.White);

    private Grid _secondGroup = null!;
    private Grid _secondColon = null!;
    private bool _built;
    private bool _initialized;
    private bool _lastShowSeconds = true;

    public FlipClockView()
    {
        InitializeComponent();
        BuildCards();
    }

    public void ApplyPalette(ThemePalette palette)
    {
        _accentBrush.Color = palette.Accent;
        foreach (var dot in _colonDots)
            dot.Fill = _accentBrush;
        LunarDot.Fill = _accentBrush;

        var stops = ProgressBrush.GradientStops;
        stops[0].Color = palette.Accent;
        stops[1].Color = palette.Accent2;

        var glow = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        Color c = palette.Accent;
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(46, c.R, c.G, c.B), 0.0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(20, c.R, c.G, c.B), 0.42));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1.0));
        glow.Freeze();
        CardsGlow.Fill = glow;
    }

    public void Update(DateTime now, AppSettings settings, bool animate)
    {
        bool layoutChanged = settings.ShowSeconds != _lastShowSeconds;
        if (layoutChanged)
        {
            var visibility = settings.ShowSeconds ? Visibility.Visible : Visibility.Collapsed;
            _secondGroup.Visibility = visibility;
            _secondColon.Visibility = visibility;
            _lastShowSeconds = settings.ShowSeconds;
        }

        bool useAnimate = animate && _initialized && !layoutChanged;
        bool use24 = settings.Use24Hour;
        int hour = use24 ? now.Hour : (now.Hour % 12 == 0 ? 12 : now.Hour % 12);
        string digits = string.Create(CultureInfo.InvariantCulture, $"{hour:00}{now.Minute:00}{now.Second:00}");

        _hourTens.SetValue(digits[0] - '0', useAnimate);
        _hourOnes.SetValue(digits[1] - '0', useAnimate);
        _minuteTens.SetValue(digits[2] - '0', useAnimate);
        _minuteOnes.SetValue(digits[3] - '0', useAnimate);
        _secondTens.SetValue(digits[4] - '0', useAnimate);
        _secondOnes.SetValue(digits[5] - '0', useAnimate);
        _initialized = true;

        string solar = $"{now:yyyy年M月d日} {Weekdays[(int)now.DayOfWeek]}";
        if (SolarDateText.Text != solar) SolarDateText.Text = solar;
        bool showLunar = settings.ShowLunar;
        string lunar = showLunar ? LunarFormatter.Format(now) : "";
        if (LunarDot.Visibility != (lunar.Length > 0 ? Visibility.Visible : Visibility.Collapsed))
            LunarDot.Visibility = lunar.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (LunarDateText.Visibility != (lunar.Length > 0 ? Visibility.Visible : Visibility.Collapsed))
            LunarDateText.Visibility = lunar.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (LunarDateText.Text != lunar) LunarDateText.Text = lunar;

        AmPmBadge.Visibility = use24 ? Visibility.Collapsed : Visibility.Visible;
        string ampm = now.Hour < 12 ? "上午" : "下午";
        if (AmPmText.Text != ampm) AmPmText.Text = ampm;

        ProgressPanel.Visibility = settings.ShowProgress ? Visibility.Visible : Visibility.Collapsed;
        if (settings.ShowProgress)
        {
            double seconds = now.Hour * 3600 + now.Minute * 60 + now.Second;
            double fraction = seconds / 86400.0;
            string pct = $"{(int)Math.Floor(fraction * 100)}%";
            if (ProgressPercentText.Text != pct) ProgressPercentText.Text = pct;
            double w = Math.Max(0.0, Math.Round(ProgressTrackWidth * fraction, 1));
            if (Math.Abs(ProgressFill.Width - w) > 0.01) ProgressFill.Width = w;
        }
    }

    private void BuildCards()
    {
        if (_built) return;
        _built = true;

        var hourGroup = BuildGroup(_hourTens, _hourOnes, "时 · HOURS");
        var minuteGroup = BuildGroup(_minuteTens, _minuteOnes, "分 · MINUTES");
        _secondGroup = BuildGroup(_secondTens, _secondOnes, "秒 · SECONDS");
        var colon1 = BuildColon();
        _secondColon = BuildColon();

        CardsHost.Children.Add(hourGroup);
        CardsHost.Children.Add(colon1);
        CardsHost.Children.Add(minuteGroup);
        CardsHost.Children.Add(_secondColon);
        CardsHost.Children.Add(_secondGroup);
    }

    private static Grid BuildGroup(FlipDigit first, FlipDigit second, string label)
    {
        var group = new Grid { Width = GroupWidth, VerticalAlignment = VerticalAlignment.Top };
        group.RowDefinitions.Add(new RowDefinition { Height = new GridLength(FlipDigit.CardHeight) });
        group.RowDefinitions.Add(new RowDefinition { Height = new GridLength(LabelRowHeight) });

        var cards = new StackPanel { Orientation = Orientation.Horizontal };
        cards.Children.Add(first);
        second.Margin = new Thickness(14, 0, 0, 0);
        cards.Children.Add(second);
        Grid.SetRow(cards, 0);
        group.Children.Add(cards);

        var caption = new TextBlock
        {
            Text = label,
            FontSize = 18,
            FontWeight = FontWeights.Medium,
            Foreground = new SolidColorBrush(Color.FromArgb(118, 214, 222, 240)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0),
            FontFamily = Application.Current?.TryFindResource("FontUI") as FontFamily ?? new FontFamily("Microsoft YaHei UI")
        };
        Grid.SetRow(caption, 1);
        group.Children.Add(caption);
        return group;
    }

    private Grid BuildColon()
    {
        double totalHeight = FlipDigit.CardHeight + LabelRowHeight;
        var grid = new Grid
        {
            Width = ColonWidth,
            Height = totalHeight,
            VerticalAlignment = VerticalAlignment.Top
        };
        // Dots sit around the vertical centre of the cards (centres at +-46px from card centre).
        double firstDotTop = FlipDigit.CardHeight / 2.0 - 46 - 7;
        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, firstDotTop, 0, 0)
        };
        var topDot = new Ellipse { Width = 14, Height = 14, Fill = _accentBrush };
        var bottomDot = new Ellipse { Width = 14, Height = 14, Fill = _accentBrush, Margin = new Thickness(0, 78, 0, 0) };
        _colonDots.Add(topDot);
        _colonDots.Add(bottomDot);
        stack.Children.Add(topDot);
        stack.Children.Add(bottomDot);
        grid.Children.Add(stack);
        return grid;
    }
}
