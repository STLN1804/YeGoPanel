using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using YeGoPanel.Models;
using YeGoPanel.Services;
using Microsoft.Win32;
using Path = System.IO.Path;

namespace YeGoPanel.Views;

public partial class SettingsView : UserControl
{
    private readonly ISettingsHost _host;
    private readonly Dictionary<string, (Border Card, TextBlock Check)> _themeCards = new();
    private readonly Dictionary<ClockStyle, (Border Card, TextBlock Check)> _styleCards = new();
    private readonly List<(Button Chip, MonitorOption Monitor)> _monitorChips = new();
    private readonly DispatcherTimer _inlineToastTimer = new();

    private bool _loading;
    private bool _navReady;
    private bool _editorLoading;
    private string? _editingId;

    private static readonly Color CardIdleBorder = Color.FromArgb(26, 255, 255, 255);
    private static readonly Color CardIdleBackground = Color.FromArgb(14, 255, 255, 255);
    private static readonly Color CardHoverBackground = Color.FromArgb(24, 255, 255, 255);

    public SettingsView(ISettingsHost host)
    {
        _host = host;
        InitializeComponent();

        _inlineToastTimer.Tick += (_, _) => HideInlineToast();

        BuildThemeCards();
        BuildStyleCards();
        BuildKeyList();

        _navReady = true;
        NavAppearance.IsChecked = true;
    }

    // =====================================================================
    //  Data loading
    // =====================================================================
    public void LoadFromHost()
    {
        _loading = true;
        var s = _host.Settings;
        ChkLiquidGlass.IsChecked = s.ClockStyle == ClockStyle.LiquidGlass;
        ChkUse24Hour.IsChecked = s.Use24Hour;
        ChkShowSeconds.IsChecked = s.ShowSeconds;
        ChkShowLunar.IsChecked = s.ShowLunar;
        ChkShowProgress.IsChecked = s.ShowProgress;
        ChkShowDock.IsChecked = s.ShowDock;
        ChkAmbient.IsChecked = s.AmbientMotion;
        ChkLockTopmost.IsChecked = s.LockTopmost;
        ChkLockOnStart.IsChecked = s.LockOnStart;
        ChkPreventSleep.IsChecked = s.PreventSleep;
        ChkAutoStart.IsChecked = s.LaunchAtStartup;
        _loading = false;

        EditorLayer.Visibility = Visibility.Collapsed;
        ConfirmLayer.Visibility = Visibility.Collapsed;
        _editingId = null;

        RefreshThemeSelection();
        RefreshStyleSelection();
        RefreshWindowMode();
        RefreshPaths();
        BuildMonitorChips();
        RefreshShortcutList();
        ContentScroller.ScrollToTop();
    }

    private void RefreshPaths()
    {
        string dataDir = _host.DataDir;
        string settingsPath = Path.Combine(dataDir, "settings.json");
        string iconsPath = Path.Combine(dataDir, "icons");

        DataDirText.Text = dataDir;
        DataDirText.ToolTip = dataDir;
        AboutSettingsPath.Text = settingsPath;
        AboutSettingsPath.ToolTip = settingsPath;
        AboutIconsPath.Text = iconsPath;
        AboutIconsPath.ToolTip = iconsPath;
    }

    public void RefreshWindowMode()
    {
        if (WindowModeButton == null) return;
        bool fullscreen = _host.IsFullscreen;
        WindowModeButton.Content = fullscreen ? "切换为窗口模式" : "切换为全屏模式";
        WindowModeDesc.Text = fullscreen
            ? "当前为全屏显示。窗口模式便于在调试或备课时预览，按 F11 可随时切换。"
            : "当前为窗口模式预览，可拖动空白处移动窗口。按 F11 或点击右侧按钮恢复全屏。";
    }

