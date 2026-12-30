using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using YeGoPanel.Models;

namespace YeGoPanel.Services;

public sealed class SettingsService
{
    public const int MaxWidgets = 12;
    public const int MaxWidgetButtons = 8;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _ioLock = new();

    public string DataDir => AppPaths.DataDir;
    public string SettingsFile => AppPaths.SettingsFile;

    public AppSettings Load()
    {
        if (!File.Exists(AppPaths.SettingsFile))
        {
            var fresh = CreateDefaults();
            TrySave(fresh, out _);
            return fresh;
        }

        try
        {
            string json = File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? throw new JsonException("设置为空");
            Normalize(loaded);
            return loaded;
        }
        catch (JsonException ex)
        {
            CrashLogger.Log("加载设置失败，已恢复默认设置", ex);
            try
            {
                string backup = Path.Combine(AppPaths.DataDir, $"settings.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                File.Copy(AppPaths.SettingsFile, backup, true);
            }
            catch
            {
                return CreateDefaults();
            }
            var defaults = CreateDefaults();
            TrySave(defaults, out _);
            return defaults;
        }
        catch (Exception ex)
        {
            CrashLogger.Log("无法读取设置，暂用默认配置", ex);
            return CreateDefaults();
        }
    }

    public bool TrySave(AppSettings settings, out string? error)
    {
        lock (_ioLock)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                string json = JsonSerializer.Serialize(settings, JsonOptions);
                string tmp = AppPaths.SettingsFile + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                File.Move(tmp, AppPaths.SettingsFile, true);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                CrashLogger.Log("保存设置失败", ex);
                return false;
            }
        }
    }

    private static void Normalize(AppSettings s)
    {
        s.SchemaVersion = 1;
        s.ThemeId = ThemeCatalog.Get(s.ThemeId).Id;
        if (!Enum.IsDefined(typeof(ClockStyle), s.ClockStyle)) s.ClockStyle = ClockStyle.Standby;
        if (s.MonitorIndex < 0) s.MonitorIndex = 0;
        if (string.IsNullOrWhiteSpace(s.MonitorDeviceName)) s.MonitorDeviceName = null;
        s.Shortcuts ??= new List<ShortcutConfig>();

        var cleaned = new List<ShortcutConfig>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in s.Shortcuts)
        {
            if (raw == null) continue;
            if (string.IsNullOrWhiteSpace(raw.Name) || string.IsNullOrWhiteSpace(raw.Target)) continue;
            if (string.IsNullOrWhiteSpace(raw.Id) || !seenIds.Add(raw.Id))
            {
                raw.Id = Guid.NewGuid().ToString("N");
                seenIds.Add(raw.Id);
            }
            if (!Enum.IsDefined(typeof(ShortcutKind), raw.Kind)) raw.Kind = ShortcutKind.Application;
            raw.Name = raw.Name.Trim();
            raw.Target = raw.Target.Trim();
            if (!ShortcutIconService.ValidFileName(raw.IconFile)) raw.IconFile = null;
            cleaned.Add(raw);
            if (cleaned.Count >= AppSettings.MaxShortcuts) break;
        }
        s.Shortcuts = cleaned;

        s.Widgets ??= new List<WidgetConfig>();
        if (!s.WidgetsInitialized)
        {
            s.Widgets = s.Widgets.Count == 0 ? BuildDefaultWidgets() : NormalizeWidgets(s.Widgets);
            s.WidgetsInitialized = true;
        }
        else
        {
            s.Widgets = NormalizeWidgets(s.Widgets);
        }
    }

    public static List<WidgetConfig> BuildDefaultWidgets()
    {
        return new List<WidgetConfig>
        {
            new()
            {
                Title = "快捷组件",
                Left = 60,
                Top = 60,
                Buttons = new List<WidgetButtonConfig>
                {
                    new() { Name = "资源管理器", Target = ResolveSystemExe("explorer.exe"), Kind = WidgetButtonKind.Application },
                    new() { Name = "浏览器", Target = "https://www.bing.com/", Kind = WidgetButtonKind.Web },
                    new() { Name = "记事本", Target = ResolveSystemExe("notepad.exe"), Kind = WidgetButtonKind.Application },
                    WidgetButtonConfig.Clock()
                }
            }
        };
    }

    public static List<WidgetButtonConfig> BuildNewWidgetButtons() => new()
    {
        new() { Name = "浏览器", Target = "https://www.bing.com/", Kind = WidgetButtonKind.Web },
        WidgetButtonConfig.Clock()
    };

    private static List<WidgetConfig> NormalizeWidgets(List<WidgetConfig> raw)
    {
        var result = new List<WidgetConfig>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in raw)
        {
            if (w == null || result.Count >= MaxWidgets) continue;
            if (string.IsNullOrWhiteSpace(w.Id) || !seenIds.Add(w.Id))
            {
                w.Id = Guid.NewGuid().ToString("N");
                seenIds.Add(w.Id);
            }
            w.Title = string.IsNullOrWhiteSpace(w.Title) ? "快捷组件" : w.Title.Trim();
            if (w.Title.Length > 20) w.Title = w.Title.Substring(0, 20);
            if (double.IsNaN(w.Left) || double.IsInfinity(w.Left)) w.Left = 60;
            if (double.IsNaN(w.Top) || double.IsInfinity(w.Top)) w.Top = 60;
            w.Buttons ??= new List<WidgetButtonConfig>();
            var buttons = new List<WidgetButtonConfig>();
            var buttonIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var b in w.Buttons)
            {
                if (b == null || buttons.Count >= MaxWidgetButtons) continue;
                if (!Enum.IsDefined(typeof(WidgetButtonKind), b.Kind)) b.Kind = WidgetButtonKind.Application;
                if (b.Kind == WidgetButtonKind.FullscreenClock) b.Name = "全屏时钟";
                else if (string.IsNullOrWhiteSpace(b.Name) || string.IsNullOrWhiteSpace(b.Target)) continue;
                if (string.IsNullOrWhiteSpace(b.Id) || !buttonIds.Add(b.Id))
                {
                    b.Id = Guid.NewGuid().ToString("N");
                    buttonIds.Add(b.Id);
                }
                b.Name = b.Name.Trim();
                if (b.Name.Length > 24) b.Name = b.Name.Substring(0, 24);
                b.Target = (b.Target ?? "").Trim();
                if (!ShortcutIconService.ValidFileName(b.IconFile)) b.IconFile = null;
                buttons.Add(b);
            }
            w.Buttons = buttons;
            result.Add(w);
        }
        return result;
    }

    public AppSettings CreateDefaults()
    {
        var defaults = new AppSettings();
        defaults.Shortcuts = BuildDefaultShortcuts();
        defaults.Widgets = BuildDefaultWidgets();
        defaults.WidgetsInitialized = true;
        return defaults;
    }

    public static List<ShortcutConfig> BuildDefaultShortcuts()
    {
        return new List<ShortcutConfig>
        {
            new() { Id = "explorer", Name = "文件资源管理器", Target = ResolveSystemExe("explorer.exe"), Kind = ShortcutKind.Application },
            new() { Id = "browser", Name = "浏览器", Target = "https://www.bing.com/", Kind = ShortcutKind.Web },
            new() { Id = "smartedu", Name = "智慧教育平台", Target = "https://basic.smartedu.cn/", Kind = ShortcutKind.Web },
            new() { Id = "paint", Name = "画图", Target = ResolveSystemExe("mspaint.exe"), Kind = ShortcutKind.Application },
            new() { Id = "notepad", Name = "记事本", Target = ResolveSystemExe("notepad.exe"), Kind = ShortcutKind.Application },
            new() { Id = "calc", Name = "计算器", Target = ResolveSystemExe("calc.exe"), Kind = ShortcutKind.Application }
        };
    }

    private static string ResolveSystemExe(string exeName)
    {
        string sys = Path.Combine(Environment.SystemDirectory, exeName);
        if (File.Exists(sys)) return sys;
        string win = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), exeName);
        if (File.Exists(win)) return win;
        return exeName;
    }
}
