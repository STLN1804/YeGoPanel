using System;
using System.Linq;

namespace YeGoPanel.Models;

public sealed class StartupOptions
{
    public bool ForceLock { get; private set; }
    public bool OpenSettings { get; private set; }
    public bool ForceWindowed { get; private set; }
    public bool OpenClock { get; private set; }
    public ClockStyle? ForceStyle { get; private set; }
    public string? ForceTheme { get; private set; }

    public bool RequiresClock => OpenClock || OpenSettings || ForceLock || ForceWindowed ||
        ForceStyle.HasValue || !string.IsNullOrWhiteSpace(ForceTheme);

    public static StartupOptions Parse(string[] args)
    {
        var o = new StartupOptions();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i].Trim().ToLowerInvariant();
            switch (a)
            {
                case "--lock":
                    o.ForceLock = true;
                    break;
                case "--settings":
                    o.OpenSettings = true;
                    break;
                case "--windowed":
                    o.ForceWindowed = true;
                    break;
                case "--clock":
                case "--fullscreen":
                    o.OpenClock = true;
                    break;
                case "--mode":
                case "--style":
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        string v = args[++i].Trim().ToLowerInvariant();
                        if (v is "flip" or "翻页") o.ForceStyle = ClockStyle.Flip;
                        else if (v is "glass" or "liquid" or "液态") o.ForceStyle = ClockStyle.LiquidGlass;
                        else if (v is "standby" or "standby-clock" or "待机") o.ForceStyle = ClockStyle.Standby;
                    }
                    break;
                case "--theme":
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) o.ForceTheme = args[++i].Trim().ToLowerInvariant();
                    break;
            }
        }
        return o;
    }
}
