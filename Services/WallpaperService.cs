using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Screen = System.Windows.Forms.Screen;
using SystemInformation = System.Windows.Forms.SystemInformation;

namespace YeGoPanel.Services;

public static class WallpaperService
{
    private static BitmapSource? _bitmap;
    private static int _style;
    private static bool _tile;
    private static bool _loaded;
    private static bool _solid;

    public static void Invalidate() => _loaded = false;

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        _bitmap = null;
        _solid = false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            string? path = key?.GetValue("WallPaper") as string;
            if (!int.TryParse(key?.GetValue("WallpaperStyle")?.ToString(), out _style)) _style = 10;
            _tile = key?.GetValue("TileWallpaper")?.ToString() == "1";
            _solid = string.IsNullOrWhiteSpace(path);
            if (_solid || !File.Exists(path)) return;
            using var stream = File.OpenRead(path);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = stream;
            bmp.EndInit();
            bmp.Freeze();
            _bitmap = bmp;
        }
        catch (Exception ex)
        {
            CrashLogger.Log("读取桌面壁纸失败", ex);
        }
    }

    // Work in physical pixels until the final brush is applied to the WPF panel.
    internal static Rect Placement(Rect screen, int width, int height, int style)
    {
        if (style == 2) return screen;
        double sx = screen.Width / width, sy = screen.Height / height;
        double scale = style switch { 0 => 1, 6 => Math.Min(sx, sy), _ => Math.Max(sx, sy) };
        double w = width * scale, h = height * scale;
        return new Rect(screen.X + (screen.Width - w) / 2, screen.Y + (screen.Height - h) / 2, w, h);
    }

    public static Brush? GetBackdrop(Rect area)
    {
        Load();
        var c = System.Drawing.SystemColors.Desktop;
        var background = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        if (_bitmap == null) return _solid ? background : null;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(background, null, new Rect(area.Size));
            var bmp = _bitmap;
            void Draw(System.Drawing.Rectangle bounds)
            {
                var screen = new Rect(bounds.X - area.X, bounds.Y - area.Y, bounds.Width, bounds.Height);
                var visible = Rect.Intersect(screen, new Rect(area.Size));
                if (visible.IsEmpty) return;
                dc.PushClip(new RectangleGeometry(visible));
                if (_tile)
                {
                    var tiles = new ImageBrush(bmp)
                    {
                        TileMode = TileMode.Tile,
                        ViewportUnits = BrushMappingMode.Absolute,
                        Viewport = new Rect(-area.X, -area.Y, bmp.PixelWidth, bmp.PixelHeight)
                    };
                    dc.DrawRectangle(tiles, null, new Rect(area.Size));
                }
                else dc.DrawImage(bmp, Placement(screen, bmp.PixelWidth, bmp.PixelHeight, _style));
                dc.Pop();
            }
            if (_style == 22 || _tile) Draw(SystemInformation.VirtualScreen);
            else foreach (var screen in Screen.AllScreens) Draw(screen.Bounds);
        }

        var image = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(area.Width)),
            Math.Max(1, (int)Math.Ceiling(area.Height)), 96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        image.Freeze();
        var brush = new ImageBrush(image) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    }
}
