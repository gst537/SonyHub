using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SonyHub.Logic;
using SonyHub.WinUI.Services;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.UI;
using WinRT.Interop;

namespace SonyHub.WinUI.Views;

public sealed partial class TrayFlyoutWindow : Window
{
    private readonly HeadphonesViewModel _vm;
    private readonly Action _openConsole;
    private readonly Action _quit;
    private readonly AppWindow _appWindow;
    private bool _syncing;
    private string _lastFlyoutImagePath = "";

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public TrayFlyoutWindow(HeadphonesViewModel vm, Action openConsole, Action quit)
    {
        _vm = vm;
        _openConsole = openConsole;
        _quit = quit;
        _syncing = true;
        InitializeComponent();
        _syncing = false;
        RootBorder.RequestedTheme = ThemeService.ElementTheme;
        // Keyboard users can dismiss the flyout without reaching for the mouse.
        RootBorder.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Escape) HideFlyout(); };

        IntPtr hwnd = WindowNative.GetWindowHandle(this);
        WindowId winId = Win32Interop.GetWindowIdFromWindow(hwnd);
        _appWindow = AppWindow.GetFromWindowId(winId);
        _appWindow.IsShownInSwitchers = false;

        if (_appWindow.Presenter is OverlappedPresenter presenter)
        {
            // Keep the system frame: without it Windows draws a bright unthemed edge. DWM rounds it and hides its outline below.
            presenter.SetBorderAndTitleBar(true, false);
            presenter.IsAlwaysOnTop = true;
            presenter.IsResizable = false;
            presenter.IsMinimizable = false;
            presenter.IsMaximizable = false;
        }

        try
        {
            int dark = ThemeService.Current.IsLight ? 0 : 1; // DWMWA_USE_IMMERSIVE_DARK_MODE
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            int round = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
            int noBorder = unchecked((int)0xFFFFFFFE); // DWMWA_BORDER_COLOR = DWMWA_COLOR_NONE: rounded corners, no outline
            DwmSetWindowAttribute(hwnd, 34, ref noBorder, sizeof(int));
        }
        catch { }

        Activated += OnWindowActivated;
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        SyncFromViewModel();
    }

    public void ToggleNearTray()
    {
        if (Visible)
        {
            _appWindow.Hide();
            return;
        }

        SyncFromViewModel();
        PositionNearTaskbar();
        Activate();
        // Otherwise the first button opens with a heavy focus ring; Tab still moves into the controls from here.
        FocusRoot.Focus(FocusState.Programmatic);
    }

    public void HideFlyout()
    {
        if (Visible) _appWindow.Hide();
    }

    private void PositionNearTaskbar()
    {
        var display = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary);
        RectInt32 work = display.WorkArea;
        // From the window handle, so it is known even before the first layout.
        double scale = GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;
        if (scale <= 0) scale = 1;

        // Size to the content (which cards show depends on the headphones).
        RootBorder.Measure(new Windows.Foundation.Size(FlyoutPlacement.Width, double.PositiveInfinity));
        double content = RootBorder.DesiredSize.Height > 0 ? RootBorder.DesiredSize.Height : (_vm.Connected ? 500 : 220);

        var (width, height) = FlyoutPlacement.ClientSize(scale, content, work.Height);
        // The client area, not the outer window: a frame would otherwise cut the footer buttons off.
        _appWindow.ResizeClient(new SizeInt32(width, height));
        var (x, y) = FlyoutPlacement.Position(work.X, work.Y, work.Width, work.Height, _appWindow.Size.Width, _appWindow.Size.Height, scale);
        _appWindow.Move(new PointInt32(x, y));
    }

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            _appWindow.Hide();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        DispatcherQueue.TryEnqueue(SyncFromViewModel);
    }

    private void SyncFromViewModel()
    {
        _syncing = true;
        try
        {
            ConnectedPanel.Visibility = _vm.Connected ? Visibility.Visible : Visibility.Collapsed;
            DisconnectedPanel.Visibility = _vm.Connected ? Visibility.Collapsed : Visibility.Visible;

            FlyoutErrorText.Text = _vm.ErrorMessage ?? "";
            FlyoutErrorText.Visibility = string.IsNullOrEmpty(_vm.ErrorMessage) ? Visibility.Collapsed : Visibility.Visible;
            FlyoutConnectBtn.Content = _vm.Connecting ? "Connecting..." : "Connect Headphones";
            FlyoutConnectBtn.IsEnabled = !_vm.Connecting;

            if (!_vm.Connected) return;

            FlyoutDeviceNameText.Text = string.IsNullOrEmpty(_vm.DeviceName) ? "Sony Headphones" : _vm.DeviceName;
            string imgPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Colorways", _vm.DeviceAssetFileName);
            if (!string.Equals(imgPath, _lastFlyoutImagePath, StringComparison.OrdinalIgnoreCase) && File.Exists(imgPath))
            {
                _lastFlyoutImagePath = imgPath;
                FlyoutDeviceImage.Source = new BitmapImage(new Uri(imgPath));
            }

            if (_vm.HasDualBattery)
            {
                string left = _vm.BatteryLeft >= 0 ? $"L {_vm.BatteryLeft}%" : "L --";
                string right = _vm.BatteryRight >= 0 ? $"R {_vm.BatteryRight}%" : "R --";
                string c = _vm.BatteryCase >= 0 ? $" · Case {_vm.BatteryCase}%" : "";
                FlyoutBatteryText.Text = $"{left} · {right}{c}";
            }
            else
            {
                FlyoutBatteryText.Text = _vm.BatteryLevel >= 0
                    ? (_vm.BatteryCharging ? $"{_vm.BatteryLevel}% · Charging" : $"{_vm.BatteryLevel}%")
                    : "--%";
            }

            FlyoutCodecText.Text = _vm.Codec;
            FlyoutCodecChip.Visibility = string.IsNullOrEmpty(_vm.Codec) ? Visibility.Collapsed : Visibility.Visible;

            ApplySegmentStyle(FlyoutNcBtn, _vm.Mode == AmbientMode.NoiseCanceling);
            ApplySegmentStyle(FlyoutAsmBtn, _vm.Mode == AmbientMode.AmbientSound);
            ApplySegmentStyle(FlyoutOffBtn, _vm.Mode == AmbientMode.Off);

            FlyoutLevelPanel.Visibility = _vm.Mode == AmbientMode.AmbientSound ? Visibility.Visible : Visibility.Collapsed;
            FlyoutLevelSlider.Maximum = _vm.MaxAmbientLevel;
            FlyoutLevelSlider.Value = Math.Clamp(_vm.AmbientLevel, 1, _vm.MaxAmbientLevel);
            FlyoutLevelValueText.Text = $"{_vm.AmbientLevel}";

            FlyoutVoiceToggle.Visibility = (_vm.Mode == AmbientMode.AmbientSound && _vm.FocusOnVoiceAvailable)
                ? Visibility.Visible
                : Visibility.Collapsed;
            FlyoutVoiceToggle.IsOn = _vm.FocusOnVoice;

            FlyoutListeningRow.Visibility = _vm.SupportsListeningMode ? Visibility.Visible : Visibility.Collapsed;
            if (_vm.SupportsListeningMode)
            {
                FlyoutListeningCombo.ItemsSource = _vm.AvailableListeningModes.Select(m => m switch
                {
                    ListeningMode.BackgroundMusic => "Background Music",
                    ListeningMode.Cinema => "Cinema",
                    _ => "Standard",
                }).ToList();
                int idx = _vm.AvailableListeningModes.ToList().IndexOf(_vm.ListeningMode);
                FlyoutListeningCombo.SelectedIndex = Math.Max(idx, 0);
            }

            bool showEq = _vm.SupportsEqualizer && !_vm.IsEqualizerLockedByListeningMode;
            FlyoutEqRow.Visibility = showEq ? Visibility.Visible : Visibility.Collapsed;
            if (showEq)
            {
                FlyoutEqCombo.ItemsSource = EqPresetCatalog.HardwarePresets.Select(p => p.Label).ToList();
                int eqIdx = Array.FindIndex(EqPresetCatalog.HardwarePresets, p => p.PresetByte == _vm.EqPreset);
                FlyoutEqCombo.SelectedIndex = Math.Max(eqIdx, 0);
            }
            FlyoutModeEqCard.Visibility = (_vm.SupportsListeningMode || showEq) ? Visibility.Visible : Visibility.Collapsed;

            if (_vm.ThisPcDevice is not null && _vm.HasPlaybackPinState)
            {
                FlyoutPinButton.Visibility = Visibility.Visible;
                FlyoutPinButton.Content = _vm.IsPlaybackPinnedToThisPc
                    ? "Playback Pinned to This PC (Unpin)"
                    : "Switch & Pin Playback to This PC";
            }
            else
            {
                FlyoutPinButton.Visibility = Visibility.Collapsed;
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private static void ApplySegmentStyle(Button btn, bool active)
    {
        string key = active ? "ActiveSegmentButtonStyle" : "SegmentButtonStyle";
        if (Application.Current.Resources.TryGetValue(key, out object? res) && res is Style style && !ReferenceEquals(btn.Style, style))
        {
            btn.Style = style;
        }
    }

    private void OnNcClick(object sender, RoutedEventArgs e) => _vm.SetMode(AmbientMode.NoiseCanceling);
    private void OnAsmClick(object sender, RoutedEventArgs e) => _vm.SetMode(AmbientMode.AmbientSound);
    private void OnOffClick(object sender, RoutedEventArgs e) => _vm.SetMode(AmbientMode.Off);

    private void OnLevelChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_syncing) return;
        _vm.SetAmbientLevel((int)Math.Round(e.NewValue));
    }

    private void OnVoiceToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _vm.SetFocusOnVoice(FlyoutVoiceToggle.IsOn);
    }

    private void OnListeningChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || FlyoutListeningCombo.SelectedIndex < 0) return;
        var modes = _vm.AvailableListeningModes;
        if (FlyoutListeningCombo.SelectedIndex < modes.Count)
        {
            _vm.SetListeningMode(modes[FlyoutListeningCombo.SelectedIndex]);
        }
    }

    private void OnEqChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || FlyoutEqCombo.SelectedIndex < 0) return;
        if (FlyoutEqCombo.SelectedIndex < EqPresetCatalog.HardwarePresets.Length)
        {
            _vm.SetEqPreset(EqPresetCatalog.HardwarePresets[FlyoutEqCombo.SelectedIndex].PresetByte);
        }
    }

    private void OnPinClick(object sender, RoutedEventArgs e)
    {
        if (_vm.IsPlaybackPinnedToThisPc) _vm.SetPlaybackPinned(false);
        else _vm.PinPlaybackToThisPc();
    }

    private void OnConnectClick(object sender, RoutedEventArgs e) => _vm.ConnectPreferred();

    private void OnOpenConsoleClick(object sender, RoutedEventArgs e)
    {
        HideFlyout();
        _openConsole();
    }

    private void OnQuitClick(object sender, RoutedEventArgs e)
    {
        HideFlyout();
        _quit();
    }
}
