using System;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using YeGoPanel.Models;
using YeGoPanel.Services;

namespace YeGoPanel;

public partial class App : Application
{
    private const string MutexName = @"Local\YeGoPanel.SingleInstance";
    private static readonly string PipeName = $"YeGoPanel-{System.Diagnostics.Process.GetCurrentProcess().SessionId}";
    private readonly CancellationTokenSource _stop = new();
    private Mutex? _instanceMutex;
    private bool _ownsMutex;
    private DesktopWidgetManager? _widgetManager;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            CrashLogger.Log("未处理的异常", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            CrashLogger.Log("未观察到的任务异常", args.Exception);
            args.SetObserved();
        };

        _instanceMutex = new Mutex(initiallyOwned: true, MutexName, out _ownsMutex);
        if (!_ownsMutex)
        {
            ActivateExistingInstance(e.Args);
            Shutdown();
            return;
        }

        var options = StartupOptions.Parse(e.Args);
        _widgetManager = new DesktopWidgetManager(useTrayIcon: true);
        _widgetManager.Start();
        if (options.RequiresClock || _widgetManager.Settings.LockOnStart)
            _widgetManager.OpenClock(options);
        _ = ListenAsync(_stop.Token);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _stop.Cancel();
        _widgetManager?.Cleanup();
        if (_ownsMutex) _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    private static void ActivateExistingInstance(string[] args)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(3000);
            JsonSerializer.Serialize(pipe, args);
        }
        catch (Exception ex) { CrashLogger.Log("唤醒时钟失败", ex); }
    }

    private async Task ListenAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(stop);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                var args = await JsonSerializer.DeserializeAsync<string[]>(server, cancellationToken: timeout.Token);
                if (args != null && !stop.IsCancellationRequested)
                    _widgetManager?.OpenClock(StartupOptions.Parse(args));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                CrashLogger.Log("接收启动指令失败", ex);
                if (!stop.IsCancellationRequested) await Task.Delay(500);
            }
        }
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        CrashLogger.Log("界面线程未处理异常", e.Exception);
        e.Handled = true;
    }
}
