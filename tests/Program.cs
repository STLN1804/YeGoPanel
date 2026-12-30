using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YeGoPanel;
using YeGoPanel.Controls;
using YeGoPanel.Models;
using YeGoPanel.Services;
using YeGoPanel.Views;

internal static class Program
{
    private static int passed;
    private static void Check(bool success, string name)
    {
        if (!success) throw new Exception(name);
        Console.WriteLine($"PASS {++passed}  {name}");
    }

    [STAThread]
    public static void Main(string[] args)
    {
        var path = Path.Combine(Path.GetTempPath(), "YeGoPanel.Tests-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("YEGOPANEL_DATA_DIR", path);
        var app = new App();
        app.InitializeComponent();
        try
        {
            foreach (var flag in new[] { "--lock", "--settings", "--windowed", "--clock", "--fullscreen" })
                Check(StartupOptions.Parse(new[] { flag }).RequiresClock, flag);
            Check(!StartupOptions.Parse(new[] { "--startup" }).RequiresClock, "tray startup");
            Check(StartupOptions.Parse(new[] { "--style", "--settings" }).OpenSettings, "missing option value");
            Check(StartupOptions.Parse(new[] { "--style", "glass" }).ForceStyle == ClockStyle.LiquidGlass, "glass");
            Check(ShortcutLauncher.TryNormalizeWebUrl("example.com", out var url, out _) &&
                  url == "https://example.com/", "URL");
            Check(!ShortcutLauncher.TryNormalizeWebUrl("file:///C:/test", out _, out _), "reject file URL");
            Check(!ShortcutIconService.ValidFileName(@"..\icon.png") && ShortcutIconService.ValidFileName("icon.png"), "cache");
            Check(LunarFormatter.Format(new DateTime(2026, 2, 17)) == "农历正月初一", "lunar date");
            var rect = new Rect(-1920, 0, 1920, 1080);
            Check(WallpaperService.Placement(rect, 2560, 1440, 10) == rect, "fractional scale and negative screen");
            Check(WallpaperService.Placement(rect, 1000, 1000, 6) == new Rect(-1500, 0, 1080, 1080), "fit");
            Check(WallpaperService.Placement(rect, 1000, 1000, 10) == new Rect(-1920, -420, 1920, 1920), "fill");
            Check(WallpaperService.Placement(rect, 640, 480, 2) == rect, "stretch");
            Check(WallpaperService.Placement(rect, 640, 480, 0) == new Rect(-1280, 300, 640, 480), "center");

            var service = new SettingsService();
            var settings = service.Load();
            Check(settings.Widgets.Count == 1 && settings.Widgets[0].Buttons.Count == 4, "defaults");
            settings.Widgets.Clear();
            Check(service.TrySave(settings, out _) && service.Load().Widgets.Count == 0, "intentional empty desktop");
            File.WriteAllText(service.SettingsFile, """{"Widgets":[{"Id":"x"},{"Id":"x"}],"ThemeId":"invalid","ClockStyle":42}""");
            var loaded = service.Load();
            Check(loaded.Widgets.Count == 2 && loaded.Widgets[0].Id != loaded.Widgets[1].Id, "existing widgets and duplicate IDs");
            Check(loaded.ClockStyle == ClockStyle.Standby && loaded.ThemeId == "aurora", "invalid style");
            File.WriteAllText(service.SettingsFile, "{");
            Check(service.Load().Widgets.Count == 1 && Directory.EnumerateFiles(path, "settings.corrupt*").Any(), "corrupt file backup");
            var glass = new LiquidGlassClockView();
            glass.ApplyPalette(ThemeCatalog.All[1]);
            glass.Update(new DateTime(2026, 1, 1, 0, 0, 1), new AppSettings { Use24Hour = false, ShowSeconds = false }, false);
            Check(((TextBlock)glass.FindName("HourText")).Text == "12" &&
                ((LiquidGlassPanel)glass.FindName("SecondCard")).Visibility == Visibility.Collapsed, "12h midnight");
            var flip = new FlipClockView();
            flip.ApplyPalette(ThemeCatalog.All[0]);
            flip.Update(DateTime.Now, settings, false);
            var standby = new StandbyClockView();
            standby.ApplyPalette(ThemeCatalog.All[0]);
            standby.Update(DateTime.Now, settings);
            Check(new LiquidGlassEffect().SheenStrength == 1, "shader resource");

            if (args.Contains("--windows")) WindowsTest(service);
            Console.WriteLine($"{passed} checks passed");
        }
        finally
        {
            app.Shutdown();
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static RenderTargetBitmap Capture(FrameworkElement element, string name)
    {
        var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        if (Environment.GetEnvironmentVariable("YEGOPANEL_TEST_OUTPUT") is string output)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(output, name + ".png"));
            encoder.Save(stream);
        }
        return bitmap;
    }

    private static void WindowsTest(SettingsService service)
    {
        var panel = new LiquidGlassPanel { Margin = new Thickness(30), CornerRadius = new CornerRadius(32) };
        var backdrop = new Border { Background = new LinearGradientBrush(Colors.Crimson, Colors.DeepSkyBlue, 0) };
        panel.BackdropSource = backdrop;
        var grid = new Grid();
        grid.Children.Add(backdrop);
        grid.Children.Add(panel);
        var window = new Window { Width = 480, Height = 200, Content = grid, WindowStyle = WindowStyle.None, ShowActivated = false };
        window.Show();
        Pump(200);
        var sample = Capture(grid, "sample");
        var pixel = new byte[4];
        sample.CopyPixels(new Int32Rect(100, 100, 1, 1), pixel, 4, 0);
        Check(pixel[2] > pixel[0] && pixel[0] > 0, "glass samples left of gradient");
        sample.CopyPixels(new Int32Rect(380, 100, 1, 1), pixel, 4, 0);
        Check(pixel[0] > pixel[2] && pixel[2] > 0, "glass samples right of gradient");
        window.Close();
        var settings = service.CreateDefaults();
        settings.Shortcuts.Clear();
        settings.Widgets[0].Buttons.Clear();
        settings.Widgets[0].Buttons.Add(WidgetButtonConfig.Clock());
        settings.PreventSleep = false;
        settings.HasShownHint = true;
        service.TrySave(settings, out _);
        var manager = new DesktopWidgetManager(false);
        manager.Start();
        Pump(950);
        var widget = manager.OpenWidgets.Single();
        Check(widget.IsVisible && widget.ActualWidth > 200, "widget load");
        manager.OpenClock(StartupOptions.Parse(new[] { "--windowed", "--style", "glass" }));
        Pump(1200);
        var clock = manager.ClockWindow!;
        Capture((FrameworkElement)clock.Content, "clock");
        Check(clock.IsVisible && !clock.IsFullscreen, "windowed clock");
        var timer = (DispatcherTimer)typeof(MainWindow).GetField("_clockTimer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(clock)!;
        clock.Close();
        Pump(100);
        Check(!timer.IsEnabled && !clock.IsVisible, "hide clock");
        manager.OpenClock(StartupOptions.Parse(new[] { "--windowed", "--settings" }));
        Pump(300);
        Check(timer.IsEnabled && ((UIElement)clock.FindName("SettingsLayer")).IsVisible, "reopen settings");
        clock.RequestCloseSettings();
        manager.OpenClock(StartupOptions.Parse(new[] { "--lock" }));
        Pump(150);
        clock.MinimizeClock();
        Pump(150);
        Check(!timer.IsEnabled, "minimize");
        clock.RestoreFromMinimized();
        Pump(200);
        Check(timer.IsEnabled && clock.IsFullscreen, "resume while locked");
        manager.CycleTheme();
        manager.RemoveWidget(widget.Config.Id);
        Check(manager.OpenWidgets.Count == 0 && service.Load().Widgets.Count == 0, "remove widget");
        manager.Cleanup();
        Pump(100);
    }
}
