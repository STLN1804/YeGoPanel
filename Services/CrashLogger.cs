using System;
using System.IO;
using System.Text;

namespace YeGoPanel.Services;

public static class CrashLogger
{
    public static void Log(string message, Exception? ex = null)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogDir);
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";
            if (ex != null) line += Environment.NewLine + ex;
            File.AppendAllText(AppPaths.ErrorLogFile, line + Environment.NewLine + Environment.NewLine, Encoding.UTF8);
        }
        catch
        {
            // Never let logging crash the app.
        }
    }
}
