using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using System.Windows.Threading;
using YeGoPanel.Controls;
using YeGoPanel.Models;
using YeGoPanel.Services;

namespace YeGoPanel.Views;

public partial class WidgetWindow : Window
{
    private const double ButtonColumnWidth = 102;

    private readonly WidgetConfig _config;
    private readonly ShortcutIconService _icons;
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly List<WidgetButtonItem> _items = new();
    private bool _loadedOnce;
    private readonly DispatcherTimer _backdropTimer = new() { Interval = TimeSpan.FromMilliseconds(70) };
    private Brush? _fallbackBrush;
    private bool _suppressLocationSync;

    public event Action<WidgetWindow>? AddWidgetRequested;
    public event Action<WidgetWindow>? DeleteWidgetRequested;
    public event Action<WidgetWindow>? AddButtonRequested;
    public event Action<WidgetWindow, string>? RemoveButtonRequested;
    public event Action<WidgetWindow, WidgetButtonConfig>? ActivateButtonRequested;
    public event Action<WidgetWindow>? OpenClockRequested;
    public event Action<WidgetWindow>? CycleThemeRequested;
    public event Action<WidgetWindow>? ExitAllRequested;
    public event Action<WidgetWindow>? SettingsChanged;

    public WidgetConfig Config => _config;

    public WidgetWindow(WidgetConfig config, ShortcutIconService icons)
    {
        _config = config;
        _icons = icons;
        InitializeComponent();
        Shell.BackdropSource = Backdrop;

        Left = config.Left;
        Top = config.Top;
        Topmost = config.Topmost;
        TitleText.Text = config.Title;

        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            PersistPosition();
            SettingsChanged?.Invoke(this);
        };