    // =====================================================================
    //  Navigation
    // =====================================================================
    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!_navReady || PageAppearance == null) return;

        if (ReferenceEquals(sender, NavShortcuts))
            ShowPage(PageShortcuts, "快捷入口", "管理显示在时钟下方的应用与网页入口，最多 10 个");
        else if (ReferenceEquals(sender, NavSystem))
            ShowPage(PageSystem, "系统", "启动、电源、显示器与系统集成选项");
        else if (ReferenceEquals(sender, NavAbout))
            ShowPage(PageAbout, "关于", "YeGoPanel · 液态玻璃桌面组件与时钟");
        else
            ShowPage(PageAppearance, "外观", "选择主题与时钟样式，调整时间中显示的内容");
    }

    private void ShowPage(UIElement page, string title, string subtitle)
    {
        PageAppearance.Visibility = ReferenceEquals(page, PageAppearance) ? Visibility.Visible : Visibility.Collapsed;
        PageShortcuts.Visibility = ReferenceEquals(page, PageShortcuts) ? Visibility.Visible : Visibility.Collapsed;
        PageSystem.Visibility = ReferenceEquals(page, PageSystem) ? Visibility.Visible : Visibility.Collapsed;
        PageAbout.Visibility = ReferenceEquals(page, PageAbout) ? Visibility.Visible : Visibility.Collapsed;

        PageTitle.Text = title;
        PageSubtitle.Text = subtitle;
        ContentScroller.ScrollToTop();

        if (ReferenceEquals(page, PageShortcuts)) RefreshShortcutList();
        if (ReferenceEquals(page, PageSystem))
        {
            BuildMonitorChips();
            RefreshWindowMode();
            RefreshPaths();
        }
        if (ReferenceEquals(page, PageAbout)) RefreshPaths();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => _host.RequestCloseSettings();

    // =====================================================================
    //  Theme cards
    // =====================================================================
    private void BuildThemeCards()
    {
        foreach (var palette in ThemeCatalog.All)
        {
            var button = BuildThemeCard(palette, out Border card, out TextBlock check);
            _themeCards[palette.Id] = (card, check);
            ThemeCardsHost.Children.Add(button);
        }
    }

    private Button BuildThemeCard(ThemePalette p, out Border cardBorder, out TextBlock check)
    {
        var outer = new Border
        {
            CornerRadius = new CornerRadius(20),
            Background = new SolidColorBrush(CardIdleBackground),
            BorderBrush = new SolidColorBrush(CardIdleBorder),
            BorderThickness = new Thickness(1.6),
            Padding = new Thickness(9, 9, 9, 12),
            Height = 164
        };
        cardBorder = outer;

        var stack = new StackPanel();

        var preview = new Border
        {
            Height = 86,
            CornerRadius = new CornerRadius(13),
            Background = p.CreatePreviewBrush(),
            ClipToBounds = true
        };
        var previewGrid = new Grid();
        var glow = new Ellipse
        {
            Width = 112,
            Height = 112,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -48, -32, 0),
            IsHitTestVisible = false,
            Fill = new RadialGradientBrush(Color.FromArgb(86, 255, 255, 255), Color.FromArgb(0, 255, 255, 255))
        };
        previewGrid.Children.Add(glow);

        var clockRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        clockRow.Children.Add(new TextBlock
        {
            Text = "09:41",
            FontFamily = (FontFamily)FindResource("FontRounded"),
            FontSize = 30,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White
        });
        clockRow.Children.Add(new TextBlock
        {
            Text = "26",
            FontFamily = (FontFamily)FindResource("FontRounded"),
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(p.Accent),
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(3, 0, 0, 5)
        });
        previewGrid.Children.Add(clockRow);
        preview.Child = previewGrid;
        stack.Children.Add(preview);

        var info = new Grid { Margin = new Thickness(4, 11, 2, 0) };
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var names = new StackPanel();
        names.Children.Add(new TextBlock
        {
            Text = p.Name,
            FontSize = 17.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF3, 0xF5, 0xFA))
        });
        names.Children.Add(new TextBlock
        {
            Text = p.Tagline,
            FontSize = 13,
            Foreground = new SolidColorBrush(Color.FromRgb(0x80, 0x8A, 0xA2)),
            Margin = new Thickness(0, 3, 0, 0)
        });
        info.Children.Add(names);

        check = new TextBlock
        {
            Text = "\uE73E",
            FontFamily = (FontFamily)FindResource("FontIcons"),
            FontSize = 15,
            Foreground = new SolidColorBrush(p.Accent),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 2),
            Visibility = Visibility.Collapsed
        };
        Grid.SetColumn(check, 1);
        info.Children.Add(check);
        stack.Children.Add(info);

        outer.Child = stack;

        var button = new Button
        {
            Style = (Style)FindResource("CardButton"),
            Content = outer,
            Tag = p,
            Margin = new Thickness(0, 0, 14, 0),
            ToolTip = $"{p.Name} · {p.Tagline}"
        };
        button.Click += ThemeCard_Click;

        outer.MouseEnter += (_, _) =>
        {
            if (!string.Equals(_host.Settings.ThemeId, p.Id, StringComparison.OrdinalIgnoreCase))
                outer.Background = new SolidColorBrush(CardHoverBackground);
        };
        outer.MouseLeave += (_, _) =>
        {
            if (!string.Equals(_host.Settings.ThemeId, p.Id, StringComparison.OrdinalIgnoreCase))
                outer.Background = new SolidColorBrush(CardIdleBackground);
        };

        return button;
    }

    private void ThemeCard_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ThemePalette p })
        {
            if (string.Equals(_host.Settings.ThemeId, p.Id, StringComparison.OrdinalIgnoreCase)) return;
            _host.Settings.ThemeId = p.Id;
            _host.NotifySettingsChanged();
            RefreshThemeSelection();
        }
    }

    private void RefreshThemeSelection()
    {
        string current = _host.Settings.ThemeId;
        foreach (var pair in _themeCards)
        {
            bool selected = string.Equals(pair.Key, current, StringComparison.OrdinalIgnoreCase);
            var palette = ThemeCatalog.Get(pair.Key);
            pair.Value.Card.BorderBrush = new SolidColorBrush(selected ? palette.Accent : CardIdleBorder);
            pair.Value.Card.BorderThickness = new Thickness(selected ? 2.0 : 1.6);
            pair.Value.Card.Background = new SolidColorBrush(selected ? Color.FromArgb(28, 255, 255, 255) : CardIdleBackground);
            pair.Value.Check.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    // =====================================================================
    //  Style cards
    // =====================================================================
    private void BuildStyleCards()
    {
        AddStyleCard(ClockStyle.Standby, "待机时钟", "StandBy 风格 · 超大圆体数字、秒数与今日进度", BuildStandbyPreview());
        AddStyleCard(ClockStyle.Flip, "翻页时钟", "机械翻牌动画 · 经典的课堂挂钟质感", BuildFlipPreview());
        AddStyleCard(ClockStyle.LiquidGlass, "液态玻璃时钟", "通透液态玻璃字牌 · 背景折射与色散高光", BuildGlassPreview());
    }

    private FrameworkElement BuildGlassPreview()
    {
        var host = new Grid { Width = 156, Height = 78 };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var txt in new[] { "1", "2" })
        {
            var b = new Border
            {
                Width = 48, Height = 56, CornerRadius = new CornerRadius(13),
                Background = new LinearGradientBrush(Color.FromArgb(46, 255, 255, 255), Color.FromArgb(16, 255, 255, 255), 60),
                BorderBrush = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)), BorderThickness = new Thickness(1.2),
                Margin = new Thickness(3)
            };
            b.Child = new TextBlock { Text = txt, FontSize = 30, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(b);
        }
        host.Children.Add(row);
        return host;
    }

    private void ChkLiquidGlass_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (ChkLiquidGlass.IsChecked == true)
            _host.Settings.ClockStyle = ClockStyle.LiquidGlass;
        else if (_host.Settings.ClockStyle == ClockStyle.LiquidGlass)
            _host.Settings.ClockStyle = ClockStyle.Standby;
        _host.NotifySettingsChanged();
        RefreshStyleSelection();
    }

    private void AddStyleCard(ClockStyle style, string title, string description, FrameworkElement preview)
    {
        var outer = new Border
        {
            CornerRadius = new CornerRadius(20),
            Background = new SolidColorBrush(CardIdleBackground),
            BorderBrush = new SolidColorBrush(CardIdleBorder),
            BorderThickness = new Thickness(1.6),
            Padding = new Thickness(16, 14, 16, 14),
            Height = 118
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var previewBox = new Viewbox { Width = 108, Height = 68, Stretch = Stretch.Uniform, Child = preview };
        previewBox.VerticalAlignment = VerticalAlignment.Center;
        previewBox.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetColumn(previewBox, 0);
        grid.Children.Add(previewBox);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 10, 0) };
        texts.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF3, 0xF5, 0xFA))
        });
        texts.Children.Add(new TextBlock
        {
            Text = description,
            FontSize = 14.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x87, 0x91, 0xA8)),
            Margin = new Thickness(0, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 21
        });
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);

        var check = new TextBlock
        {
            Text = "\uE73E",
            FontFamily = (FontFamily)FindResource("FontIcons"),
            FontSize = 17,
            Foreground = (Brush)FindResource("AccentBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 2, 0),
            Visibility = Visibility.Collapsed
        };
        Grid.SetColumn(check, 2);
        grid.Children.Add(check);

        outer.Child = grid;
        _styleCards[style] = (outer, check);

        var button = new Button
        {
            Style = (Style)FindResource("CardButton"),
            Content = outer,
            Tag = style,
            Margin = new Thickness(0, 0, 14, 0)
        };
        button.Click += StyleCard_Click;
        StyleCardsHost.Children.Add(button);
    }

    private FrameworkElement BuildStandbyPreview()
    {
        var box = new Border
        {
            Width = 156,
            Height = 78,
            CornerRadius = new CornerRadius(16),
            ClipToBounds = true
        };
        var bg = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1)
        };
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x1A, 0x20, 0x36), 0));
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x0A, 0x0E, 0x1A), 1));
        box.Background = bg;

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(new TextBlock
        {
            Text = "09:41",
            FontFamily = (FontFamily)FindResource("FontRounded"),
            FontSize = 31,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White
        });
        row.Children.Add(new TextBlock
        {
            Text = "26",
            FontFamily = (FontFamily)FindResource("FontRounded"),
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("AccentBrush"),
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(3, 0, 0, 5)
        });
        box.Child = row;
        return box;
    }

    private FrameworkElement BuildFlipPreview()
    {
        var host = new Grid { Width = 156, Height = 78 };
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        void AddDigit(string d)
        {
            var card = new Border
            {
                Width = 32,
                Height = 48,
                CornerRadius = new CornerRadius(7),
                Margin = new Thickness(0, 0, 3, 0)
            };
            var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x34, 0x38, 0x46), 0));
            bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x1D, 0x20, 0x29), 0.5));
            bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x11, 0x13, 0x18), 0.52));
            bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x0B, 0x0C, 0x11), 1));
            card.Background = bg;
            card.Child = new TextBlock
            {
                Text = d,
                FontFamily = (FontFamily)FindResource("FontDisplay"),
                FontSize = 25,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF7, 0xF3, 0xEA)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(card);
        }

        void AddColon()
        {
            var colon = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 5, 0) };
            var accent = (Brush)FindResource("AccentBrush");
            colon.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = accent, Margin = new Thickness(0, 0, 0, 11) });
            colon.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = accent });
            row.Children.Add(colon);
        }

        AddDigit("0");
        AddDigit("9");
        AddColon();
        AddDigit("4");
        AddDigit("1");
        host.Children.Add(row);
        return host;
    }

    private void StyleCard_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ClockStyle style })
        {
            if (_host.Settings.ClockStyle == style) return;
            _host.Settings.ClockStyle = style;
            _host.NotifySettingsChanged();
            RefreshStyleSelection();
        }
    }

    private void RefreshStyleSelection()
    {
        var accent = (Brush)FindResource("AccentBrush");
        if (ChkLiquidGlass != null) ChkLiquidGlass.IsChecked = _host.Settings.ClockStyle == ClockStyle.LiquidGlass;
        foreach (var pair in _styleCards)
        {
            bool selected = _host.Settings.ClockStyle == pair.Key;
            pair.Value.Card.BorderBrush = selected ? accent : new SolidColorBrush(CardIdleBorder);
            pair.Value.Card.BorderThickness = new Thickness(selected ? 2.0 : 1.6);
            pair.Value.Card.Background = new SolidColorBrush(selected ? Color.FromArgb(28, 255, 255, 255) : CardIdleBackground);
            pair.Value.Check.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    // =====================================================================
    //  Toggles
    // =====================================================================
    private void ChkUse24Hour_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.Use24Hour = ChkUse24Hour.IsChecked == true;
        _host.NotifySettingsChanged();
    }

    private void ChkShowSeconds_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.ShowSeconds = ChkShowSeconds.IsChecked == true;
        _host.NotifySettingsChanged();
    }

    private void ChkShowLunar_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.ShowLunar = ChkShowLunar.IsChecked == true;
        _host.NotifySettingsChanged();
    }

    private void ChkShowProgress_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.ShowProgress = ChkShowProgress.IsChecked == true;
        _host.NotifySettingsChanged();
    }

    private void ChkShowDock_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.ShowDock = ChkShowDock.IsChecked == true;
        _host.NotifySettingsChanged();
    }

    private void ChkAmbient_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.AmbientMotion = ChkAmbient.IsChecked == true;
        _host.NotifySettingsChanged();
    }

    private void ChkLockTopmost_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.LockTopmost = ChkLockTopmost.IsChecked == true;
        _host.NotifySettingsChanged();
    }

    private void ChkLockOnStart_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.LockOnStart = ChkLockOnStart.IsChecked == true;
        _host.NotifySettingsChanged();
    }

    private void ChkPreventSleep_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _host.Settings.PreventSleep = ChkPreventSleep.IsChecked == true;
        _host.NotifySettingsChanged();
    }

    private void ChkAutoStart_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool want = ChkAutoStart.IsChecked == true;
        var (ok, error) = _host.SetAutoStart(want);
        if (!ok)
        {
            _loading = true;
            ChkAutoStart.IsChecked = !want;
            _loading = false;
            ShowInlineToast(error ?? "无法设置开机自动启动", error: true);
        }
        else
        {
            ShowInlineToast(want ? "已开启开机自动启动" : "已关闭开机自动启动", error: false);
        }
    }

    // =====================================================================
    //  System page
    // =====================================================================
    private void BuildMonitorChips()
    {
        MonitorChipsHost.Children.Clear();
        _monitorChips.Clear();

        var monitors = MonitorService.GetMonitors();
        var resolved = MonitorService.Resolve(_host.Settings);

        foreach (var monitor in monitors)
        {
            var button = new Button
            {
                Style = (Style)FindResource("ChipButton"),
                Content = monitor.Label,
                Tag = monitor
            };
            button.Click += MonitorChip_Click;
            _monitorChips.Add((button, monitor));
            MonitorChipsHost.Children.Add(button);
        }
        ApplyMonitorChipStyles(resolved.Index);
    }

    private void MonitorChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: MonitorOption monitor }) return;
        if (_host.Settings.MonitorIndex == monitor.Index &&
            string.Equals(_host.Settings.MonitorDeviceName, monitor.DeviceName, StringComparison.OrdinalIgnoreCase))
            return;

        _host.Settings.MonitorIndex = monitor.Index;
        _host.Settings.MonitorDeviceName = monitor.DeviceName;
        ApplyMonitorChipStyles(monitor.Index);
        _host.NotifySettingsChanged();
        ShowInlineToast($"时钟已切换到 {monitor.Label}", error: false);
    }

    private void ApplyMonitorChipStyles(int selectedIndex)
    {
        var accent = (Brush)FindResource("AccentBrush");
        foreach (var (chip, monitor) in _monitorChips)
        {
            bool selected = monitor.Index == selectedIndex;
            chip.Background = new SolidColorBrush(selected ? Color.FromArgb(34, 255, 255, 255) : Color.FromArgb(16, 255, 255, 255));
            chip.BorderBrush = selected ? accent : new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            chip.Foreground = new SolidColorBrush(selected ? Colors.White : Color.FromRgb(0xC8, 0xD0, 0xE2));
            chip.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Medium;
        }
    }

    private void WindowModeButton_Click(object sender, RoutedEventArgs e)
    {
        _host.ToggleFullscreen();
        RefreshWindowMode();
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => _host.OpenDataFolder();

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        ConfirmLayer.Visibility = Visibility.Visible;
    }

    private void ConfirmCancel_Click(object sender, RoutedEventArgs e) => ConfirmLayer.Visibility = Visibility.Collapsed;

    private void ConfirmLayer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, ConfirmLayer))
            ConfirmLayer.Visibility = Visibility.Collapsed;
    }

    private void ConfirmReset_Click(object sender, RoutedEventArgs e)
    {
        ConfirmLayer.Visibility = Visibility.Collapsed;
        _host.ResetAllSettings();
        ShowInlineToast("已恢复默认设置", error: false);
    }

    private void ExitApp_Click(object sender, RoutedEventArgs e) => _host.ExitApp();

    // =====================================================================
    //  Shortcut list
    // =====================================================================
    public void RefreshShortcutList()
    {
        if (ShortcutListHost == null) return;

        ShortcutListHost.Children.Clear();
        var items = _host.Shortcuts;
        int count = items.Count;

        ShortcutCountText.Text = $"已添加 {count} / {AppSettings.MaxShortcuts} 个入口";
        AddShortcutButton.IsEnabled = count < AppSettings.MaxShortcuts;
        ShortcutLimitHint.Text = count >= AppSettings.MaxShortcuts
            ? "已达到 10 个入口的上限。删除现有入口后才能继续添加。"
            : "最多可添加 10 个入口。图标会自动从程序文件或网站 Favicon 获取，取不到时显示名称首字。";

        if (count == 0)
        {
            var empty = new StackPanel { Margin = new Thickness(0, 44, 0, 48), HorizontalAlignment = HorizontalAlignment.Center };
            empty.Children.Add(new TextBlock
            {
                Text = "\uE71D",
                FontFamily = (FontFamily)FindResource("FontIcons"),
                FontSize = 34,
                Foreground = new SolidColorBrush(Color.FromArgb(74, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            empty.Children.Add(new TextBlock
            {
                Text = "还没有快捷入口",
                FontSize = 19,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(Color.FromRgb(0xD8, 0xDE, 0xEC)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 14, 0, 0)
            });
            empty.Children.Add(new TextBlock
            {
                Text = "点击右上角的“添加入口”，把常用应用或网页放到大屏上。",
                FontSize = 15,
                Foreground = new SolidColorBrush(Color.FromRgb(0x7E, 0x88, 0xA0)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 7, 0, 0)
            });
            ShortcutListHost.Children.Add(empty);
            return;
        }

        for (int i = 0; i < count; i++)
        {
            ShortcutListHost.Children.Add(BuildShortcutRow(items[i], i, count));
            if (i < count - 1)
            {
                ShortcutListHost.Children.Add(new Border
                {
                    Height = 1,
                    Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
                    Margin = new Thickness(22, 0, 22, 0)
                });
            }
        }
    }

    private Grid BuildShortcutRow(ShortcutItem item, int index, int count)
    {
        var row = new Grid { Height = 86, Margin = new Thickness(14, 0, 8, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // ---- Icon tile ----
        var tileContent = new Grid();
        tileContent.Children.Add(new TextBlock
        {
            Text = item.Monogram,
            FontSize = 24,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (item.Icon != null)
        {
            var image = new Image
            {
                Source = item.Icon,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(item.Kind == ShortcutKind.Web ? 9 : 3)
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            tileContent.Children.Add(image);
        }
        var tile = new Border
        {
            Width = 54,
            Height = 54,
            CornerRadius = new CornerRadius(15),
            Background = item.TileBrush,
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true,
            Child = tileContent
        };
        Grid.SetColumn(tile, 0);
        row.Children.Add(tile);

        // ---- Texts ----
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 12, 0) };
        texts.Children.Add(new TextBlock
        {
            Text = item.Name,
            FontSize = 19,
            FontWeight = FontWeights.Medium,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF5, 0xFB)),
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var sub = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        sub.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sub.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var kindChip = new Border
        {
            CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)),
            Padding = new Thickness(8, 2, 8, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = item.Kind == ShortcutKind.Web ? "网页" : "应用",
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(Color.FromRgb(0xB5, 0xBF, 0xD4))
            }
        };
        sub.Children.Add(kindChip);
        var targetText = new TextBlock
        {
            Text = item.Target,
            ToolTip = item.Target,
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(0x7E, 0x88, 0xA1)),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(targetText, 1);
        sub.Children.Add(targetText);
        texts.Children.Add(sub);
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);

        // ---- Actions ----
        string id = item.Id;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        var up = new Button
        {
            Style = (Style)FindResource("SmallIconButton"),
            Content = "\uE70E",
            ToolTip = "上移",
            IsEnabled = index > 0
        };
        up.Click += (_, _) =>
        {
            if (_host.MoveShortcut(id, -1)) RefreshShortcutList();
        };

        var down = new Button
        {
            Style = (Style)FindResource("SmallIconButton"),
            Content = "\uE70D",
            ToolTip = "下移",
            IsEnabled = index < count - 1,
            Margin = new Thickness(8, 0, 0, 0)
        };
        down.Click += (_, _) =>
        {
            if (_host.MoveShortcut(id, 1)) RefreshShortcutList();
        };

        var edit = new Button
        {
            Style = (Style)FindResource("SmallIconButton"),
            Content = "\uE70F",
            ToolTip = "编辑",
            Margin = new Thickness(8, 0, 0, 0)
        };
        edit.Click += (_, _) =>
        {
            var current = _host.Shortcuts.FirstOrDefault(s => s.Id == id);
            if (current != null) OpenEditor(current);
        };

        var delete = new Button
        {
            Style = (Style)FindResource("SmallIconButton"),
            Content = "\uE74D",
            ToolTip = "删除",
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xA0, 0xAC)),
            Margin = new Thickness(8, 0, 0, 0)
        };
        delete.Click += (_, _) =>
        {
            string removedName = item.Name;
            if (_host.DeleteShortcut(id))
            {
                RefreshShortcutList();
                ShowInlineToast($"已删除“{removedName}”", error: false);
            }
        };

        actions.Children.Add(up);
        actions.Children.Add(down);
        actions.Children.Add(edit);
        actions.Children.Add(delete);
        Grid.SetColumn(actions, 2);
        row.Children.Add(actions);

        return row;
    }

    // =====================================================================
    //  Shortcut editor
    // =====================================================================
    private void AddShortcutButton_Click(object sender, RoutedEventArgs e)
    {
        if (_host.Settings.Shortcuts.Count >= AppSettings.MaxShortcuts)
        {
            ShowInlineToast("最多只能添加 10 个快捷入口", error: true);
            return;
        }
        OpenEditor(null);
    }

    private void OpenEditor(ShortcutItem? item)
    {
        _editorLoading = true;
        _editingId = item?.Id;
        EditorTitle.Text = item == null ? "添加快捷入口" : "编辑快捷入口";
        bool isWeb = item?.Kind == ShortcutKind.Web;
        TypeWebRadio.IsChecked = isWeb;
        TypeAppRadio.IsChecked = !isWeb;
        NameBox.Text = item?.Name ?? "";
        TargetBox.Text = item?.Target ?? "";
        HideEditorError();
        _editorLoading = false;

        ApplyEditorType(isWeb, clearTarget: false);
        UpdatePlaceholders();
        UpdateEditorPreview();
        EditorLayer.Visibility = Visibility.Visible;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            NameBox.Focus();
            Keyboard.Focus(NameBox);
            NameBox.CaretIndex = NameBox.Text.Length;
        }), DispatcherPriority.Input);
    }

    private void CloseEditor()
    {
        EditorLayer.Visibility = Visibility.Collapsed;
        _editingId = null;
        HideEditorError();
    }

    private void ApplyEditorType(bool isWeb, bool clearTarget)
    {
        TargetLabel.Text = isWeb ? "网址" : "程序路径";
        BrowseButton.Visibility = isWeb ? Visibility.Collapsed : Visibility.Visible;
        TargetHint.Text = isWeb
            ? "支持 http:// 或 https:// 开头的网址；省略协议时默认使用 https://。"
            : "支持 .exe、.lnk、.bat 等文件，也可以直接填写程序名（如 notepad.exe）。";
        TargetBox.MaxLength = isWeb ? 500 : 400;
        if (clearTarget)
        {
            TargetBox.Text = "";
            HideEditorError();
        }
    }

    private void UpdatePlaceholders()
    {
        if (NamePlaceholder == null || TargetPlaceholder == null) return;
        NamePlaceholder.Visibility = string.IsNullOrEmpty(NameBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        bool isWeb = TypeWebRadio.IsChecked == true;
        TargetPlaceholder.Text = isWeb ? "例如：https://www.example.com" : "点击“浏览”选择程序，或直接输入 notepad.exe";
        TargetPlaceholder.Visibility = string.IsNullOrEmpty(TargetBox.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateEditorPreview()
    {
        if (EditorPreviewTile == null) return;
        string name = NameBox.Text.Trim();
        string previewName = string.IsNullOrWhiteSpace(name) ? "新入口" : name;
        var kind = TypeWebRadio.IsChecked == true ? ShortcutKind.Web : ShortcutKind.Application;
        var preview = new ShortcutItem(new ShortcutConfig { Name = previewName, Id = "preview", Kind = kind });
        EditorPreviewTile.Background = preview.TileBrush;
        EditorPreviewMonogram.Text = preview.Monogram;
    }

    private void TypeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_editorLoading) return;
        bool isWeb = ReferenceEquals(sender, TypeWebRadio);
        ApplyEditorType(isWeb, clearTarget: true);
        UpdatePlaceholders();
        UpdateEditorPreview();
    }

    private void NameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_editorLoading || NamePlaceholder == null) return;
        UpdatePlaceholders();
        UpdateEditorPreview();
        HideEditorError();
    }

    private void TargetBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_editorLoading || TargetPlaceholder == null) return;
        UpdatePlaceholders();
        HideEditorError();
    }

    private void ShowEditorError(string message)
    {
        EditorError.Text = message;
        EditorError.Visibility = Visibility.Visible;
    }

    private void HideEditorError()
    {
        if (EditorError == null) return;
        EditorError.Text = "";
        EditorError.Visibility = Visibility.Collapsed;
    }

    private void FocusBox(TextBox box)
    {
        box.Focus();
        Keyboard.Focus(box);
        box.CaretIndex = box.Text.Length;
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择要添加的程序",
            Filter = "程序与快捷方式 (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd|所有文件 (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        try
        {
            string current = TargetBox.Text.Trim().Trim('"');
            if (current.Length > 0)
            {
                string resolved = ShortcutLauncher.ResolveExecutable(current);
                string? dir = Directory.Exists(resolved) ? resolved : Path.GetDirectoryName(resolved);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    dialog.InitialDirectory = dir;
            }
        }
        catch
        {
            // Initial directory is only a convenience.
        }

        var owner = Window.GetWindow(this);
        bool? result = owner != null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        if (result != true) return;

        string path = dialog.FileName;
        TargetBox.Text = path;
        if (string.IsNullOrWhiteSpace(NameBox.Text))
            NameBox.Text = SuggestName(path);
    }

    private static string SuggestName(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            string? desc = info.FileDescription?.Trim();
            if (!string.IsNullOrWhiteSpace(desc) && desc.Length <= 24 && !desc.StartsWith("@", StringComparison.Ordinal))
                return desc;
        }
        catch
        {
            // Fall back to the file name.
        }

        string name = Path.GetFileNameWithoutExtension(path);
        if (string.IsNullOrWhiteSpace(name)) return "新入口";
        name = Regex.Replace(name, @"[-_]+", " ").Trim();
        if (name.Length > 24) name = name[..24];
        if (name.Length > 0 && char.IsLower(name[0]))
            name = char.ToUpperInvariant(name[0]) + name[1..];
        return string.IsNullOrWhiteSpace(name) ? "新入口" : name;
    }

    private void EditorLayer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, EditorLayer))
            CloseEditor();
    }

    private void EditorLayer_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SaveEditor();
            e.Handled = true;
        }
    }

    private void EditorCancel_Click(object sender, RoutedEventArgs e) => CloseEditor();

    private void EditorSave_Click(object sender, RoutedEventArgs e) => SaveEditor();

    private void SaveEditor()
    {
        if (_editorLoading) return;
        HideEditorError();

        bool isWeb = TypeWebRadio.IsChecked == true;
        string name = NameBox.Text.Trim();
        string target = TargetBox.Text.Trim();

        if (name.Length == 0)
        {
            ShowEditorError("请输入入口名称，例如“文件资源管理器”。");
            FocusBox(NameBox);
            return;
        }
        if (target.Length == 0)
        {
            ShowEditorError(isWeb ? "请输入网址，例如 https://www.example.com。" : "请选择或输入要打开的程序。");
            FocusBox(TargetBox);
            return;
        }

        if (isWeb)
        {
            if (!ShortcutLauncher.TryNormalizeWebUrl(target, out string url, out string? urlError))
            {
                ShowEditorError(urlError ?? "请输入有效的网址。");
                FocusBox(TargetBox);
                return;
            }
            target = url;
        }
        else
        {
            target = target.Trim('"');
            if (target.Contains("://", StringComparison.Ordinal))
            {
                ShowEditorError("应用入口需要填写程序路径；如需打开网页，请把类型切换为“网页”。");
                FocusBox(TargetBox);
                return;
            }
            string resolved = ShortcutLauncher.ResolveExecutable(target);
            bool looksLikePath = target.Contains('\\') || target.Contains('/') || Path.IsPathRooted(target);
            if (looksLikePath && !File.Exists(resolved) && !Directory.Exists(resolved))
            {
                ShowEditorError("找不到这个程序或文件，请检查路径是否正确。");
                FocusBox(TargetBox);
                return;
            }
            if (!looksLikePath && !File.Exists(resolved))
            {
                ShowEditorError($"找不到程序“{target}”，请点击“浏览…”选择，或输入完整路径。");
                FocusBox(TargetBox);
                return;
            }
        }

        bool isNew = _editingId == null;
        var config = new ShortcutConfig
        {
            Id = _editingId ?? Guid.NewGuid().ToString("N"),
            Name = name,
            Target = target,
            Kind = isWeb ? ShortcutKind.Web : ShortcutKind.Application
        };

        var (ok, error) = _host.SaveShortcut(config, _editingId);
        if (!ok)
        {
            ShowEditorError(error ?? "保存失败，请检查输入。");
            return;
        }

        CloseEditor();
        RefreshShortcutList();
        ShowInlineToast(isNew ? $"已添加“{name}”" : $"已更新“{name}”", error: false);
    }

    // =====================================================================
    //  About page helpers
    // =====================================================================
    private void BuildKeyList()
    {
        (string Key, string Desc)[] rows =
        {
            ("S", "打开或关闭设置面板"),
            ("L", "进入纯净模式"),
            ("Esc", "退出纯净模式 / 关闭设置或弹窗"),
            ("1 / 2 / 3", "待机 / 翻页 / 液态时钟"),
            ("T", "切换到下一款主题"),
            ("F11", "全屏 / 窗口模式切换"),
            ("右键", "打开快捷菜单"),
            ("拖动", "窗口模式下拖动空白处移动窗口")
        };

        foreach (var (key, desc) in rows)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 16, 14) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var chip = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(11, 4, 11, 5),
                MinWidth = 62,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = key,
                    FontFamily = (FontFamily)FindResource("FontDisplay"),
                    FontSize = 15,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xF3, 0xFA)),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            row.Children.Add(chip);

            var text = new TextBlock
            {
                Text = desc,
                FontSize = 15.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0xB3, 0xBC, 0xD0)),
                Margin = new Thickness(14, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            KeyListHost.Children.Add(row);
        }
    }

    // =====================================================================
    //  Escape handling (called by the main window)
    // =====================================================================
    public bool HandleEscape()
    {
        if (EditorLayer.Visibility == Visibility.Visible)
        {
            CloseEditor();
            return true;
        }
        if (ConfirmLayer.Visibility == Visibility.Visible)
        {
            ConfirmLayer.Visibility = Visibility.Collapsed;
            return true;
        }
        return false;
    }

    // =====================================================================
    //  Inline toast
    // =====================================================================
    private void ShowInlineToast(string message, bool error)
    {
        InlineToastText.Text = message;
        InlineToastIcon.Text = error ? "\uE783" : "\uE73E";
        InlineToastIcon.Foreground = error
            ? new SolidColorBrush(Color.FromRgb(0xFF, 0x9A, 0xA6))
            : (Brush)FindResource("AccentBrush");

        _inlineToastTimer.Stop();
        InlineToast.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(150)));
        _inlineToastTimer.Interval = TimeSpan.FromMilliseconds(2600);
        _inlineToastTimer.Start();
    }

    private void HideInlineToast()
    {
        _inlineToastTimer.Stop();
        InlineToast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(300)));
    }
}
