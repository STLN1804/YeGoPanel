using System;
using System.Collections.Generic;
using System.Linq;

namespace YeGoPanel.Models;

public enum ClockStyle
{
    Standby,
    Flip,
    LiquidGlass
}

public enum ShortcutKind
{
    Application,
    Web
}

public sealed class ShortcutConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";
    public ShortcutKind Kind { get; set; } = ShortcutKind.Application;
    public string? IconFile { get; set; }
}

public sealed class AppSettings
{
    public const int MaxShortcuts = 10;

    public int SchemaVersion { get; set; } = 1;
    public ClockStyle ClockStyle { get; set; } = ClockStyle.Standby;
    public string ThemeId { get; set; } = "aurora";
    public bool Use24Hour { get; set; } = true;
    public bool ShowSeconds { get; set; } = true;
    public bool ShowLunar { get; set; } = true;
    public bool ShowProgress { get; set; } = true;
    public bool ShowDock { get; set; } = true;
    public bool AmbientMotion { get; set; } = false;
    public bool LockOnStart { get; set; } = false;
    public bool LockTopmost { get; set; } = true;
    public bool PreventSleep { get; set; } = true;
    public bool LaunchAtStartup { get; set; } = false;
    public int MonitorIndex { get; set; } = 0;
    public string? MonitorDeviceName { get; set; }
    public bool HasShownHint { get; set; } = false;
    public List<ShortcutConfig> Shortcuts { get; set; } = new();
    public bool WidgetsInitialized { get; set; } = false;
    public List<WidgetConfig> Widgets { get; set; } = new();

    public void CopyFrom(AppSettings other)
    {
        SchemaVersion = other.SchemaVersion;
        ClockStyle = other.ClockStyle;
        ThemeId = other.ThemeId;
        Use24Hour = other.Use24Hour;
        ShowSeconds = other.ShowSeconds;
        ShowLunar = other.ShowLunar;
        ShowProgress = other.ShowProgress;
        ShowDock = other.ShowDock;
        AmbientMotion = other.AmbientMotion;
        LockOnStart = other.LockOnStart;
        LockTopmost = other.LockTopmost;
        PreventSleep = other.PreventSleep;
        LaunchAtStartup = other.LaunchAtStartup;
        MonitorIndex = other.MonitorIndex;
        MonitorDeviceName = other.MonitorDeviceName;
        HasShownHint = other.HasShownHint;
        Shortcuts = other.Shortcuts.Select(CopyShortcut).ToList();
        WidgetsInitialized = other.WidgetsInitialized;
        Widgets = other.Widgets.Select(WidgetConfig.Copy).ToList();
    }

    public static ShortcutConfig CopyShortcut(ShortcutConfig s) => new()
    {
        Id = s.Id,
        Name = s.Name,
        Target = s.Target,
        Kind = s.Kind,
        IconFile = s.IconFile
    };
}
