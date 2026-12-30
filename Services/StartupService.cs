using System;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace YeGoPanel.Services;

public static class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "YeGoPanel";

    public static bool SetEnabled(bool enabled, out string? error)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (key == null)
            {
                error = "无法打开开机启动注册表项";
                return false;
            }

            if (enabled)
            {
                key.SetValue(ValueName, BuildCommand(), RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            CrashLogger.Log("设置开机启动失败", ex);
            return false;
        }
    }

    private static string BuildCommand()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe))
            throw new InvalidOperationException("无法确定程序路径");

        if (string.Equals(Path.GetFileName(exe), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            string dll = Assembly.GetEntryAssembly()?.Location ?? "";
            return $"\"{exe}\" \"{dll}\" --startup";
        }
        return $"\"{exe}\" --startup";
    }
}
