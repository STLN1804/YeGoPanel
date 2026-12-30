using System;
using System.IO;

namespace YeGoPanel.Services;

public static class AppPaths
{
    private static readonly string? OverrideDir = Environment.GetEnvironmentVariable("YEGOPANEL_DATA_DIR");

    public static string DataDir => string.IsNullOrWhiteSpace(OverrideDir)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YeGoPanel")
        : OverrideDir!;

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string IconsDir => Path.Combine(DataDir, "icons");
    public static string LogDir => Path.Combine(DataDir, "log");
    public static string ErrorLogFile => Path.Combine(LogDir, "error.log");
}
