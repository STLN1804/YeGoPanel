using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using YeGoPanel.Models;
using WinFormsScreen = System.Windows.Forms.Screen;

namespace YeGoPanel.Services;

public sealed class MonitorOption
{
    public int Index { get; init; }
    public string DeviceName { get; init; } = "";
    public string Label { get; init; } = "";
    public Rectangle Bounds { get; init; }
    public Rectangle WorkingArea { get; init; }
    public bool IsPrimary { get; init; }

    public override string ToString() => Label;
}

public static class MonitorService
{
    /// <summary>Returns all monitors ordered with the primary display first (index 0).</summary>
    public static List<MonitorOption> GetMonitors()
    {
        var screens = WinFormsScreen.AllScreens
            .OrderByDescending(s => s.Primary)
            .ToArray();

        var list = new List<MonitorOption>();
        for (int i = 0; i < screens.Length; i++)
        {
            var s = screens[i];
            string name = s.Primary ? "主显示器" : $"显示器 {i + 1}";
            list.Add(new MonitorOption
            {
                Index = i,
                DeviceName = s.DeviceName,
                Label = $"{name} · {s.Bounds.Width} × {s.Bounds.Height}",
                Bounds = s.Bounds,
                WorkingArea = s.WorkingArea,
                IsPrimary = s.Primary
            });
        }
        if (list.Count == 0)
        {
            var b = WinFormsScreen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
            list.Add(new MonitorOption
            {
                Index = 0,
                DeviceName = @"\\.\DISPLAY1",
                Label = $"主显示器 · {b.Width} × {b.Height}",
                Bounds = b,
                WorkingArea = new Rectangle(b.X, b.Y, b.Width, Math.Max(1, b.Height - 40)),
                IsPrimary = true
            });
        }
        return list;
    }

    public static MonitorOption Resolve(AppSettings settings)
    {
        var monitors = GetMonitors();
        if (!string.IsNullOrWhiteSpace(settings.MonitorDeviceName))
        {
            var byName = monitors.FirstOrDefault(m =>
                string.Equals(m.DeviceName, settings.MonitorDeviceName, StringComparison.OrdinalIgnoreCase));
            if (byName != null) return byName;
            // The saved display is not connected right now: fall back to the primary display.
            return monitors[0];
        }
        return monitors.FirstOrDefault(m => m.Index == settings.MonitorIndex) ?? monitors[0];
    }
}
