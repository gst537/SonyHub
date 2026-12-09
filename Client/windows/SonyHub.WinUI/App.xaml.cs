using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using SonyHub.Logic;
using SonyHub.WinUI.Interop;
using SonyHub.WinUI.Services;
using SonyHub.WinUI.Views;
using System.Threading;

namespace SonyHub.WinUI;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private MainWindow? _mainWindow;
    private NativeSonyHubBridge? _bridge;
    private BluetoothDeviceWatcherService? _btWatcher;
    private ConnectionToastService? _toast;

    public HeadphonesViewModel? ViewModel { get; private set; }

    public App()
    {
        UnhandledException += (_, e) =>
        {
            LogCrash("WinUI UnhandledException", e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            LogCrash("AppDomain UnhandledException", e.ExceptionObject as Exception);
        };
        // The palette is chosen once per launch: RequestedTheme can only be set before the app's resources load.
        var palette = ThemeService.Choose(new JsonSettingsStore().Load());
        RequestedTheme = palette.IsLight ? ApplicationTheme.Light : ApplicationTheme.Dark;
        InitializeComponent();
        ThemeService.Apply(this, palette);
    }

    private static void LogCrash(string kind, Exception? ex)
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SonyHub");
            Directory.CreateDirectory(dir);
            string text = $"[{DateTimeOffset.Now:O}] {kind}\n{ex}\n";
            File.WriteAllText(Path.Combine(dir, "crash.log"), text);
        }
        catch { }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // A throw out of OnLaunched becomes a native fail-fast with no managed trace, so record it first.
        try { LaunchCore(); }
        catch (Exception ex) { LogCrash("OnLaunched", ex); throw; }
    }

    private void LaunchCore()
    {
        _singleInstanceMutex = new Mutex(true, @"Global\SonyHub_WinUI_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            Environment.Exit(0);
            return;
        }

        string[] cliArgs = Environment.GetCommandLineArgs();
        bool useMock = cliArgs.Any(a => string.Equals(a, "--mock", StringComparison.OrdinalIgnoreCase));
        bool startMinimized = cliArgs.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        var dispatcher = new WinUiDispatcher(DispatcherQueue.GetForCurrentThread());
        var settingsStore = new JsonSettingsStore();
        _bridge = new NativeSonyHubBridge(useMock);

        ViewModel = new HeadphonesViewModel(_bridge, dispatcher, settingsStore, isMockMode: useMock);

        _toast = new ConnectionToastService(ViewModel);
        _mainWindow = new MainWindow(ViewModel, _bridge, ExitApp);
        if (startMinimized)
        {
            _mainWindow.HideToTray();
        }
        else
        {
            _mainWindow.Activate();
        }

        if (!useMock)
        {
            _btWatcher = new BluetoothDeviceWatcherService(ViewModel, dispatcher);
            _btWatcher.Start();
        }

        // Silent auto-connect ~300 ms after launch (mirrors HeadphonesModel.swift).
        Task.Delay(300).ContinueWith(_ => dispatcher.Post(() => ViewModel.ConnectPreferred()));

        // Started on the UI thread, so the result comes back on it too. No-op for 0.0.0 dev builds.
        _ = ViewModel.CheckForUpdateAsync(typeof(App).Assembly.GetName().Version ?? new Version(0, 0), Http.GetStringAsync);
    }

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5), DefaultRequestHeaders = { { "User-Agent", "SonyHub-update-check" } } };

    private void ExitApp()
    {
        _btWatcher?.Dispose();
        _toast?.Dispose();
        ViewModel?.Dispose();
        _mainWindow?.PrepareForExit();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Exit();
    }
}
