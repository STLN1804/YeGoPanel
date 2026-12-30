using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using YeGoPanel.Models;
using YeGoPanel.Services;
using YeGoPanel.Views;

namespace YeGoPanel;

public partial class MainWindow : Window, ISettingsHost
{
    private readonly StartupOptions _options;
    private readonly SettingsService _store = new();
    private readonly ShortcutIconService _icons = new();
    private readonly ObservableCollection<ShortcutItem> _shortcuts = new();
    private readonly DispatcherTimer _clockTimer = new();
    private readonly DispatcherTimer _toastTimer = new();
    private readonly DispatcherTimer _cursorTimer = new();
    private readonly AppSettings _settings;

    private ThemePalette _palette;
    private NativeMethods.ITaskbarList2? _taskbar;
    private bool _taskbarFailed;
    private long _lastSecond = -1;
    public event Action<ThemePalette>? PaletteChanged;
    public event Action? SettingsReset;
    private bool _initialized;
    private bool _locked;
    private bool _isFullscreen = true;
    private bool _cursorHidden;
    private bool _settingsOpen;
    private int _shortcutLoadVersion;
    private string _appliedMonitorKey = "";
    private DateTime _lastLockHintUtc = DateTime.MinValue;
    private bool _syncingModeRadios;
    private bool _saveErrorShown;
    private bool _inputStateInitialized;
    private IntPtr _originalHkl;

    private SettingsView? _settingsView;

    private MenuItem? _menuStandby;
    private MenuItem? _menuFlip;
    private MenuItem? _menuLiquid;
    private MenuItem? _menuTheme;
    private MenuItem? _menuFullscreen;
    private MenuItem? _menuSettings;
    private MenuItem? _menuEnterLock;
    private MenuItem? _menuExitLock;
    private MenuItem? _menuExitAll;
    private Separator? _menuSepA;
    private Separator? _menuSepB;
    private Separator? _menuSepC;

    public MainWindow(StartupOptions options, AppSettings? sharedSettings = null)
    {
        _options = options;
        InitializeComponent();

        _settings = sharedSettings ?? _store.Load();
        if (options.ForceStyle is ClockStyle forcedStyle) _settings.ClockStyle = forcedStyle;
        if (!string.IsNullOrWhiteSpace(options.ForceTheme)) _settings.ThemeId = ThemeCatalog.Get(options.ForceTheme).Id;
        if (options.ForceWindowed) _isFullscreen = false;

        _palette = ThemeCatalog.Get(_settings.ThemeId);
        _settings.ThemeId = _palette.Id;

        _clockTimer.Interval = TimeSpan.FromMilliseconds(80);
        _clockTimer.Tick += (_, _) => OnClockTick();

        _toastTimer.Tick += (_, _) => HideToast();

        _cursorTimer.Interval = TimeSpan.FromSeconds(1.9);
        _cursorTimer.Tick += (_, _) => OnCursorIdle();

        Loaded += (_, _) => Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplaysChanged;
        Closed += (_, _) => Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplaysChanged;
        StateChanged += Window_StateChanged;
        IsVisibleChanged += Window_IsVisibleChanged;
    }

    // =====================================================================
    //  ISettingsHost
    // =====================================================================
    public AppSettings Settings => _settings;
    public ObservableCollection<ShortcutItem> Shortcuts => _shortcuts;
    public ShortcutIconService Icons => _icons;
    public bool IsFullscreen => _isFullscreen;
    public bool KeepAliveOnClose { get; set; }
    private bool _forceClose;
    private bool _wasMinimized;
    public string DataDir => AppPaths.DataDir;

    // =====================================================================
    //  Window lifetime
    // =====================================================================
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        EnsureTaskbar();
        ApplyWindowLayout();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        SwitchInputLanguage(dashboard: true);
        Dock.SetItemsSource(_shortcuts);
        Dock.ShortcutActivated += OnShortcutActivated;
        BuildContextMenu();

        RebuildShortcuts(refreshSettingsView: false);
        ApplyTheme(_palette, animate: false);
        Backdrop.SetMotion(_settings.AmbientMotion);
        ApplyDockVisibility();
        ApplyPower();
        ShowStyleView(_settings.ClockStyle, animate: false);

        _initialized = true;
        _lastSecond = DateTime.Now.Ticks / TimeSpan.TicksPerSecond;
        UpdateActiveClock(DateTime.Now, false);
        _clockTimer.Start();

