using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Ellipse = Microsoft.UI.Xaml.Shapes.Ellipse;
using SonyHub.Logic;
using SonyHub.WinUI.Services;
using System.ComponentModel;
using System.Windows.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.UI;
using WinRT.Interop;

namespace SonyHub.WinUI.Views;

public sealed partial class MainWindow : Window
{
    private readonly HeadphonesViewModel _vm;
    private readonly ISonyHubBridge _bridge;
    private readonly Action _exitApp;
    private readonly AppWindow _appWindow;
    private readonly GlobalHotkeyService _hotkeyService;
    private readonly TrayFlyoutWindow _flyoutWindow;
    private readonly JsonSettingsStore _settingsStore = new();

    private bool _allowExit;
    private bool _syncing;
    private bool _syncScheduled;
    private int _builtBandCount = -1;
    private bool _builtTenBand;
    private string _lastColorwayKey = "";
    private string _lastHeroImagePath = "";
    private int _lastProfileCount = -1;
    private string _lastMultipointKey = "";
    private readonly List<Slider> _bandSliders = new();
    private readonly List<TextBlock> _bandValueTexts = new();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern short GetKeyState(int vKey);

    public ICommand ToggleFlyoutCommand { get; }

    public MainWindow(HeadphonesViewModel vm, ISonyHubBridge bridge, Action exitApp)
    {
        _vm = vm;
        _bridge = bridge;
        _exitApp = exitApp;

        ToggleFlyoutCommand = new RelayCommand(() =>
        {
            // Shift+click on the tray icon is a quick noise-control cycle; plain click opens the flyout.
            if (GetKeyState(0x10) < 0 && _vm.Connected) _vm.CycleAmbientMode();
            else _flyoutWindow?.ToggleNearTray();
        });
        _syncing = true;
        InitializeComponent();
        _syncing = false;

        RootGrid.RequestedTheme = ThemeService.ElementTheme;
        ApplyMaterial();
        RootGrid.SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);