        LocationChanged += (_, _) =>
        {
            if (_suppressLocationSync || !_loadedOnce) return;
            _saveTimer.Stop();
            _saveTimer.Start();
            ScheduleRefraction();
        };
        Loaded += OnLoaded;
        DpiChanged += (_, _) => ScheduleRefraction();
        Closed += (_, _) =>
        {
            _loadedOnce = false;
            SystemEvents.UserPreferenceChanged -= OnPreferencesChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
            _saveTimer.Stop();
            _backdropTimer.Stop();
        };
        _backdropTimer.Tick += (_, _) => { _backdropTimer.Stop(); RefreshRefraction(); };
        SizeChanged += (_, _) => ScheduleRefraction();
        Shell.ContextMenu = BuildWidgetContextMenu();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        nint ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        long style = (ex.ToInt64() | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE) & ~WS_EX_APPWINDOW;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style));

    }

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80;
    private const long WS_EX_APPWINDOW = 0x40000;
    private const long WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _loadedOnce = true;
        SystemEvents.UserPreferenceChanged += OnPreferencesChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        RefreshButtons();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            ClampToWorkArea();
            RefreshRefraction();
        }));
    }

    public void ApplyPalette(ThemePalette p)
    {
        _fallbackBrush = p.CreateBackgroundBrush();
        var c = p.Accent;
        var brush = new SolidColorBrush(Color.FromArgb(220,
            (byte)Math.Min(255, (c.R + 255) / 2),
            (byte)Math.Min(255, (c.G + 255) / 2),
            (byte)Math.Min(255, (c.B + 255) / 2)));
        brush.Freeze();
        TitleText.Foreground = brush;
        Shell.TintColor = Color.FromArgb(86, (byte)(10 + c.R * 0.08), (byte)(16 + c.G * 0.06), (byte)(28 + c.B * 0.08));
        ScheduleRefraction();
    }

    public void PlayEntrance(int delayMs)
    {
        var scale = new ScaleTransform(1, 1);
        var move = new TranslateTransform(0, 0);
        var group = new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(move);
        Shell.RenderTransform = group;
        Shell.RenderTransformOrigin = new Point(0.5, 0.5);

        var begin = TimeSpan.FromMilliseconds(Math.Max(0, delayMs));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        Shell.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(620))
        {
            BeginTime = begin, EasingFunction = ease, FillBehavior = FillBehavior.Stop
        });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.88, 1, TimeSpan.FromMilliseconds(700))
        {
            BeginTime = begin, EasingFunction = ease, FillBehavior = FillBehavior.Stop
        });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.88, 1, TimeSpan.FromMilliseconds(700))
        {
            BeginTime = begin, EasingFunction = ease, FillBehavior = FillBehavior.Stop
        });
        var slide = new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(700))
        {
            BeginTime = begin, EasingFunction = ease, FillBehavior = FillBehavior.Stop
        };
        slide.Completed += (_, _) => ScheduleRefraction();
        move.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    private void OnPreferencesChanged(object sender, UserPreferenceChangedEventArgs args)
    {
        if (args.Category is not (UserPreferenceCategory.Desktop or UserPreferenceCategory.General or UserPreferenceCategory.Color)) return;
        Dispatcher.InvokeAsync(() => { WallpaperService.Invalidate(); ScheduleRefraction(); });
    }

    private void OnDisplaysChanged(object? sender, EventArgs args) =>
        Dispatcher.InvokeAsync(() =>
        {
            if (!_loadedOnce) return;
            WallpaperService.Invalidate();
            ClampToWorkArea();
            ScheduleRefraction();
        });

    private void ScheduleRefraction()
    {
        if (!_loadedOnce) return;
        if (!_backdropTimer.IsEnabled) _backdropTimer.Start();
    }

    public void RefreshRefraction()
    {
        if (!IsLoaded || Backdrop.ActualWidth < 8 || Backdrop.ActualHeight < 8) return;
        double w = Backdrop.ActualWidth, h = Backdrop.ActualHeight;
        Brush? crop = null;
        try
        {
            var tl = Backdrop.PointToScreen(new Point(0, 0));
            var br = Backdrop.PointToScreen(new Point(w, h));
            crop = WallpaperService.GetBackdrop(new Rect(tl, br));
        }
        catch (Exception ex)
        {
            CrashLogger.Log("更新组件背景失败", ex);
        }

        // Render a detached surface so the unfiltered wallpaper cannot leak outside the glass.
        var source = new Border { Background = crop ?? _fallbackBrush ?? Brushes.DimGray };
        source.Measure(new Size(w, h));
        source.Arrange(new Rect(0, 0, w, h));
        LiquidGlassPanel.SnapshotBackdrop(Backdrop, source);
    }

    public void RefreshButtons()
    {
        _items.Clear();
        foreach (var cfg in _config.Buttons)
        {
            var item = new WidgetButtonItem(cfg)
            {
                Icon = cfg.Kind == WidgetButtonKind.FullscreenClock ? null : _icons.LoadIcon(cfg.IconFile)
            };
            _items.Add(item);
        }
        ButtonList.ItemsSource = null;
        ButtonList.ItemsSource = _items;

        int cols = _items.Count == 0 ? 1 : Math.Max(1, Math.Min(_items.Count, 4));
        ButtonList.Width = _items.Count == 0 ? 1 : cols * ButtonColumnWidth;
        Shell.MinWidth = 230;

        foreach (var item in _items)
        {
            if (item.IsClock || item.Icon != null) continue;
            var captured = item;
            _ = ResolveIconAsync(captured);
        }

        if (IsLoaded)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { ClampToWorkArea(); RefreshRefraction(); }));
        }
    }

    private async System.Threading.Tasks.Task ResolveIconAsync(WidgetButtonItem item)
    {
        string? file = await _icons.EnsureIconAsync(item.Config.ToShortcutConfig());
        if (!_loadedOnce || !_items.Contains(item) || string.IsNullOrEmpty(file)) return;
        item.Config.IconFile = file;
        if (_config.Buttons.Exists(b => b.Id == item.Config.Id))
        {
            item.Icon = _icons.LoadIcon(file);
            SettingsChanged?.Invoke(this);
        }
    }

    public void ApplyTopmostState() => Topmost = _config.Topmost;

    private void PersistPosition()
    {
        _config.Left = Math.Round(Left, 1);
        _config.Top = Math.Round(Top, 1);
    }

    private void ClampToWorkArea()
    {
        if (ActualWidth < 1 || ActualHeight < 1) return;
        var screen = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle);
        var bounds = screen.WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(this);
        var wa = new Rect(bounds.X / dpi.DpiScaleX, bounds.Y / dpi.DpiScaleY,
                          bounds.Width / dpi.DpiScaleX, bounds.Height / dpi.DpiScaleY);
        double maxLeft = Math.Max(wa.Left, wa.Right - ActualWidth);
        double maxTop = Math.Max(wa.Top, wa.Bottom - ActualHeight);
        _suppressLocationSync = true;
        try
        {
            Left = Math.Max(wa.Left, Math.Min(Left, maxLeft));
            Top = Math.Max(wa.Top, Math.Min(Top, maxTop));
        }
        finally
        {
            _suppressLocationSync = false;
        }
        PersistPosition();
    }

    private void TryBeginDrag(MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
        e.Handled = true;
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            return;
        }
        PersistPosition();
        RefreshRefraction();
        SettingsChanged?.Invoke(this);
    }

    private static bool IsInsideButton(DependencyObject? node)
    {
        while (node != null)
        {
            if (node is Button) return true;
            if (node is Window) return false;
            node = node is FrameworkContentElement fce ? fce.Parent : VisualTreeHelper.GetParent(node);
        }
        return false;
    }

    private void HeaderBar_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => TryBeginDrag(e);

    private void Shell_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => TryBeginDrag(e);

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        AddButtonRequested?.Invoke(this);
    }

    private void DeleteWidget_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        DeleteWidgetRequested?.Invoke(this);
    }

    private void Tile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is WidgetButtonItem item)
            ActivateButtonRequested?.Invoke(this, item.Config);
    }

    private void Tile_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement fe || fe.DataContext is not WidgetButtonItem item) return;

        var menu = CreateMenu();
        menu.Items.Add(MakeItem("打开", () => ActivateButtonRequested?.Invoke(this, item.Config)));
        menu.Items.Add(new Separator { Style = (Style)FindResource("YeGoPanelMenuSeparator") });
        menu.Items.Add(MakeItem("删除此按钮", () => RemoveButtonRequested?.Invoke(this, item.Config.Id)));
        menu.PlacementTarget = fe;
        menu.IsOpen = true;
    }

    private ContextMenu BuildWidgetContextMenu()
    {
        var menu = CreateMenu();
        menu.Items.Add(MakeItem("新建桌面组件", () => AddWidgetRequested?.Invoke(this)));
        menu.Items.Add(MakeItem("添加按钮…", () => AddButtonRequested?.Invoke(this)));
        menu.Items.Add(new Separator { Style = (Style)FindResource("YeGoPanelMenuSeparator") });

        var topmost = MakeItem("置顶显示（覆盖其它窗口）", () =>
        {
            _config.Topmost = !_config.Topmost;
            ApplyTopmostState();
            SettingsChanged?.Invoke(this);
        });
        topmost.IsCheckable = true;
        topmost.IsChecked = _config.Topmost;
        menu.Items.Add(topmost);

        menu.Items.Add(MakeItem("切换主题", () => CycleThemeRequested?.Invoke(this)));
        menu.Items.Add(MakeItem("打开全屏时钟", () => OpenClockRequested?.Invoke(this)));
        menu.Items.Add(new Separator { Style = (Style)FindResource("YeGoPanelMenuSeparator") });
        menu.Items.Add(MakeItem("删除此组件", () => DeleteWidgetRequested?.Invoke(this)));
        menu.Items.Add(MakeItem("退出 YeGoPanel", () => ExitAllRequested?.Invoke(this)));
        return menu;
    }

    private static ContextMenu CreateMenu()
    {
        return new ContextMenu
        {
            Style = (Style)Application.Current.FindResource("YeGoPanelContextMenu")
        };
    }

    private static MenuItem MakeItem(string header, Action action)
    {
        var mi = new MenuItem
        {
            Header = header,
            Style = (Style)Application.Current.FindResource("YeGoPanelMenuItem")
        };
        mi.Click += (_, _) => action();
        return mi;
    }
}
