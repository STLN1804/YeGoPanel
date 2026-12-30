using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using YeGoPanel.Models;
using YeGoPanel.Views;

namespace YeGoPanel.Services;

public sealed class DesktopWidgetManager
{
    private readonly SettingsService _store = new();
    private readonly ShortcutIconService _icons = new();
    private readonly List<WidgetWindow> _widgets = new();
    private readonly bool _useTrayIcon;
    private MainWindow? _clock;
    private System.Windows.Forms.NotifyIcon? _tray;
    private System.Drawing.Icon? _trayIconHandle;
    private bool _dialogOpen;

    public AppSettings Settings { get; private set; } = new();
    public IReadOnlyList<WidgetWindow> OpenWidgets => _widgets;
    public MainWindow? ClockWindow => _clock;

    public DesktopWidgetManager(bool useTrayIcon = true)
    {
        _useTrayIcon = useTrayIcon;
    }

    public void Start()
    {
        Settings = _store.Load();
        ApplyAccentResources();

        int idx = 0;
        foreach (var cfg in Settings.Widgets)
        {
            var win = ShowWidgetWindow(cfg);
            win.PlayEntrance(idx * 110);
            idx++;
        }

        if (_useTrayIcon) CreateTrayIcon();
    }

    public void SaveSettings() => _store.TrySave(Settings, out _);

    private void ApplyAccentResources()
    {
        var p = ThemeCatalog.Get(Settings.ThemeId);
        Application.Current.Resources["AccentBrush"] = FrozenBrush(p.Accent);
        Application.Current.Resources["AccentBrush2"] = FrozenBrush(p.Accent2);
        Application.Current.Resources["AccentContrast"] = FrozenBrush(System.Windows.Media.Color.FromRgb(6, 17, 28));
    }

