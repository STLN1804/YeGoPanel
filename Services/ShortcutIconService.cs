using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using YeGoPanel.Models;
using Color = System.Drawing.Color;
using Pen = System.Drawing.Pen;
using Rectangle = System.Drawing.Rectangle;

namespace YeGoPanel.Services;

/// <summary>Extracts crisp application icons and website favicons, caching them as PNG files.</summary>
public sealed class ShortcutIconService
{
    private const int OutputSize = 128;
    private static readonly TimeSpan MissLifetime = TimeSpan.FromDays(7);
    private static readonly SemaphoreSlim ShellGate = new(1, 1);

    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly Regex LinkTagRegex = new(@"<link\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RelIconRegex = new(@"\brel\s*=\s*[""']?[^""'>]*icon[^""'>]*[""']?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex HrefRegex = new(@"\bhref\s*=\s*(?:""([^""]+)""|'([^']+)'|([^\s>]+))", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public string IconsDir => AppPaths.IconsDir;

    private static HttpClient CreateHttpClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.All
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0 Safari/537.36");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "image/avif,image/webp,image/png,image/svg+xml,image/*,*/*;q=0.8");
        return client;
    }

    internal static bool ValidFileName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name == Path.GetFileName(name) &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

    public System.Windows.Media.ImageSource? LoadIcon(string? iconFile)
    {
        if (iconFile == null || !ValidFileName(iconFile)) return null;
        try
        {
            string path = Path.Combine(IconsDir, iconFile);
            if (!File.Exists(path)) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.DecodePixelWidth = 160;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch (Exception ex)
        {
            CrashLogger.Log($"读取图标缓存失败: {iconFile}", ex);
            return null;
        }
    }

    public async Task<string?> EnsureIconAsync(ShortcutConfig config)
    {
        try
        {
            if (config.IconFile != null && ValidFileName(config.IconFile))
            {
                string existing = Path.Combine(IconsDir, config.IconFile);
                if (File.Exists(existing)) return config.IconFile;
            }

            string? file = config.Kind == ShortcutKind.Web
                ? await EnsureWebIconAsync(config.Target).ConfigureAwait(false)
                : await EnsureAppIconAsync(config.Target).ConfigureAwait(false);
            return file;
        }
        catch (Exception ex)
        {
            CrashLogger.Log($"生成快捷入口图标失败: {config.Name} -> {config.Target}", ex);
            return null;
        }
    }

    private async Task<string?> EnsureAppIconAsync(string target)
    {
        string resolved = ShortcutLauncher.ResolveExecutable(target);
        string key = resolved.ToLowerInvariant();
        string hash = ShortHash(key);
        string fileName = $"app_{hash}.png";
        string outPath = Path.Combine(IconsDir, fileName);
        if (File.Exists(outPath)) return fileName;
        if (IsFreshMiss(fileName)) return null;

        // Shell image lists want an STA thread; run extraction off the UI thread.
        // The shell image list is shared process-wide and not safe to query from
        // several apartments at once, so extractions are serialized.
        await ShellGate.WaitAsync().ConfigureAwait(false);
        bool ok;
        try
        {
            ok = await RunStaAsync(() =>
            {
                try
                {
                    Directory.CreateDirectory(IconsDir);
                    using var bmp = ExtractShellBitmap(resolved);
                    if (bmp == null) return false;
                    SaveNormalizedPng(bmp, outPath);
                    return true;
                }
                catch (Exception ex)
                {
                    CrashLogger.Log($"提取应用图标失败: {resolved}", ex);
                    return false;
                }
            }).ConfigureAwait(false);
        }
        finally
        {
            ShellGate.Release();
        }

        if (ok)
        {
            ClearMiss(fileName);
            return fileName;
        }
        WriteMiss(fileName);
        return null;
    }

    private async Task<string?> EnsureWebIconAsync(string rawUrl)
    {
        if (!ShortcutLauncher.TryNormalizeWebUrl(rawUrl, out string url, out _)) return null;
        Uri uri = new(url);
        string hostKey = uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
        string fileName = $"web_{ShortHash(hostKey)}.png";
        string outPath = Path.Combine(IconsDir, fileName);
        if (File.Exists(outPath)) return fileName;
        if (IsFreshMiss(fileName)) return null;

        string origin = uri.GetLeftPart(UriPartial.Authority);
        var candidates = new List<string> { origin + "/favicon.ico" };
        byte[]? htmlBytes = await TryDownloadAsync(origin + "/", 700_000).ConfigureAwait(false);
        if (htmlBytes != null)
        {
            string html = Encoding.UTF8.GetString(htmlBytes);
            foreach (Match tag in LinkTagRegex.Matches(html))
            {
                string t = tag.Value;
                if (!RelIconRegex.IsMatch(t)) continue;
                var hm = HrefRegex.Match(t);
                if (!hm.Success) continue;
                string href = hm.Groups[1].Success ? hm.Groups[1].Value : hm.Groups[2].Success ? hm.Groups[2].Value : hm.Groups[3].Value;
                href = WebUtility.HtmlDecode(href).Trim();
                if (href.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
                if (Uri.TryCreate(new Uri(origin + "/"), href, out var iconUri) &&
                    (iconUri.Scheme == Uri.UriSchemeHttp || iconUri.Scheme == Uri.UriSchemeHttps))
                {
                    string abs = iconUri.AbsoluteUri;
                    if (!candidates.Contains(abs)) candidates.Insert(0, abs);
                }
            }
        }

        Bitmap? bitmap = null;
        foreach (string candidate in candidates.Distinct().Take(8))
        {
            byte[]? data = await TryDownloadAsync(candidate, 1_500_000).ConfigureAwait(false);
            if (data == null) continue;
            bitmap = await Task.Run(() => DecodeImage(data)).ConfigureAwait(false);
            if (bitmap != null) break;
        }

        if (bitmap == null)
        {
            WriteMiss(fileName);
            return null;
        }

        using (bitmap)
        {
            try
            {
                Directory.CreateDirectory(IconsDir);
                SaveNormalizedPng(bitmap, outPath);
                ClearMiss(fileName);
                return fileName;
            }
            catch (Exception ex)
            {
                CrashLogger.Log($"保存网页图标失败: {url}", ex);
                return null;
            }
        }
    }

    private static async Task<byte[]?> TryDownloadAsync(string url, int maxBytes)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            if (resp.Content.Headers.ContentLength is long len && len > maxBytes) return null;
            await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
            using var ms = new MemoryStream();
            byte[] buffer = new byte[16384];
            int read;
            while ((read = await stream.ReadAsync(buffer, cts.Token).ConfigureAwait(false)) > 0)
            {
                ms.Write(buffer, 0, read);
                if (ms.Length > maxBytes) return null;
            }
            return ms.Length > 0 ? ms.ToArray() : null;
        }
        catch
        {
            return null;
        }
    }

    private static Bitmap? DecodeImage(byte[] data)
    {
        try
        {
            using var ms = new MemoryStream(data);
            using var img = Image.FromStream(ms, useEmbeddedColorManagement: false, validateImageData: true);
            return new Bitmap(img);
        }
        catch
        {
            // Not a GDI+ supported raster (maybe an ICO).
        }
        try
        {
            using var ms = new MemoryStream(data);
            using var icon = new Icon(ms, 64, 64);
            using var bmp = icon.ToBitmap();
            return new Bitmap(bmp);
        }
        catch
        {
            return null;
        }
    }

    private static Bitmap? ExtractShellBitmap(string path)
    {
        IntPtr hIcon = IntPtr.Zero;
        bool destroy = false;

        try
        {
            var shfi = new NativeMethods.SHFILEINFO();
            uint size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.SHFILEINFO>();
            NativeMethods.SHGetFileInfo(path, 0, ref shfi, size, NativeMethods.SHGFI_SYSICONINDEX);
            if (shfi.iIcon != 0)
            {
                IntPtr imageListPtr = IntPtr.Zero;
                try
                {
                    Guid iid = new("46EB5926-582E-4017-9FDF-E8998DAA0950");
                    if (NativeMethods.SHGetImageList(NativeMethods.SHIL_JUMBO, ref iid, out imageListPtr) == 0 && imageListPtr != IntPtr.Zero)
                    {
                        if (System.Runtime.InteropServices.Marshal.GetObjectForIUnknown(imageListPtr) is NativeMethods.IImageList imageList &&
                            imageList.GetIcon(shfi.iIcon, NativeMethods.ILD_TRANSPARENT, out hIcon) == 0 && hIcon != IntPtr.Zero)
                            destroy = true;
                    }
                }
                catch (Exception ex)
                {
                    // Fall through to the standard 32px shell icon below.
                    CrashLogger.Log($"读取系统图像列表失败，使用小图标: {path}", ex);
                    hIcon = IntPtr.Zero;
                    destroy = false;
                }
                finally
                {
                    if (imageListPtr != IntPtr.Zero)
                        System.Runtime.InteropServices.Marshal.Release(imageListPtr);
                }
            }

            if (hIcon == IntPtr.Zero)
            {
                shfi = new NativeMethods.SHFILEINFO();
                IntPtr res = NativeMethods.SHGetFileInfo(path, 0, ref shfi, size, NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);
                if (res != IntPtr.Zero && shfi.hIcon != IntPtr.Zero)
                {
                    hIcon = shfi.hIcon;
                    destroy = true;
                }
            }

            if (hIcon != IntPtr.Zero)
            {
                using var icon = Icon.FromHandle(hIcon);
                using var bmp = icon.ToBitmap();
                return new Bitmap(bmp);
            }
        }
        catch (Exception ex)
        {
            CrashLogger.Log($"Shell 图标提取失败，尝试兼容模式: {path}", ex);
        }
        finally
        {
            if (destroy && hIcon != IntPtr.Zero) NativeMethods.DestroyIcon(hIcon);
        }

        try
        {
            string resolved = ShortcutLauncher.ResolveExecutable(path);
            if (File.Exists(resolved))
            {
                using var icon = Icon.ExtractAssociatedIcon(resolved);
                if (icon != null)
                {
                    using var bmp = icon.ToBitmap();
                    return new Bitmap(bmp);
                }
            }
        }
        catch
        {
            // give up; the UI falls back to a monogram tile
        }
        return null;
    }

    private static void SaveNormalizedPng(Bitmap source, string outPath)
    {
        using var dest = new Bitmap(OutputSize, OutputSize, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dest))
        {
            g.Clear(Color.Transparent);
            g.CompositingMode = CompositingMode.SourceOver;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float scale = Math.Min((float)OutputSize / source.Width, (float)OutputSize / source.Height);
            int w = Math.Max(1, (int)Math.Round(source.Width * scale));
            int h = Math.Max(1, (int)Math.Round(source.Height * scale));
            int x = (OutputSize - w) / 2;
            int y = (OutputSize - h) / 2;
            using var attrs = new ImageAttributes();
            attrs.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(source, new Rectangle(x, y, w, h), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attrs);
        }
        string temp = outPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            dest.Save(temp, ImageFormat.Png);
            File.Move(temp, outPath, true);
        }
        finally { File.Delete(temp); }
    }

    private static string ShortHash(string text)
    {
        byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes, 0, 8).ToLowerInvariant();
    }

    private static bool IsFreshMiss(string fileName)
    {
        try
        {
            string miss = Path.Combine(AppPaths.IconsDir, fileName + ".miss");
            return File.Exists(miss) && DateTime.UtcNow - File.GetLastWriteTimeUtc(miss) < MissLifetime;
        }
        catch { return false; }
    }

    private static void WriteMiss(string fileName)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.IconsDir);
            File.WriteAllText(Path.Combine(AppPaths.IconsDir, fileName + ".miss"), DateTime.UtcNow.ToString("O"));
        }
        catch { /* ignore */ }
    }

    private static void ClearMiss(string fileName)
    {
        try { File.Delete(Path.Combine(AppPaths.IconsDir, fileName + ".miss")); }
        catch { /* ignore */ }
    }

    private static Task<T> RunStaAsync<T>(Func<T> func)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.SetResult(func()); }
            catch (Exception ex) { tcs.SetException(ex); }
        })
        {
            IsBackground = true,
            Name = "YeGoPanel-IconWorker"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }
}