        bool shouldLock = _options.ForceLock || (_settings.LockOnStart && !_options.OpenSettings);
        if (shouldLock)
        {
            EnterLock(showHint: true);
        }
        else
        {
            if (_options.OpenSettings) OpenSettings();
            if (!_settings.HasShownHint)
            {
                _settings.HasShownHint = true;
                SaveSettings();
                ShowToast("欢迎使用 YeGoPanel · 按 S 打开设置，按 L 进入纯净模式", "\uE946", 4200);
            }
        }

        PlayEntranceAnimation();
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _clockTimer.Stop();
        _toastTimer.Stop();
        _cursorTimer.Stop();
        Mouse.OverrideCursor = null;

        if (KeepAliveOnClose && !_forceClose)
        {
            e.Cancel = true;
            if (_settingsOpen) CloseSettings();
            if (_locked) ExitLock();
            Hide();
            RestoreInputLanguage();
            _inputStateInitialized = false;
        }
    }

    public void ClosePermanently()
    {
        _forceClose = true;
        KeepAliveOnClose = false;
        Close();
    }

    public void MinimizeClock()
    {
        ShowInTaskbar = true;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) MarkFullscreen(hwnd, false);
        WindowState = WindowState.Minimized;
    }

    public void Reactivate(StartupOptions? options)
    {
        RestoreFromMinimized();
        if (!IsVisible) Show();
        if (_appliedMonitorKey != MonitorKey()) ApplyWindowLayout();
        if (_locked && (options?.OpenSettings == true || options?.ForceWindowed == true)) ExitLock();
        if (_isFullscreen == (options?.ForceWindowed == true)) ToggleFullscreen();
        if (options?.ForceStyle is ClockStyle style) SetClockStyle(style, false);
        if (!string.IsNullOrWhiteSpace(options?.ForceTheme))
        {
            ApplyTheme(ThemeCatalog.Get(options.ForceTheme), true);
            SaveSettings();
        }
        if (options?.ForceLock == true) EnterLock();
        else if (options?.OpenSettings == true) OpenSettings();
        Activate();
        NativeMethods.SetForegroundWindow(new WindowInteropHelper(this).Handle);
    }

    public void RestoreFromMinimized()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (WindowState == WindowState.Minimized)
        {
            _wasMinimized = true;
            if (hwnd != IntPtr.Zero) MarkFullscreen(hwnd, false);
            _clockTimer.Stop();
            _cursorTimer.Stop();
            Mouse.OverrideCursor = null;
            _cursorHidden = false;
            PowerService.Disable();
            return;
        }
        if (WindowState == WindowState.Normal)
        {
            if (IsVisible)
            {
                UpdateActiveClock(DateTime.Now, false);
                _clockTimer.Start();
                if (_locked) _cursorTimer.Start();
                ApplyPower();
            }
            if (_wasMinimized)
            {
                _wasMinimized = false;
                if (_isFullscreen || _appliedMonitorKey != MonitorKey()) ApplyWindowLayout();
            }
        }
    }

    private void Window_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            _lastSecond = DateTime.Now.Ticks / TimeSpan.TicksPerSecond;
            UpdateActiveClock(DateTime.Now, false);
            if (_initialized) SwitchInputLanguage(!_settingsOpen);
            if (WindowState != WindowState.Minimized) _clockTimer.Start();
            ApplyPower();
        }
        else
        {
            _clockTimer.Stop();
            _cursorTimer.Stop();
            PowerService.Disable();
        }
    }

    private void PlayEntranceAnimation()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        AnimateSlideIn(TopBar, 0, -16, 680, 0, ease);
        var active = ViewForStyle(_settings.ClockStyle);
        active.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(0.94, 0.94);
        active.RenderTransform = scale;
        active.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(720)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(820)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(820)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        AnimateSlideIn(Dock, 28, 0, 780, 110, ease);
    }

    private static void AnimateSlideIn(FrameworkElement el, double fromY, double toY, int durationMs, int delayMs, EasingFunctionBase ease)
    {
        el.RenderTransform = new TranslateTransform();
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(durationMs))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs), EasingFunction = ease, FillBehavior = FillBehavior.Stop
        });
        ((TranslateTransform)el.RenderTransform).BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(fromY, toY, TimeSpan.FromMilliseconds(durationMs))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs), EasingFunction = ease, FillBehavior = FillBehavior.Stop
        });
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        RestoreInputLanguage();
        PowerService.Disable();
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) MarkFullscreen(hwnd, false);
    }

    // =====================================================================
    //  Window layout / fullscreen / topmost
    // =====================================================================
    private void EnsureTaskbar()
    {
        if (_taskbar != null || _taskbarFailed) return;
        try
        {
            var list = (NativeMethods.ITaskbarList2)new NativeMethods.TaskbarList();
            list.HrInit();
            _taskbar = list;
        }
        catch (Exception ex)
        {
            _taskbarFailed = true;
            CrashLogger.Log("TaskbarList 不可用", ex);
        }
    }

    private void MarkFullscreen(IntPtr hwnd, bool fullscreen)
    {
        if (hwnd == IntPtr.Zero) return;
        try { _taskbar?.MarkFullscreenWindow(hwnd, fullscreen); }
        catch { /* Shell may not be ready; harmless. */ }
    }

    private string MonitorKey() => (_settings.MonitorDeviceName ?? "") + "|" + _settings.MonitorIndex.ToString();

    private void DisplaysChanged(object? sender, EventArgs e) =>
        Dispatcher.InvokeAsync(() =>
        {
            if (IsVisible && WindowState != WindowState.Minimized) ApplyWindowLayout();
            else _appliedMonitorKey = "";
        });

    private void ApplyWindowLayout()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        var monitor = MonitorService.Resolve(_settings);
        _appliedMonitorKey = MonitorKey();

        if (_isFullscreen)
        {
            WindowState = WindowState.Normal;
            WindowedFrame.Visibility = Visibility.Collapsed;

            bool top = _locked && _settings.LockTopmost;
            IntPtr after = top ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_TOP;
            NativeMethods.SetWindowPos(hwnd, after,
                monitor.Bounds.X, monitor.Bounds.Y, monitor.Bounds.Width, monitor.Bounds.Height,
                NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_SHOWWINDOW);
            MarkFullscreen(hwnd, true);
            Topmost = top;
        }
        else
        {
            Topmost = false;
            WindowState = WindowState.Normal;
            MarkFullscreen(hwnd, false);
            WindowedFrame.Visibility = Visibility.Visible;

            double dpi = 1.0;
            try { dpi = VisualTreeHelper.GetDpi(this).DpiScaleX; } catch { /* ignore */ }
            if (dpi <= 0.1) dpi = 1.0;

            var wa = monitor.WorkingArea;
            int w = (int)Math.Round(1280 * dpi);
            int h = (int)Math.Round(720 * dpi);
            w = Math.Min(w, Math.Max(640, wa.Width - 48));
            h = Math.Min(h, Math.Max(360, wa.Height - 48));
            int x = wa.X + (wa.Width - w) / 2;
            int y = wa.Y + (wa.Height - h) / 2;

            NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOP, x, y, w, h,
                NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_SHOWWINDOW);
        }

        UpdateFullscreenGlyph();
    }

    private void UpdateFullscreenGlyph()
    {
        FullscreenButton.Content = _isFullscreen ? "\uE73F" : "\uE740";
        FullscreenButton.ToolTip = _isFullscreen ? "切换为窗口模式 (F11)" : "切换为全屏模式 (F11)";
        _settingsView?.RefreshWindowMode();
    }

    public void ToggleFullscreen()
    {
        _isFullscreen = !_isFullscreen;
        ApplyWindowLayout();
        ShowToast(_isFullscreen ? "已切换为全屏" : "已切换为窗口模式", "\uE740", 1500);
    }

    private void ApplyTopmost()
    {
        Topmost = _isFullscreen && _locked && _settings.LockTopmost;
    }

    private void ApplyPower()
    {
        if (IsVisible && WindowState != WindowState.Minimized && _settings.PreventSleep) PowerService.Enable();
        else PowerService.Disable();
    }

    // =====================================================================
    //  Theme / style
    // =====================================================================
    public void ApplyTheme(ThemePalette palette, bool animate)
    {
        _palette = palette;
        _settings.ThemeId = palette.Id;

        Backdrop.ApplyPalette(palette, animate);
        StandbyView.ApplyPalette(palette);
        FlipView.ApplyPalette(palette);
        LiquidView.ApplyPalette(palette);
        Dock.ApplyPalette(palette);
        PaletteChanged?.Invoke(palette);

        var res = Application.Current.Resources;
        res["AccentBrush"] = Freeze(new SolidColorBrush(palette.Accent));
        res["AccentBrush2"] = Freeze(new SolidColorBrush(palette.Accent2));
        res["AccentContrast"] = Freeze(new SolidColorBrush(Color.FromRgb(6, 15, 25)));
    }

    private static SolidColorBrush Freeze(SolidColorBrush b)
    {
        b.Freeze();
        return b;
    }

    private void CycleTheme()
    {
        var next = ThemeCatalog.Next(_settings.ThemeId);
        ApplyTheme(next, true);
        SaveSettings();
        ShowToast($"主题 · {next.Name}", "\uE790", 1400);
    }

    private FrameworkElement ViewForStyle(ClockStyle style) => style switch
    {
        ClockStyle.Flip => FlipView,
        ClockStyle.LiquidGlass => LiquidView,
        _ => StandbyView
    };

    private static string StyleDisplayName(ClockStyle style) => style switch
    {
        ClockStyle.Flip => "翻页时钟",
        ClockStyle.LiquidGlass => "液态玻璃时钟",
        _ => "待机时钟"
    };

    private bool IsViewVisible(ClockStyle style) => ViewForStyle(style).Visibility == Visibility.Visible;

    private void ShowStyleView(ClockStyle style, bool animate)
    {
        _settings.ClockStyle = style;
        FrameworkElement target = ViewForStyle(style);
        foreach (var other in new FrameworkElement[] { StandbyView, FlipView, LiquidView })
        {
            if (ReferenceEquals(other, target)) continue;
            other.BeginAnimation(OpacityProperty, null);
            other.Opacity = 1;
            other.Visibility = Visibility.Collapsed;
        }

        target.Visibility = Visibility.Visible;
        target.BeginAnimation(OpacityProperty, null);
        if (animate)
        {
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            target.BeginAnimation(OpacityProperty, fade);
        }
        else
        {
            target.Opacity = 1;
        }

        SyncModeRadios();
        UpdateActiveClock(DateTime.Now, false);
    }

    private void SyncModeRadios()
    {
        _syncingModeRadios = true;
        ModeStandbyRadio.IsChecked = _settings.ClockStyle == ClockStyle.Standby;
        ModeFlipRadio.IsChecked = _settings.ClockStyle == ClockStyle.Flip;
        ModeLiquidRadio.IsChecked = _settings.ClockStyle == ClockStyle.LiquidGlass;
        _syncingModeRadios = false;
    }

    private void SetClockStyle(ClockStyle style, bool announce)
    {
        if (_settings.ClockStyle == style && IsViewVisible(style)) return;
        ShowStyleView(style, true);
        SaveSettings();
        if (announce) ShowToast(StyleDisplayName(style), "\uE823", 1400);
    }

    // =====================================================================
    //  Clock ticking
    // =====================================================================
    private void OnClockTick()
    {
        if (!_initialized) return;
        var now = DateTime.Now;
        long second = now.Ticks / TimeSpan.TicksPerSecond;
        if (second == _lastSecond) return;
        _lastSecond = second;
        UpdateActiveClock(now, true);
    }

    private void UpdateActiveClock(DateTime now, bool animate)
    {
        if (_settings.ClockStyle == ClockStyle.Standby)
            StandbyView.Update(now, _settings);
        else if (_settings.ClockStyle == ClockStyle.Flip)
            FlipView.Update(now, _settings, animate);
        else
            LiquidView.Update(now, _settings, animate);
    }

    // =====================================================================
    //  Settings application
    // =====================================================================
    public void NotifySettingsChanged()
    {
        if (!string.Equals(_settings.ThemeId, _palette.Id, StringComparison.OrdinalIgnoreCase))
            ApplyTheme(ThemeCatalog.Get(_settings.ThemeId), true);

        if (!IsViewVisible(_settings.ClockStyle))
            ShowStyleView(_settings.ClockStyle, false);

        Backdrop.SetMotion(_settings.AmbientMotion);
        ApplyDockVisibility();
        ApplyPower();
        if (_locked) ApplyTopmost();

        if (MonitorKey() != _appliedMonitorKey)
            ApplyWindowLayout();

        UpdateActiveClock(DateTime.Now, false);
        SaveSettings();
    }

    private void SaveSettings()
    {
        if (_store.TrySave(_settings, out string? error))
        {
            _saveErrorShown = false;
            return;
        }
        if (!_saveErrorShown)
        {
            _saveErrorShown = true;
            ShowToast("设置保存失败：" + error, "\uE783", 3200);
        }
    }

    private void ApplyDockVisibility()
    {
        bool show = !_locked && _settings.ShowDock && _shortcuts.Count > 0;
        Dock.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    // =====================================================================
    //  Shortcuts
    // =====================================================================
    private void RebuildShortcuts(bool refreshSettingsView = true)
    {
        int version = ++_shortcutLoadVersion;
        _shortcuts.Clear();
        foreach (var cfg in _settings.Shortcuts)
        {
            var item = new ShortcutItem(cfg) { Icon = _icons.LoadIcon(cfg.IconFile) };
            _shortcuts.Add(item);
        }

        ApplyDockVisibility();

        foreach (var item in _shortcuts)
        {
            if (item.Icon == null) _ = ResolveIconAsync(item, version);
        }

        if (refreshSettingsView && _settingsOpen) _settingsView?.RefreshShortcutList();
    }

    private async Task ResolveIconAsync(ShortcutItem item, int version)
    {
        string? file = await _icons.EnsureIconAsync(item.Config);
        if (version != _shortcutLoadVersion) return;
        if (file == null) return;

        item.Config.IconFile = file;
        if (item.Icon == null) item.Icon = _icons.LoadIcon(file);
        SaveSettings();
        if (_settingsOpen) _settingsView?.RefreshShortcutList();
    }

    private void OnShortcutActivated(ShortcutItem item)
    {
        if (_locked) return;
        if (ShortcutLauncher.Launch(item.Config, out string? error))
            ShowToast($"正在打开 · {item.Name}", "\uE768", 1400);
        else
            ShowToast(error ?? "无法打开该入口", "\uE783", 2800);
    }

    public (bool ok, string? error) SaveShortcut(ShortcutConfig config, string? editingId)
    {
        if (string.IsNullOrWhiteSpace(config.Name)) return (false, "请输入入口名称");
        config.Name = config.Name.Trim();
        if (config.Name.Length > 24) return (false, "名称最多 24 个字符");

        if (config.Kind == ShortcutKind.Web)
        {
            if (!ShortcutLauncher.TryNormalizeWebUrl(config.Target, out string url, out string? urlError))
                return (false, urlError);
            config.Target = url;
        }
        else
        {
            string target = (config.Target ?? "").Trim().Trim('"');
            if (target.Length == 0) return (false, "请输入程序路径或程序名");
            if (target.Contains("://", StringComparison.Ordinal)) return (false, "应用入口请填写程序路径，而不是网址");
            string resolved = ShortcutLauncher.ResolveExecutable(target);
            bool looksLikePath = target.Contains('\\') || target.Contains('/') || Path.IsPathRooted(target);
            if (looksLikePath && !File.Exists(resolved) && !Directory.Exists(resolved))
                return (false, "找不到该程序或文件，请检查路径是否正确");
            if (!looksLikePath && !File.Exists(resolved))
                return (false, $"找不到程序“{target}”，请点击“浏览”选择程序");
            config.Target = target;
        }

        if (editingId == null)
        {
            if (_settings.Shortcuts.Count >= AppSettings.MaxShortcuts)
                return (false, "最多只能添加 10 个快捷入口");
            config.Id = string.IsNullOrWhiteSpace(config.Id) ? Guid.NewGuid().ToString("N") : config.Id;
            config.IconFile = null;
            _settings.Shortcuts.Add(config);
        }
        else
        {
            var existing = _settings.Shortcuts.FirstOrDefault(s => s.Id == editingId);
            if (existing == null) return (false, "该入口已不存在");
            bool targetChanged = existing.Target != config.Target || existing.Kind != config.Kind;
            existing.Name = config.Name;
            existing.Target = config.Target;
            existing.Kind = config.Kind;
            if (targetChanged) existing.IconFile = null;
        }

        RebuildShortcuts();
        SaveSettings();
        return (true, null);
    }

    public bool DeleteShortcut(string id)
    {
        var existing = _settings.Shortcuts.FirstOrDefault(s => s.Id == id);
        if (existing == null) return false;
        _settings.Shortcuts.Remove(existing);
        RebuildShortcuts();
        SaveSettings();
        return true;
    }

    public bool MoveShortcut(string id, int delta)
    {
        int index = _settings.Shortcuts.FindIndex(s => s.Id == id);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= _settings.Shortcuts.Count) return false;
        var cfg = _settings.Shortcuts[index];
        _settings.Shortcuts.RemoveAt(index);
        _settings.Shortcuts.Insert(target, cfg);
        RebuildShortcuts();
        SaveSettings();
        return true;
    }

    // =====================================================================
    //  System integrations
    // =====================================================================
    public (bool ok, string? error) SetAutoStart(bool enabled)
    {
        if (!StartupService.SetEnabled(enabled, out string? error))
            return (false, error ?? "设置开机启动失败");
        _settings.LaunchAtStartup = enabled;
        SaveSettings();
        return (true, null);
    }

    public void ResetAllSettings()
    {
        if (_settings.LaunchAtStartup)
        {
            StartupService.SetEnabled(false, out _);
        }

        var defaults = _store.CreateDefaults();
        defaults.HasShownHint = true;
        _settings.CopyFrom(defaults);
        SettingsReset?.Invoke();
        if (_appliedMonitorKey != MonitorKey()) ApplyWindowLayout();

        ApplyTheme(ThemeCatalog.Get(_settings.ThemeId), true);
        ShowStyleView(_settings.ClockStyle, false);
        Backdrop.SetMotion(_settings.AmbientMotion);
        RebuildShortcuts(refreshSettingsView: false);
        ApplyDockVisibility();
        ApplyPower();
        if (_locked) ApplyTopmost();
        SaveSettings();

        _settingsView?.LoadFromHost();
        ShowToast("已恢复默认设置", "\uE73E", 2000);
    }

    public void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataDir}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            CrashLogger.Log("打开数据目录失败", ex);
            ShowToast("无法打开数据目录", "\uE783", 2200);
        }
    }

    public void ExitApp()
    {
        _forceClose = true;
        KeepAliveOnClose = false;
        Application.Current.Shutdown();
    }

    // =====================================================================
    //  Input language
    //  Dashboard mode has no text input, so the window is pinned to the
    //  English (US) keyboard layout. Otherwise a Chinese/CJK IME would swallow
    //  letter shortcuts (S, L, T…) as composition input. While settings are
    //  open the user's original layout is restored so Chinese can be typed
    //  into text boxes.
    // =====================================================================
    private const uint WmInputLangChangeRequest = 0x0050;
    private const uint KlfNotTellShell = 0x00000080;
    private const string EnglishLayoutId = "00000409";

    private void SwitchInputLanguage(bool dashboard)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        if (!_inputStateInitialized)
        {
            _originalHkl = NativeMethods.GetKeyboardLayout(0);
            _inputStateInitialized = true;
        }

        IntPtr target = _originalHkl;
        if (dashboard)
        {
            IntPtr english = NativeMethods.LoadKeyboardLayout(EnglishLayoutId, KlfNotTellShell);
            if (english != IntPtr.Zero) target = english;
        }

        if (target == IntPtr.Zero) return;
        NativeMethods.PostMessage(hwnd, WmInputLangChangeRequest, IntPtr.Zero, target);
    }

    private void RestoreInputLanguage()
    {
        if (!_inputStateInitialized || _originalHkl == IntPtr.Zero) return;
        try { NativeMethods.ActivateKeyboardLayout(_originalHkl, 0); }
        catch { /* best effort */ }
    }

    // =====================================================================
    //  Settings overlay
    // =====================================================================
    private void OpenSettings()
    {
        if (_locked || _settingsOpen) return;
        SwitchInputLanguage(dashboard: false);

        if (_settingsView == null)
        {
            _settingsView = new SettingsView(this);
            SettingsScaler.Child = _settingsView;
        }

        _settingsView.LoadFromHost();
        SettingsLayer.Visibility = Visibility.Visible;
        _settingsOpen = true;
        AnimateSettingsOpen();
    }

    private void CloseSettings()
    {
        if (!_settingsOpen) return;
        _settingsOpen = false;
        SettingsLayer.BeginAnimation(OpacityProperty, null);
        SettingsLayer.Visibility = Visibility.Collapsed;
        SwitchInputLanguage(dashboard: true);
    }

    public void RequestCloseSettings() => CloseSettings();

    private void AnimateSettingsOpen()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        SettingsLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)));
        SettingsScaler.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        SettingsScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.965, 1, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
        SettingsScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.965, 1, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
    }

    // =====================================================================
    //  Pure / lock mode
    // =====================================================================
    private void EnterLock(bool showHint = true)
    {
        if (_locked) return;
        if (_settingsOpen) CloseSettings();

        _locked = true;
        if (!_isFullscreen)
        {
            _isFullscreen = true;
            ApplyWindowLayout();
        }
        else
        {
            ApplyTopmost();
        }

        TopBar.Visibility = Visibility.Collapsed;
        ApplyDockVisibility();

        _cursorHidden = false;
        Mouse.OverrideCursor = null;
        _cursorTimer.Stop();
        _cursorTimer.Start();
        Activate();

        if (showHint)
        {
            _lastLockHintUtc = DateTime.UtcNow;
            ShowToast("已进入纯净模式 · 按 Esc 退出", "\uE72E", 3200);
        }
    }

    private void ExitLock()
    {
        if (!_locked) return;
        _locked = false;

        _cursorTimer.Stop();
        _cursorHidden = false;
        Mouse.OverrideCursor = null;

        TopBar.Visibility = Visibility.Visible;
        ApplyDockVisibility();
        ApplyTopmost();
        ShowToast("已退出纯净模式", "\uE73E", 1600);
    }

    private void OnCursorIdle()
    {
        if (!_locked) return;
        _cursorTimer.Stop();
        _cursorHidden = true;
        Mouse.OverrideCursor = Cursors.None;
    }

    private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_locked) return;
        if (_cursorHidden)
        {
            _cursorHidden = false;
            Mouse.OverrideCursor = null;
            if ((DateTime.UtcNow - _lastLockHintUtc).TotalSeconds > 25)
            {
                _lastLockHintUtc = DateTime.UtcNow;
                ShowToast("按 Esc 退出纯净模式", "\uE72E", 2200);
            }
        }
        _cursorTimer.Stop();
        _cursorTimer.Start();
    }

    // =====================================================================
    //  Keyboard
    // =====================================================================
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        // When a Chinese IME is active, letter keys arrive as Key.ImeProcessed.
        // Resolve the real key so global shortcuts still work; handled shortcuts
        // are swallowed before the IME starts a composition.
        if (key == Key.ImeProcessed) key = e.ImeProcessedKey;

        if (key == Key.Escape)
        {
            if (_settingsOpen)
            {
                if (_settingsView != null && _settingsView.HandleEscape())
                {
                    e.Handled = true;
                    return;
                }
                CloseSettings();
                e.Handled = true;
                return;
            }
            if (_locked)
            {
                ExitLock();
                e.Handled = true;
                return;
            }
            Close();
            e.Handled = true;
            return;
        }

        if (_settingsOpen || _locked) return;
        if (Keyboard.FocusedElement is TextBoxBase) return;

        var mods = Keyboard.Modifiers;
        if (mods != ModifierKeys.None) return;

        switch (key)
        {
            case Key.S:
                OpenSettings();
                e.Handled = true;
                break;
            case Key.L:
                EnterLock();
                e.Handled = true;
                break;
            case Key.D1:
            case Key.NumPad1:
                SetClockStyle(ClockStyle.Standby, true);
                e.Handled = true;
                break;
            case Key.D2:
            case Key.NumPad2:
                SetClockStyle(ClockStyle.Flip, true);
                e.Handled = true;
                break;
            case Key.D3:
            case Key.NumPad3:
                SetClockStyle(ClockStyle.LiquidGlass, true);
                e.Handled = true;
                break;
            case Key.T:
                CycleTheme();
                e.Handled = true;
                break;
            case Key.F11:
                ToggleFullscreen();
                e.Handled = true;
                break;
        }
    }

    // =====================================================================
    //  Top bar / context menu handlers
    // =====================================================================
    private void ThemeButton_Click(object sender, RoutedEventArgs e) => CycleTheme();

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void LockButton_Click(object sender, RoutedEventArgs e) => EnterLock();

    private void FullscreenButton_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();
    private void TrafficRed_Click(object sender, RoutedEventArgs e) => Close();
    private void TrafficYellow_Click(object sender, RoutedEventArgs e) => MinimizeClock();
    private void TrafficGreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void ModeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingModeRadios || !_initialized) return;
        var style = ReferenceEquals(sender, ModeFlipRadio) ? ClockStyle.Flip
            : ReferenceEquals(sender, ModeLiquidRadio) ? ClockStyle.LiquidGlass : ClockStyle.Standby;
        if (_settings.ClockStyle != style || !IsViewVisible(style))
            SetClockStyle(style, true);
    }

    private void BrandPill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_isFullscreen) return;
        if (e.ClickCount == 2)
        {
            ToggleFullscreen();
            e.Handled = true;
            return;
        }
        try { DragMove(); } catch { /* ignore */ }
    }

    private void RootGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_settingsOpen) return;
        if (_isFullscreen) return;

        if (e.ClickCount == 2)
        {
            ToggleFullscreen();
            e.Handled = true;
            return;
        }
        try { DragMove(); } catch { /* ignore */ }
    }

    private void BuildContextMenu()
    {
        var menu = new ContextMenu { Style = (Style)FindResource("YeGoPanelContextMenu") };
        var itemStyle = (Style)FindResource("YeGoPanelMenuItem");
        var sepStyle = (Style)FindResource("YeGoPanelMenuSeparator");

        MenuItem Make(string header, Action action)
        {
            var mi = new MenuItem { Header = header, Style = itemStyle };
            mi.Click += (_, _) =>
            {
                menu.IsOpen = false;
                action();
            };
            return mi;
        }
        Separator Sep() => new() { Style = sepStyle };

        _menuStandby = Make("待机时钟  ·  1", () => SetClockStyle(ClockStyle.Standby, true));
        _menuFlip = Make("翻页时钟  ·  2", () => SetClockStyle(ClockStyle.Flip, true));
        _menuLiquid = Make("液态玻璃时钟  ·  3", () => SetClockStyle(ClockStyle.LiquidGlass, true));
        _menuTheme = Make("切换主题  ·  T", CycleTheme);
        _menuFullscreen = Make("窗口 / 全屏  ·  F11", ToggleFullscreen);
        _menuSettings = Make("设置  ·  S", OpenSettings);
        _menuEnterLock = Make("纯净模式  ·  L", () => EnterLock());
        _menuExitLock = Make("退出纯净模式  ·  Esc", ExitLock);
        _menuExitAll = Make("退出 YeGoPanel（含桌面组件）", ExitApp);
        var menuCloseClock = Make("关闭全屏时钟（返回桌面）", Close);
        _menuSepA = Sep();
        _menuSepB = Sep();
        _menuSepC = Sep();

        menu.Items.Add(_menuStandby);
        menu.Items.Add(_menuFlip);
        menu.Items.Add(_menuLiquid);
        menu.Items.Add(_menuSepA);
        menu.Items.Add(_menuTheme);
        menu.Items.Add(_menuFullscreen);
        menu.Items.Add(_menuSepB);
        menu.Items.Add(_menuSettings);
        menu.Items.Add(_menuEnterLock);
        menu.Items.Add(_menuExitLock);
        menu.Items.Add(_menuSepC);
        menu.Items.Add(menuCloseClock);
        menu.Items.Add(_menuExitAll);

        menu.Opened += (_, _) => UpdateContextMenuState();
        RootGrid.ContextMenu = menu;
    }

    private void UpdateContextMenuState()
    {
        bool locked = _locked;
        Visibility normal = locked ? Visibility.Collapsed : Visibility.Visible;
        Visibility lockOnly = locked ? Visibility.Visible : Visibility.Collapsed;

        _menuStandby!.Visibility = normal;
        _menuFlip!.Visibility = normal;
        _menuLiquid!.Visibility = normal;
        _menuTheme!.Visibility = normal;
        _menuFullscreen!.Visibility = normal;
        _menuSettings!.Visibility = normal;
        _menuEnterLock!.Visibility = normal;
        _menuSepA!.Visibility = normal;
        _menuSepB!.Visibility = normal;
        _menuExitLock!.Visibility = lockOnly;
        _menuSepC!.Visibility = Visibility.Visible;
    }

    // =====================================================================
    //  Toast
    // =====================================================================
    private void ShowToast(string message, string glyph = "\uE946", int durationMs = 1800)
    {
        ToastText.Text = message;
        ToastIcon.Text = string.IsNullOrEmpty(glyph) ? "\uE946" : glyph;

        _toastTimer.Stop();
        var fadeIn = new DoubleAnimation(1, TimeSpan.FromMilliseconds(170))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Toast.BeginAnimation(OpacityProperty, fadeIn);

        _toastTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(600, durationMs));
        _toastTimer.Start();
    }

    private void HideToast()
    {
        _toastTimer.Stop();
        var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(340))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        Toast.BeginAnimation(OpacityProperty, fadeOut);
    }
}