    private static System.Windows.Media.SolidColorBrush FrozenBrush(System.Windows.Media.Color c)
    {
        var b = new System.Windows.Media.SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private WidgetWindow ShowWidgetWindow(WidgetConfig cfg)
    {
        var win = new WidgetWindow(cfg, _icons) { Topmost = cfg.Topmost };
        win.AddWidgetRequested += w => AddWidget(w);
        win.DeleteWidgetRequested += w => RemoveWidget(w.Config.Id);
        win.AddButtonRequested += AddButtonToWidget;
        win.RemoveButtonRequested += RemoveButtonFromWidget;
        win.ActivateButtonRequested += ActivateButton;
        win.OpenClockRequested += _ => OpenClock();
        win.CycleThemeRequested += _ => CycleTheme();
        win.ExitAllRequested += _ => ExitAll();
        win.SettingsChanged += _ => SaveSettings();

        win.ApplyPalette(ThemeCatalog.Get(Settings.ThemeId));
        _widgets.Add(win);
        win.Show();
        return win;
    }

    public WidgetWindow AddWidget(WidgetWindow? near = null)
    {
        if (Settings.Widgets.Count >= SettingsService.MaxWidgets)
        {
            Notify("桌面组件", $"最多同时显示 {SettingsService.MaxWidgets} 个组件");
            return _widgets.Count > 0 ? _widgets[_widgets.Count - 1] : null!;
        }

        double baseLeft = near != null ? near.Left + 36 : SystemParameters.WorkArea.Left + 80 + (Settings.Widgets.Count % 4) * 36;
        double baseTop = near != null ? near.Top + 36 : SystemParameters.WorkArea.Top + 80 + (Settings.Widgets.Count % 4) * 36;
        var cfg = new WidgetConfig
        {
            Title = "快捷组件",
            Left = baseLeft,
            Top = baseTop,
            Topmost = near?.Config.Topmost ?? false,
            Buttons = SettingsService.BuildNewWidgetButtons()
        };
        Settings.Widgets.Add(cfg);
        SaveSettings();
        var created = ShowWidgetWindow(cfg);
        created.PlayEntrance(0);
        return created;
    }

    public void RemoveWidget(string id)
    {
        var cfg = Settings.Widgets.FirstOrDefault(w => w.Id == id);
        if (cfg != null) Settings.Widgets.Remove(cfg);
        var win = _widgets.FirstOrDefault(w => ReferenceEquals(w.Config, cfg) || w.Config.Id == id);
        if (win != null)
        {
            _widgets.Remove(win);
            win.Close();
        }
        SaveSettings();
    }

    private void AddButtonToWidget(WidgetWindow win)
    {
        if (_dialogOpen) return;
        if (win.Config.Buttons.Count >= SettingsService.MaxWidgetButtons)
        {
            Notify("添加按钮", $"每个组件最多添加 {SettingsService.MaxWidgetButtons} 个按钮");
            return;
        }

        _dialogOpen = true;
        try
        {
            var dlg = new WidgetButtonDialog(win);
            if (dlg.ShowDialog() == true && dlg.Result != null)
                AddButton(win, dlg.Result);
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    public bool AddButton(WidgetWindow win, WidgetButtonConfig cfg)
    {
        if (win.Config.Buttons.Count >= SettingsService.MaxWidgetButtons) return false;
        win.Config.Buttons.Add(cfg);
        win.RefreshButtons();
        SaveSettings();
        return true;
    }

    private void RemoveButtonFromWidget(WidgetWindow win, string buttonId) => RemoveButton(win, buttonId);

    public bool RemoveButton(WidgetWindow win, string buttonId)
    {
        var btn = win.Config.Buttons.FirstOrDefault(b => b.Id == buttonId);
        if (btn == null) return false;
        win.Config.Buttons.Remove(btn);
        win.RefreshButtons();
        SaveSettings();
        return true;
    }

    private void ActivateButton(WidgetWindow win, WidgetButtonConfig cfg)
    {
        if (cfg.Kind == WidgetButtonKind.FullscreenClock)
        {
            OpenClock();
            return;
        }
        if (!ShortcutLauncher.Launch(cfg.ToShortcutConfig(), out string? error))
            Notify("打开失败", error ?? "无法打开该入口");
    }

    public void OpenClock(StartupOptions? options = null)
    {
        if (_clock != null)
        {
            _clock.Reactivate(options);
            return;
        }

        var win = new MainWindow(options ?? new StartupOptions(), Settings) { KeepAliveOnClose = true };
        win.PaletteChanged += ApplyWidgetTheme;
        win.SettingsReset += ResetWidgets;
        win.Closed += (_, _) => { _clock = null; };
        _clock = win;
        win.Show();
        win.Activate();
    }

    public void CycleTheme()
    {
        Settings.ThemeId = ThemeCatalog.Next(Settings.ThemeId).Id;
        ApplyAccentResources();
        SaveSettings();
        var p = ThemeCatalog.Get(Settings.ThemeId);
        if (_clock != null) _clock.ApplyTheme(p, true);
        else ApplyWidgetTheme(p);
    }

    private void ApplyWidgetTheme(ThemePalette palette)
    {
        foreach (var widget in _widgets) widget.ApplyPalette(palette);
    }

    private void ResetWidgets()
    {
        foreach (var widget in _widgets.ToArray()) widget.Close();
        _widgets.Clear();
        foreach (var config in Settings.Widgets) ShowWidgetWindow(config);
    }

    public void ExitAll()
    {
        SaveSettings();
        _clock?.ClosePermanently();
        CleanupTray();
        Application.Current.Shutdown();
    }

    public void Cleanup()
    {
        CleanupTray();
        _clock?.ClosePermanently();
        foreach (var w in _widgets.ToArray()) w.Close();
        _widgets.Clear();
    }

    private void Notify(string title, string message)
    {
        if (_tray != null)
        {
            try
            {
                _tray.ShowBalloonTip(2200, title, message, System.Windows.Forms.ToolTipIcon.Info);
                return;
            }
            catch { /* fall through */ }
        }
        CrashLogger.Log($"{title}: {message}");
    }

    private void CreateTrayIcon()
    {
        try
        {
            using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/YeGoPanel;component/Assets/app.ico")).Stream;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            ms.Position = 0;
            _trayIconHandle = new System.Drawing.Icon(ms);
            _tray = new System.Windows.Forms.NotifyIcon
            {
                Text = "YeGoPanel · 液态玻璃桌面组件",
                Icon = _trayIconHandle,
                Visible = true
            };
            _tray.DoubleClick += (_, _) => OpenClock();
            _tray.MouseUp += (_, e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Right) ShowTrayContextMenu();
            };
        }
        catch (Exception ex)
        {
            CrashLogger.Log("创建托盘图标失败", ex);
        }
    }

    private void ShowTrayContextMenu()
    {
        var menu = new ContextMenu
        {
            Style = (Style)Application.Current.FindResource("YeGoPanelContextMenu"),
            Placement = System.Windows.Controls.Primitives.PlacementMode.AbsolutePoint
        };
        MenuItem Make(string text, Action action)
        {
            var mi = new MenuItem
            {
                Header = text,
                Style = (Style)Application.Current.FindResource("YeGoPanelMenuItem")
            };
            mi.Click += (_, _) => { menu.IsOpen = false; action(); };
            return mi;
        }

        menu.Items.Add(Make("新建桌面组件", () => AddWidget(_widgets.Count > 0 ? _widgets[0] : null)));
        menu.Items.Add(Make("打开全屏时钟", () => OpenClock()));
        menu.Items.Add(Make("切换主题", CycleTheme));
        menu.Items.Add(new Separator { Style = (Style)Application.Current.FindResource("YeGoPanelMenuSeparator") });
        menu.Items.Add(Make("退出 YeGoPanel", ExitAll));

        var cursor = System.Windows.Forms.Cursor.Position;
        double dpiScale = 1.0;
        var primary = System.Windows.Forms.Screen.PrimaryScreen;
        if (primary != null && SystemParameters.PrimaryScreenWidth > 1)
            dpiScale = primary.Bounds.Width / SystemParameters.PrimaryScreenWidth;
        if (dpiScale < 0.5 || double.IsNaN(dpiScale)) dpiScale = 1.0;

        menu.HorizontalOffset = cursor.X / dpiScale;
        menu.VerticalOffset = cursor.Y / dpiScale;
        menu.IsOpen = true;
    }

    private void CleanupTray()
    {
        if (_tray != null)
        {
            _tray.Visible = false;
            _tray.Dispose();
            _tray = null;
        }
        _trayIconHandle?.Dispose();
        _trayIconHandle = null;
    }
}
