using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using YeGoPanel.Models;

namespace YeGoPanel.Services;

public static class ShortcutLauncher
{
    public static bool TryNormalizeWebUrl(string? raw, out string normalized, out string? error)
    {
        normalized = "";
        error = null;
        string text = (raw ?? "").Trim();
        if (text.Length == 0)
        {
            error = "请输入网址";
            return false;
        }
        if (!text.Contains("://", StringComparison.Ordinal))
            text = "https://" + text;

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(uri.Host))
        {
            error = "请输入有效的网址（以 http:// 或 https:// 开头）";
            return false;
        }
        normalized = uri.AbsoluteUri;
        return true;
    }

    public static bool Launch(ShortcutConfig config, out string? error)
    {
        error = null;
        try
        {
            if (config.Kind == ShortcutKind.Web)
            {
                if (!TryNormalizeWebUrl(config.Target, out string url, out string? urlError))
                {
                    error = urlError;
                    return false;
                }
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                return true;
            }

            string target = Environment.ExpandEnvironmentVariables(config.Target.Trim().Trim('"'));
            string resolved = ResolveExecutable(target);

            var psi = new ProcessStartInfo
            {
                FileName = resolved,
                UseShellExecute = true
            };
            if (File.Exists(resolved))
                psi.WorkingDirectory = Path.GetDirectoryName(resolved) ?? "";

            Process.Start(psi);
            return true;
        }
        catch (Win32Exception ex)
        {
            error = $"无法打开：{ex.Message}";
            return false;
        }
        catch (Exception ex)
        {
            error = $"无法打开：{ex.Message}";
            CrashLogger.Log($"启动快捷入口失败: {config.Name} -> {config.Target}", ex);
            return false;
        }
    }

    /// <summary>Resolves bare executable names and %variables% against the Windows search locations.</summary>
    public static string ResolveExecutable(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) return target;
        string expanded = Environment.ExpandEnvironmentVariables(target.Trim().Trim('"'));
        if (File.Exists(expanded) || Directory.Exists(expanded)) return expanded;
        if (Path.IsPathRooted(expanded) || expanded.Contains('\\') || expanded.Contains('/')) return expanded;

        string inSystem = Path.Combine(Environment.SystemDirectory, expanded);
        if (File.Exists(inSystem)) return inSystem;
        string inWindows = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), expanded);
        if (File.Exists(inWindows)) return inWindows;
        if (!Path.HasExtension(expanded))
        {
            string exe = expanded + ".exe";
            inSystem = Path.Combine(Environment.SystemDirectory, exe);
            if (File.Exists(inSystem)) return inSystem;
            inWindows = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), exe);
            if (File.Exists(inWindows)) return inWindows;
        }
        return expanded;
    }
}