        IntPtr hwnd = WindowNative.GetWindowHandle(this);
        WindowId winId = Win32Interop.GetWindowIdFromWindow(hwnd);
        _appWindow = AppWindow.GetFromWindowId(winId);
        _appWindow.Resize(new SizeInt32(940, 720));
        _appWindow.Closing += OnAppWindowClosing;

        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "SonyHub.ico");
        if (File.Exists(iconPath))
        {
            _appWindow.SetIcon(iconPath);
            try
            {
                AppTrayIcon.UpdateIcon(new System.Drawing.Icon(iconPath));
                AppTrayIcon.ForceCreate(enablesEfficiencyMode: false);
            }
            catch { }
        }

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarGrid);
        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            var tb = _appWindow.TitleBar;
            tb.ButtonBackgroundColor = Colors.Transparent;
            tb.ButtonInactiveBackgroundColor = Colors.Transparent;
            tb.ButtonForegroundColor = ThemeService.ToColor(ThemeService.Current.Text);
        }

        _flyoutWindow = new TrayFlyoutWindow(_vm, ShowAndActivate, _exitApp);

        _hotkeyService = new GlobalHotkeyService(
            hwnd,
            () => DispatcherQueue.TryEnqueue(() => _vm.CycleAmbientMode()),
            () => DispatcherQueue.TryEnqueue(() => _vm.ToggleFocusOnVoice()));
        RegisterConfiguredHotkeys();

        InitStaticPickers();
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        Activated += (_, args) => UpdateVisibilityFlag(Visible && args.WindowActivationState != WindowActivationState.Deactivated);
        SyncFromViewModel();
    }

    public void HideToTray()
    {
        _appWindow.Hide();
        UpdateVisibilityFlag(false);
    }

    public void ShowAndActivate()
    {
        _appWindow.Show();
        Activate();
        UpdateVisibilityFlag(true);
    }

    public void PrepareForExit()
    {
        _allowExit = true;
        _hotkeyService.Dispose();
        try { AppTrayIcon.Dispose(); } catch { }
        _flyoutWindow.Close();
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowExit) return;
        args.Cancel = true;
        HideToTray();
    }

    private void UpdateVisibilityFlag(bool mainVisible)
    {
        _vm.IsUiVisible = mainVisible || _flyoutWindow.Visible;
    }

    private void InitStaticPickers()
    {
        _syncing = true;
        try
        {
            VptCombo.ItemsSource = EqPresetCatalog.VptPresets;
            HwPresetCombo.ItemsSource = EqPresetCatalog.HardwarePresets.Select(p => p.Label).ToList();
            AutoPowerOffCombo.ItemsSource = EqPresetCatalog.AutoPowerOffOptions;
            HotkeyAncBox.Text = _vm.Settings.HotkeyCycleAnc;
            HotkeyVoiceBox.Text = _vm.Settings.HotkeyToggleVoice;
            StartupToggle.IsOn = StartupService.IsEnabled();
            ThemeCombo.ItemsSource = ThemeChoices.Select(t => t.Label).ToList();
            ThemeCombo.SelectedIndex = Math.Max(0, Array.FindIndex(ThemeChoices, t => t.Id == _vm.Settings.Theme));
            MaterialCombo.ItemsSource = new[] { "Solid", "Mica" };
            MaterialCombo.SelectedIndex = _vm.Settings.Material == "mica" ? 1 : 0;
            NotifyConnectToggle.IsOn = _vm.Settings.NotifyOnConnect;
            KeepS2COffToggle.IsOn = _vm.KeepSpeakToChatOff;
            MockBadge.Visibility = _vm.IsMockMode ? Visibility.Visible : Visibility.Collapsed;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void RegisterConfiguredHotkeys()
    {
        var (okA, okV) = _hotkeyService.Register(_vm.Settings.HotkeyCycleAnc, _vm.Settings.HotkeyToggleVoice);
        if (!okA || !okV)
        {
            HotkeyStatusText.Text = $"Could not register: {(!okA ? _vm.Settings.HotkeyCycleAnc + " " : "")}{(!okV ? _vm.Settings.HotkeyToggleVoice : "")}".Trim();
            HotkeyStatusText.Visibility = Visibility.Visible;
        }
        else
        {
            HotkeyStatusText.Visibility = Visibility.Collapsed;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_syncScheduled) return;
        _syncScheduled = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _syncScheduled = false;
            SyncFromViewModel();
        });
    }

    private void SyncFromViewModel()
    {
        _syncing = true;
        try
        {
            ErrorBannerText.Text = _vm.ErrorMessage ?? "";
            ErrorBanner.Visibility = string.IsNullOrEmpty(_vm.ErrorMessage) ? Visibility.Collapsed : Visibility.Visible;
            TrayTipBanner.Visibility = _vm.ShowTrayTip ? Visibility.Visible : Visibility.Collapsed;
            if (_vm.UpdateTag is { } tag && _vm.UpdateUrl is { } url)
            {
                UpdateBannerText.Text = $"Sony Hub {tag} is available.";
                UpdateLink.NavigateUri = new Uri(url);
                UpdateBanner.Visibility = Visibility.Visible;
            }

            DisconnectedCard.Visibility = _vm.Connected ? Visibility.Collapsed : Visibility.Visible;
            ConnectedContent.Visibility = _vm.Connected ? Visibility.Visible : Visibility.Collapsed;

            ProtoBadge.Visibility = _vm.Connected && !string.IsNullOrEmpty(_vm.ProtocolVersion)
                ? Visibility.Visible
                : Visibility.Collapsed;
            ProtoBadgeText.Text = _vm.ProtocolVersion.ToUpperInvariant();

            ConnectButton.Content = _vm.Connecting ? "Connecting..." : "Connect Headphones";
            ConnectButton.IsEnabled = !_vm.Connecting;

            UpdateTrayState();

            if (!_vm.Connected)
            {
                RefreshPairedDeviceList();
                return;
            }

            DeviceNameText.Text = string.IsNullOrEmpty(_vm.DeviceName) ? "Sony Headphones" : _vm.DeviceName;
            DeviceSubText.Text = _vm.DeviceMac;

            string imgPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Colorways", _vm.DeviceAssetFileName);
            if (!string.Equals(imgPath, _lastHeroImagePath, StringComparison.OrdinalIgnoreCase) && File.Exists(imgPath))
            {
                _lastHeroImagePath = imgPath;
                HeroDeviceImage.Source = new BitmapImage(new Uri(imgPath));
            }

            RefreshColorwaySwatches();

            if (_vm.HasDualBattery)
            {
                string l = _vm.BatteryLeft >= 0 ? $"L {_vm.BatteryLeft}%" : "L --";
                string r = _vm.BatteryRight >= 0 ? $"R {_vm.BatteryRight}%" : "R --";
                string c = _vm.BatteryCase >= 0 ? $" · Case {_vm.BatteryCase}%" : "";
                BatteryChipText.Text = $"{l} · {r}{c}";
            }
            else
            {
                BatteryChipText.Text = UiFormatting.FormatSingleBattery(_vm.BatteryLevel, _vm.BatteryCharging);
            }

            CodecChipText.Text = _vm.Codec;
            CodecChip.Visibility = string.IsNullOrEmpty(_vm.Codec) ? Visibility.Collapsed : Visibility.Visible;
            FirmwareChipText.Text = string.IsNullOrEmpty(_vm.Firmware) ? "" : $"FW {_vm.Firmware}";
            FirmwareChip.Visibility = string.IsNullOrEmpty(_vm.Firmware) ? Visibility.Collapsed : Visibility.Visible;

            ApplySegmentStyle(NcBtn, _vm.Mode == AmbientMode.NoiseCanceling);
            ApplySegmentStyle(AsmBtn, _vm.Mode == AmbientMode.AmbientSound);
            ApplySegmentStyle(OffBtn, _vm.Mode == AmbientMode.Off);

            AmbientSliderPanel.Visibility = _vm.Mode == AmbientMode.AmbientSound ? Visibility.Visible : Visibility.Collapsed;
            AmbientSlider.Maximum = _vm.MaxAmbientLevel;
            AmbientSlider.Value = Math.Clamp(_vm.AmbientLevel, 1, _vm.MaxAmbientLevel);
            AmbientLevelText.Text = $"{_vm.AmbientLevel}";

            VoiceFocusToggle.Visibility = (_vm.Mode == AmbientMode.AmbientSound && _vm.FocusOnVoiceAvailable)
                ? Visibility.Visible
                : Visibility.Collapsed;
            VoiceFocusToggle.IsOn = _vm.FocusOnVoice;

            ListeningModeCard.Visibility = _vm.SupportsListeningMode ? Visibility.Visible : Visibility.Collapsed;
            if (_vm.SupportsListeningMode)
            {
                LmStandardBtn.IsEnabled = true;
                LmBgmBtn.IsEnabled = _vm.HasBgm;
                LmCinemaBtn.IsEnabled = _vm.HasCinema;
                ApplySegmentStyle(LmStandardBtn, _vm.ListeningMode == ListeningMode.Standard);
                ApplySegmentStyle(LmBgmBtn, _vm.ListeningMode == ListeningMode.BackgroundMusic);
                ApplySegmentStyle(LmCinemaBtn, _vm.ListeningMode == ListeningMode.Cinema);
                BgmRoomPanel.Visibility = _vm.ListeningMode == ListeningMode.BackgroundMusic ? Visibility.Visible : Visibility.Collapsed;
                ApplySegmentStyle(RoomMyBtn, _vm.BgmRoomSize == BgmRoomSize.MyRoom);
                ApplySegmentStyle(RoomLivingBtn, _vm.BgmRoomSize == BgmRoomSize.LivingRoom);
                ApplySegmentStyle(RoomCafeBtn, _vm.BgmRoomSize == BgmRoomSize.Cafe);
            }

            VptCard.Visibility = _vm.SupportsVpt ? Visibility.Visible : Visibility.Collapsed;
            if (_vm.SupportsVpt)
            {
                VptCombo.SelectedIndex = Math.Clamp(_vm.VptPreset, 0, EqPresetCatalog.VptPresets.Length - 1);
            }

            EqualizerCard.Visibility = _vm.SupportsEqualizer ? Visibility.Visible : Visibility.Collapsed;
            if (_vm.SupportsEqualizer)
            {
                SyncEqualizerUi();
            }

            MultipointCard.Visibility = (_vm.HasPairedDevices || _vm.HasMultipointSetting || _vm.HasPlaybackPinState)
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (MultipointCard.Visibility == Visibility.Visible)
            {
                SyncMultipointUi();
            }

            DseeToggle.Visibility = _vm.SupportsDsee ? Visibility.Visible : Visibility.Collapsed;
            DseeToggle.IsOn = _vm.Dsee;

            SpeakToChatToggle.Visibility = _vm.HasSpeakToChat ? Visibility.Visible : Visibility.Collapsed;
            SpeakToChatToggle.IsOn = _vm.SpeakToChat;

            AdaptiveVolumeToggle.Visibility = _vm.HasAdaptiveVolume ? Visibility.Visible : Visibility.Collapsed;
            AdaptiveVolumeToggle.IsOn = _vm.AdaptiveVolume;

            AutoPowerOffCombo.Visibility = _vm.HasAutoPowerOff ? Visibility.Visible : Visibility.Collapsed;
            if (_vm.HasAutoPowerOff)
            {
                AutoPowerOffCombo.SelectedIndex = Math.Clamp(_vm.AutoPowerOff, 0, EqPresetCatalog.AutoPowerOffOptions.Length - 1);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void UpdateTrayState()
    {
        if (!_vm.Connected)
        {
            AppTrayIcon.ToolTipText = "Sony Hub (Disconnected)";
            TrayConnectItem.Text = "Connect";
            TrayPinItem.Visibility = Visibility.Collapsed;
            return;
        }

        string batt = _vm.BatteryLevel >= 0 ? $" ({_vm.BatteryLevel}%)" : "";
        string modeStr = _vm.Mode switch
        {
            AmbientMode.NoiseCanceling => "Noise Canceling",
            AmbientMode.AmbientSound => $"Ambient {_vm.AmbientLevel}",
            _ => "Off",
        };
        AppTrayIcon.ToolTipText = $"{_vm.DeviceName}{batt} · {modeStr}";
        TrayConnectItem.Text = "Disconnect";

        if (_vm.ThisPcDevice is not null && _vm.HasPlaybackPinState)
        {
            TrayPinItem.Visibility = Visibility.Visible;
            TrayPinItem.Text = _vm.IsPlaybackPinnedToThisPc ? "Unpin Playback from This PC" : "Pin Playback to This PC";
        }
        else
        {
            TrayPinItem.Visibility = Visibility.Collapsed;
        }
    }

    private void RefreshPairedDeviceList()
    {
        DeviceListContainer.Children.Clear();
        var devices = _bridge.GetDevices().Where(d => d.LooksLikeSony).ToList();
        DeviceListPanel.Visibility = devices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var d in devices)
        {
            var btn = new Button
            {
                Content = $"{d.Name} ({d.Mac}){(d.Connected ? " · Connected" : "")}",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Style = (Style)Application.Current.Resources["CapsuleButtonStyle"],
            };
            string mac = d.Mac;
            string name = d.Name;
            btn.Click += (_, _) => _vm.ConnectDevice(mac, name);
            DeviceListContainer.Children.Add(btn);
        }
    }

    private void RefreshColorwaySwatches()
    {
        string key = $"{_vm.DeviceName}|{_vm.SelectedColorway}";
        if (key == _lastColorwayKey) return;
        _lastColorwayKey = key;

        ColorwaySwatchesPanel.Children.Clear();
        var options = _vm.AvailableColorways;
        if (options.Count <= 1) return;

        foreach (var opt in options)
        {
            bool selected = opt.Id == _vm.SelectedColorway;
            byte r = (byte)((opt.SwatchRgb >> 16) & 0xFF);
            byte g = (byte)((opt.SwatchRgb >> 8) & 0xFF);
            byte b = (byte)(opt.SwatchRgb & 0xFF);

            var dot = new Ellipse
            {
                Width = 16,
                Height = 16,
                Fill = new SolidColorBrush(Color.FromArgb(0xFF, r, g, b)),
                Stroke = new SolidColorBrush(selected
                    ? ThemeService.Brush("AccentBrush").Color
                    : ThemeService.Brush("SecondaryTextBrush").Color),
                StrokeThickness = selected ? 2.5 : 1,
            };

            var btn = new Button
            {
                Content = dot,
                Style = (Style)Application.Current.Resources["SwatchButtonStyle"],
            };
            ToolTipService.SetToolTip(btn, opt.DisplayName);
            string colorId = opt.Id;
            btn.Click += (_, _) => _vm.SelectColorway(colorId);
            ColorwaySwatchesPanel.Children.Add(btn);
        }
    }

    private void SyncEqualizerUi()
    {
        bool locked = _vm.IsEqualizerLockedByListeningMode;
        EqLockedOverlay.Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
        // Hidden, not dimmed: a message laid over faded sliders was unreadable.
        EqualizerContentPanel.Visibility = locked ? Visibility.Collapsed : Visibility.Visible;

        int hwIdx = Array.FindIndex(EqPresetCatalog.HardwarePresets, p => p.PresetByte == _vm.EqPreset);
        HwPresetCombo.SelectedIndex = Math.Max(hwIdx, 0);

        if (_lastProfileCount != _vm.EqProfiles.Count)
        {
            _lastProfileCount = _vm.EqProfiles.Count;
            EqProfileCombo.ItemsSource = _vm.EqProfiles.Select(p => p.Name).ToList();
        }
        int profIdx = _vm.EqProfiles.FindIndex(p => string.Equals(p.Name, _vm.ActiveEqProfileName, StringComparison.OrdinalIgnoreCase));
        EqProfileCombo.SelectedIndex = profIdx;
        EqProfileCombo.IsEnabled = _vm.TenBandEqualizer;
        SaveEqProfileBtn.IsEnabled = _vm.TenBandEqualizer;
        DeleteEqProfileBtn.Visibility = _vm.CanDeleteActiveEqProfile ? Visibility.Visible : Visibility.Collapsed;

        int[] bands = _vm.EqBands;
        if (_builtBandCount != bands.Length || _builtTenBand != _vm.TenBandEqualizer)
        {
            BuildEqFaders(bands.Length, _vm.TenBandEqualizer);
        }

        for (int i = 0; i < bands.Length && i < _bandSliders.Count; i++)
        {
            _bandSliders[i].Value = bands[i];
            _bandValueTexts[i].Text = _vm.TenBandEqualizer
                ? $"{bands[i] - 6:+0;-0;0}"
                : $"{bands[i]:+0;-0;0}";
        }

        ClearBassSlider.Value = _vm.ClearBass;
        ClearBassValueText.Text = $"{_vm.ClearBass:+0;-0;0}";
        EqCurve.UpdateCurve(bands, _vm.TenBandEqualizer);
    }

    private void BuildEqFaders(int bandCount, bool tenBand)
    {
        _builtBandCount = bandCount;
        _builtTenBand = tenBand;
        _bandSliders.Clear();
        _bandValueTexts.Clear();
        EqBandsGrid.Children.Clear();
        EqBandsGrid.ColumnDefinitions.Clear();

        string[] labels = tenBand ? EqPresetCatalog.TenBandLabels : EqPresetCatalog.FiveBandLabels;
        for (int i = 0; i < bandCount; i++)
        {
            EqBandsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var valText = new TextBlock
            {
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = (Brush)Application.Current.Resources["AccentBrush"],
            };

            var slider = new Slider
            {
                Orientation = Orientation.Vertical,
                Height = 116,
                HorizontalAlignment = HorizontalAlignment.Center,
                Minimum = tenBand ? 0 : -10,
                Maximum = tenBand ? 12 : 10,
                StepFrequency = 1,
            };
            int bandIndex = i;
            slider.ValueChanged += (_, args) =>
            {
                if (_syncing) return;
                int v = (int)Math.Round(args.NewValue);
                valText.Text = tenBand ? $"{v - 6:+0;-0;0}" : $"{v:+0;-0;0}";
                _vm.SetEqBand(bandIndex, v, debounce: true);
                EqCurve.UpdateCurve(_vm.EqBands, _vm.TenBandEqualizer);
            };

            var freqText = new TextBlock
            {
                Text = i < labels.Length ? labels[i] : $"{i}",
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = (Brush)Application.Current.Resources["SecondaryTextBrush"],
            };

            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(slider, $"{freqText.Text} equalizer band");

            var stack = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
            stack.Children.Add(valText);
            stack.Children.Add(slider);
            stack.Children.Add(freqText);
            Grid.SetColumn(stack, i);

            EqBandsGrid.Children.Add(stack);
            _bandSliders.Add(slider);
            _bandValueTexts.Add(valText);
        }
    }

    private void SyncMultipointUi()
    {
        RefreshMultipointBtn.IsEnabled = !_vm.RefreshingMultipoint && !_vm.MultipointBusy;
        MultipointSwitch.Visibility = _vm.HasMultipointSetting ? Visibility.Visible : Visibility.Collapsed;
        MultipointSwitch.IsOn = _vm.MultipointEnabled;

        PinPlaybackSwitch.Visibility = _vm.HasPlaybackPinState ? Visibility.Visible : Visibility.Collapsed;
        PinPlaybackSwitch.IsOn = _vm.PlaybackPinned;
        PinPlaybackSwitch.IsEnabled = !_vm.MultipointBusy;

        string mpKey = string.Join("|", _vm.PairedDevices.Select(d => $"{d.Address}:{d.Slot}:{d.Playback}:{d.IsThisPc}")) + $"|busy:{_vm.MultipointBusy}";
        if (mpKey == _lastMultipointKey) return;
        _lastMultipointKey = mpKey;

        MultipointDevicesPanel.Children.Clear();
        foreach (var d in _vm.PairedDevices)
        {
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new FontIcon
            {
                // Segoe Fluent Icons on Windows 11, Segoe MDL2 Assets on Windows 10: laptop, phone, Bluetooth.
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                Glyph = d.Kind switch { DeviceKind.Computer => "\uE7F8", DeviceKind.Phone => "\uE8EA", _ => "\uE702" },
                FontSize = 16,
                Foreground = (Brush)Application.Current.Resources[d.Playback ? "AccentBrush" : "SecondaryTextBrush"],
                VerticalAlignment = VerticalAlignment.Center,
            };
            // Decorative: the device name beside it carries the meaning.
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            row.Children.Add(icon);

            var titleStack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            string tags = "";
            if (d.IsThisPc) tags += " [This PC]";
            if (d.Playback) tags += " [Playing]";
            else if (!d.Connected) tags += " [Paired]";

            titleStack.Children.Add(new TextBlock
            {
                Text = $"{(string.IsNullOrEmpty(d.Name) ? d.Address : d.Name)}{tags}",
                FontSize = 12,
                FontWeight = d.Playback ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal,
                Foreground = (Brush)Application.Current.Resources[d.Playback ? "AccentBrush" : "PrimaryTextBrush"],
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = d.Address,
                FontSize = 12,
                Foreground = (Brush)Application.Current.Resources["SecondaryTextBrush"],
            });
            Grid.SetColumn(titleStack, 1);
            row.Children.Add(titleStack);

            if (d.Connected && !d.Playback)
            {
                var btnStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                var swBtn = new Button
                {
                    Content = "Switch",
                    IsEnabled = !_vm.MultipointBusy,
                    Style = (Style)Application.Current.Resources["CapsuleButtonStyle"],
                };
                var target = d;
                swBtn.Click += (_, _) => _vm.SwitchPlayback(target, fix: false);

                var fixBtn = new Button
                {
                    Content = "Switch & Fix",
                    IsEnabled = !_vm.MultipointBusy,
                    Style = (Style)Application.Current.Resources["CapsuleButtonStyle"],
                };
                fixBtn.Click += (_, _) => _vm.SwitchPlayback(target, fix: true);

                btnStack.Children.Add(swBtn);
                btnStack.Children.Add(fixBtn);
                Grid.SetColumn(btnStack, 2);
                row.Children.Add(btnStack);
            }

            var border = new Border
            {
                Style = (Style)Application.Current.Resources["CompactCardStyle"],
                Child = row,
            };
            MultipointDevicesPanel.Children.Add(border);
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

    private void OnConnectClick(object sender, RoutedEventArgs e) => _vm.ConnectPreferred();
    private void OnDisconnectClick(object sender, RoutedEventArgs e) => _vm.Disconnect();
    private void OnNcClick(object sender, RoutedEventArgs e) => _vm.SetMode(AmbientMode.NoiseCanceling);
    private void OnAsmClick(object sender, RoutedEventArgs e) => _vm.SetMode(AmbientMode.AmbientSound);
    private void OnOffClick(object sender, RoutedEventArgs e) => _vm.SetMode(AmbientMode.Off);

    private void OnAmbientSliderChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_syncing) return;
        int val = (int)Math.Round(e.NewValue);
        AmbientLevelText.Text = $"{val}";
        _vm.SetAmbientLevel(val);
    }

    private void OnVoiceFocusToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _vm.SetFocusOnVoice(VoiceFocusToggle.IsOn);
    }

    private void OnLmStandardClick(object sender, RoutedEventArgs e) => _vm.SetListeningMode(ListeningMode.Standard);
    private void OnLmBgmClick(object sender, RoutedEventArgs e) => _vm.SetListeningMode(ListeningMode.BackgroundMusic);
    private void OnLmCinemaClick(object sender, RoutedEventArgs e) => _vm.SetListeningMode(ListeningMode.Cinema);
    private void OnRoomMyClick(object sender, RoutedEventArgs e) => _vm.SetBgmRoomSize(BgmRoomSize.MyRoom);
    private void OnRoomLivingClick(object sender, RoutedEventArgs e) => _vm.SetBgmRoomSize(BgmRoomSize.LivingRoom);
    private void OnRoomCafeClick(object sender, RoutedEventArgs e) => _vm.SetBgmRoomSize(BgmRoomSize.Cafe);

    private void OnVptChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || VptCombo.SelectedIndex < 0) return;
        _vm.SetVptPreset(VptCombo.SelectedIndex);
    }

    private void OnHwPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || HwPresetCombo.SelectedIndex < 0) return;
        if (HwPresetCombo.SelectedIndex < EqPresetCatalog.HardwarePresets.Length)
        {
            _vm.SetEqPreset(EqPresetCatalog.HardwarePresets[HwPresetCombo.SelectedIndex].PresetByte);
        }
    }

    private void OnEqProfileChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || EqProfileCombo.SelectedIndex < 0) return;
        if (EqProfileCombo.SelectedIndex < _vm.EqProfiles.Count)
        {
            _vm.ApplyProfile(_vm.EqProfiles[EqProfileCombo.SelectedIndex]);
        }
    }

    private void OnResetFlatClick(object sender, RoutedEventArgs e) => _vm.ResetFlat();

    private async void OnSaveEqProfileClick(object sender, RoutedEventArgs e)
    {
        var input = new TextBox { PlaceholderText = "Profile name (e.g. Late Night)" };
        var dialog = new ContentDialog
        {
            Title = "Save EQ Profile",
            Content = input,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            XamlRoot = Content.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(input.Text))
        {
            _vm.SaveCustomProfile(input.Text);
            SyncFromViewModel();
        }
    }

    private async void OnDeleteEqProfileClick(object sender, RoutedEventArgs e)
    {
        string name = _vm.ActiveEqProfileName;
        var dialog = new ContentDialog
        {
            Title = $"Delete \"{name}\"?",
            Content = "This saved curve is removed from this PC. The headphones keep their current sound until you pick another.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            XamlRoot = Content.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            _vm.DeleteCustomProfile(name);
            SyncFromViewModel();
        }
    }

    private void OnClearBassChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_syncing) return;
        int v = (int)Math.Round(e.NewValue);
        ClearBassValueText.Text = $"{v:+0;-0;0}";
        _vm.SetClearBass(v, debounce: true);
    }

    private void OnRefreshMultipointClick(object sender, RoutedEventArgs e) => _vm.RefreshMultipoint();

    private void OnCopyDiagnosticsClick(object sender, RoutedEventArgs e)
    {
        var pkg = new DataPackage();
        var version = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown";
        var os = $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription} ({System.Runtime.InteropServices.RuntimeInformation.OSArchitecture})";
        pkg.SetText(_vm.BuildDiagnosticsReport(version, os));
        Clipboard.SetContent(pkg);
    }

    private void OnMultipointToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _vm.SetMultipoint(MultipointSwitch.IsOn);
    }

    private void OnPinPlaybackToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _vm.SetPlaybackPinned(PinPlaybackSwitch.IsOn);
    }

    private void OnDseeToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _vm.SetDsee(DseeToggle.IsOn);
    }

    private void OnSpeakToChatToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _vm.SetSpeakToChat(SpeakToChatToggle.IsOn);
    }

    private void OnKeepS2COffToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _vm.KeepSpeakToChatOff = KeepS2COffToggle.IsOn;
    }

    private void OnAdaptiveVolumeToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _vm.SetAdaptiveVolume(AdaptiveVolumeToggle.IsOn);
    }

    private void OnAutoPowerOffChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || AutoPowerOffCombo.SelectedIndex < 0) return;
        _vm.SetAutoPowerOff(AutoPowerOffCombo.SelectedIndex);
    }

    private static readonly (string Id, string Label)[] ThemeChoices =
    {
        (Palette.FollowWindows, "Follow Windows"), ("midnight", "Midnight Blue"), ("signature", "Sony Signature"),
        ("graphite", "Studio Graphite"), ("light", "Light"),
    };

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || ThemeCombo.SelectedIndex < 0) return;
        _vm.Settings.Theme = ThemeChoices[ThemeCombo.SelectedIndex].Id;
        _settingsStore.Save(_vm.Settings);
    }

    private void OnMaterialChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || MaterialCombo.SelectedIndex < 0) return;
        _vm.Settings.Material = MaterialCombo.SelectedIndex == 1 ? "mica" : "solid";
        _settingsStore.Save(_vm.Settings);
    }

    private void OnNotifyConnectToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _vm.Settings.NotifyOnConnect = NotifyConnectToggle.IsOn;
        _settingsStore.Save(_vm.Settings);
    }

    private void OnDismissTrayTipClick(object sender, RoutedEventArgs e) => _vm.DismissTrayTip();

    /// <summary>Mica shows through only when the page background is translucent, so tint it instead of covering it.</summary>
    /// <summary>Two columns when there is room for the EQ beside the controls; otherwise one column, controls first.</summary>
    private void ApplyLayout(double width)
    {
        bool wide = ConsoleLayout.IsTwoColumn(width);
        ConnectedContent.ColumnSpacing = wide ? 16 : 0;
        ConnectedContent.RowSpacing = wide ? 0 : 16;
        ConnectedContent.ColumnDefinitions[0].Width = wide ? new GridLength(ConsoleLayout.LeftColumnWidth) : new GridLength(1, GridUnitType.Star);
        ConnectedContent.ColumnDefinitions[1].Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetRow(RightColumn, wide ? 0 : 1);
        Grid.SetColumn(RightColumn, wide ? 1 : 0);
    }

    private void ApplyMaterial()
    {
        if (_vm.Settings.Material != "mica" || !Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported()) return;
        SystemBackdrop = new MicaBackdrop();
        var bg = ThemeService.Brush("AppBackgroundBrush").Color;
        RootGrid.Background = new SolidColorBrush(Color.FromArgb(0xB8, bg.R, bg.G, bg.B));
    }

    private void OnStartupToggled(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        bool ok = StartupService.SetEnabled(StartupToggle.IsOn);
        _vm.Settings.LaunchAtStartup = StartupToggle.IsOn && ok;
        _settingsStore.Save(_vm.Settings);
    }

    private void OnApplyHotkeysClick(object sender, RoutedEventArgs e)
    {
        _vm.Settings.HotkeyCycleAnc = HotkeyAncBox.Text.Trim();
        _vm.Settings.HotkeyToggleVoice = HotkeyVoiceBox.Text.Trim();
        _settingsStore.Save(_vm.Settings);
        RegisterConfiguredHotkeys();
    }

    private void OnTrayOpenClick(object sender, RoutedEventArgs e) => ShowAndActivate();

    private void OnTrayPinClick(object sender, RoutedEventArgs e)
    {
        if (_vm.IsPlaybackPinnedToThisPc) _vm.SetPlaybackPinned(false);
        else _vm.PinPlaybackToThisPc();
    }

    private void OnTrayCycleAncClick(object sender, RoutedEventArgs e) => _vm.CycleAmbientMode();

    private void OnTrayConnectClick(object sender, RoutedEventArgs e)
    {
        if (_vm.Connected) _vm.Disconnect();
        else _vm.ConnectPreferred();
    }

    private void OnTrayQuitClick(object sender, RoutedEventArgs e) => _exitApp();
}
