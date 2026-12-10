namespace SonyHub.Logic;

public sealed class HeadphonesViewModel : ObservableObject, IDisposable
{
    private readonly ISonyHubBridge _bridge;
    private readonly IUiDispatcher _dispatcher;
    private readonly ISettingsStore _settingsStore;
    private readonly AppSettingsData _settings;
    private readonly bool _enableTimers;

    private Timer? _dynamicTimer;
    private Timer? _watchdogTimer;
    private Timer? _eqDebounceTimer;
    private int _dynamicTick;

    private bool _pushInFlight;
    private (AmbientMode Mode, int Level, bool FocusVoice)? _pendingPush;
    // A poll answered before the push reached the device still carries the old mode; adopting it would snap
    // the UI back and make a quick level drag read the wrong mode.
    private bool AmbientPushOutstanding => _pushInFlight || _pendingPush is not null;

    // Same idea for the equalizer: a sync that lands mid-drag would put the sliders back on the old curve, and
    // the next edit would start from those old values. The debounce timer covers the 80 ms before the send.
    private bool EqEditOutstanding => _eqInFlight || _pendingEq is not null || _eqDebounceTimer is not null;
    private bool _eqInFlight;
    private (int ClearBass, int[] Bands)? _pendingEq;
    private bool _listeningModeInFlight;
    private (ListeningMode Mode, BgmRoomSize Room)? _pendingListeningMode;
    private bool _s2cAutoDisablePending;
    private bool _isUiVisible = true;
    private bool _disposed;

    public HeadphonesViewModel(
        ISonyHubBridge bridge,
        IUiDispatcher dispatcher,
        ISettingsStore settingsStore,
        bool isMockMode = false,
        bool enableTimers = true)
    {
        _bridge = bridge;
        _dispatcher = dispatcher;
        _settingsStore = settingsStore;
        _settings = settingsStore.Load();
        IsMockMode = isMockMode;
        _enableTimers = enableTimers;

        EqProfiles = EqPresetCatalog.MergeProfiles(_settings.CustomEqProfiles);
    }

    public bool IsMockMode { get; }
    public AppSettingsData Settings => _settings;

    /// <summary>Windows 11 tucks new tray icons into the overflow; say so once so nobody thinks the app did not start.</summary>
    public bool ShowTrayTip => !_settings.TrayTipDismissed;

    public void DismissTrayTip()
    {
        _settings.TrayTipDismissed = true;
        _settingsStore.Save(_settings);
        OnPropertyChanged(nameof(ShowTrayTip));
    }

    private bool _connected;
    private (string Tag, string Url)? _update;
    public string? UpdateTag => _update?.Tag;
    public string? UpdateUrl => _update?.Url;

    /// <summary>Best-effort: any network or parse failure just means "no banner".</summary>
    public async Task CheckForUpdateAsync(Version current, Func<string, Task<string>> fetch)
    {
        try
        {
            var found = UpdateChecker.FindNewer(await fetch(UpdateChecker.LatestReleaseApi), current);
            if (found is null) return;
            _update = found;
            OnPropertyChanged(nameof(UpdateTag));
        }
        catch (Exception) { }
    }

    public bool Connected { get => _connected; private set => SetProperty(ref _connected, value); }

    private bool _connecting;
    public bool Connecting { get => _connecting; private set => SetProperty(ref _connecting, value); }

    private string _deviceName = "";
    public string DeviceName
    {
        get => _deviceName;
        private set
        {
            if (SetProperty(ref _deviceName, value))
            {
                OnPropertyChanged(nameof(AvailableColorways));
                OnPropertyChanged(nameof(SelectedColorway));
                OnPropertyChanged(nameof(DeviceAssetFileName));
            }
        }
    }

    private string _deviceMac = "";
    public string DeviceMac { get => _deviceMac; private set => SetProperty(ref _deviceMac, value); }

    private string _protocolVersion = "";
    public string ProtocolVersion
    {
        get => _protocolVersion;
        private set
        {
            if (SetProperty(ref _protocolVersion, value))
            {
                OnPropertyChanged(nameof(MultipointLoading));
            }
        }
    }

    private string? _errorMessage;
    public string? ErrorMessage { get => _errorMessage; set => SetProperty(ref _errorMessage, value); }

    private bool _supportsVpt;
    public bool SupportsVpt { get => _supportsVpt; private set => SetProperty(ref _supportsVpt, value); }

    private int _vptPreset;
    public int VptPreset { get => _vptPreset; private set => SetProperty(ref _vptPreset, value); }

    private bool _supportsListeningMode;
    public bool SupportsListeningMode
    {
        get => _supportsListeningMode;
        private set
        {
            if (SetProperty(ref _supportsListeningMode, value))
            {
                OnPropertyChanged(nameof(IsEqualizerLockedByListeningMode));
            }
        }
    }

    private bool _hasBgm;
    public bool HasBgm
    {
        get => _hasBgm;
        private set
        {
            if (SetProperty(ref _hasBgm, value)) OnPropertyChanged(nameof(AvailableListeningModes));
        }
    }

    private bool _hasCinema;
    public bool HasCinema
    {
        get => _hasCinema;
        private set
        {
            if (SetProperty(ref _hasCinema, value)) OnPropertyChanged(nameof(AvailableListeningModes));
        }
    }

    private ListeningMode _listeningMode = ListeningMode.Standard;
    public ListeningMode ListeningMode
    {
        get => _listeningMode;
        private set
        {
            if (SetProperty(ref _listeningMode, value))
            {
                OnPropertyChanged(nameof(IsEqualizerLockedByListeningMode));
            }
        }
    }

    private BgmRoomSize _bgmRoomSize = BgmRoomSize.LivingRoom;
    public BgmRoomSize BgmRoomSize { get => _bgmRoomSize; private set => SetProperty(ref _bgmRoomSize, value); }

    public IReadOnlyList<ListeningMode> AvailableListeningModes
    {
        get
        {
            var list = new List<ListeningMode> { ListeningMode.Standard };
            if (HasBgm) list.Add(ListeningMode.BackgroundMusic);
            if (HasCinema) list.Add(ListeningMode.Cinema);
            return list;
        }
    }

    public bool IsEqualizerLockedByListeningMode =>
        SupportsListeningMode && ListeningMode != ListeningMode.Standard;

    private int _maxAmbientLevel = 20;
    public int MaxAmbientLevel { get => _maxAmbientLevel; private set => SetProperty(ref _maxAmbientLevel, value); }

    private AmbientMode _mode = AmbientMode.Off;
    public AmbientMode Mode { get => _mode; private set => SetProperty(ref _mode, value); }

    private int _ambientLevel = 10;
    public int AmbientLevel { get => _ambientLevel; private set => SetProperty(ref _ambientLevel, value); }

    private bool _focusOnVoice;
    public bool FocusOnVoice { get => _focusOnVoice; private set => SetProperty(ref _focusOnVoice, value); }

    private bool _focusOnVoiceAvailable;
    public bool FocusOnVoiceAvailable { get => _focusOnVoiceAvailable; private set => SetProperty(ref _focusOnVoiceAvailable, value); }

    private int _batteryLevel = -1;
    public int BatteryLevel { get => _batteryLevel; private set => SetProperty(ref _batteryLevel, value); }

    private bool _batteryCharging;
    public bool BatteryCharging { get => _batteryCharging; private set => SetProperty(ref _batteryCharging, value); }

    private bool _hasDualBattery;
    public bool HasDualBattery { get => _hasDualBattery; private set => SetProperty(ref _hasDualBattery, value); }

    private int _batteryLeft = -1;
    public int BatteryLeft { get => _batteryLeft; private set => SetProperty(ref _batteryLeft, value); }

    private int _batteryRight = -1;
    public int BatteryRight { get => _batteryRight; private set => SetProperty(ref _batteryRight, value); }

    private int _batteryCase = -1;
    public int BatteryCase { get => _batteryCase; private set => SetProperty(ref _batteryCase, value); }

    private bool _batteryLeftCharging;
    public bool BatteryLeftCharging { get => _batteryLeftCharging; private set => SetProperty(ref _batteryLeftCharging, value); }

    private bool _batteryRightCharging;
    public bool BatteryRightCharging { get => _batteryRightCharging; private set => SetProperty(ref _batteryRightCharging, value); }

    private bool _batteryCaseCharging;
    public bool BatteryCaseCharging { get => _batteryCaseCharging; private set => SetProperty(ref _batteryCaseCharging, value); }

    private int _eqPreset;
    public int EqPreset { get => _eqPreset; private set => SetProperty(ref _eqPreset, value); }

    private bool _supportsEqualizer;
    public bool SupportsEqualizer { get => _supportsEqualizer; private set => SetProperty(ref _supportsEqualizer, value); }

    private int[] _eqBands = { 0, 0, 0, 0, 0 };
    public int[] EqBands { get => _eqBands; private set => SetProperty(ref _eqBands, value); }

    private bool _tenBandEqualizer;
    public bool TenBandEqualizer { get => _tenBandEqualizer; private set => SetProperty(ref _tenBandEqualizer, value); }

    private int _clearBass;
    public int ClearBass { get => _clearBass; private set => SetProperty(ref _clearBass, value); }

    private List<EqProfile> _eqProfiles = new();
    public List<EqProfile> EqProfiles { get => _eqProfiles; private set => SetProperty(ref _eqProfiles, value); }

    private string _activeEqProfileName = "";
    public string ActiveEqProfileName { get => _activeEqProfileName; private set => SetProperty(ref _activeEqProfileName, value); }

    private bool _supportsDsee;
    public bool SupportsDsee { get => _supportsDsee; private set => SetProperty(ref _supportsDsee, value); }

    private bool _dsee;
    public bool Dsee { get => _dsee; private set => SetProperty(ref _dsee, value); }

    private bool _hasAutoPowerOff;
    public bool HasAutoPowerOff { get => _hasAutoPowerOff; private set => SetProperty(ref _hasAutoPowerOff, value); }

    private int _autoPowerOff;
    public int AutoPowerOff { get => _autoPowerOff; private set => SetProperty(ref _autoPowerOff, value); }

    private string _firmware = "";
    public string Firmware { get => _firmware; private set => SetProperty(ref _firmware, value); }

    private string _codec = "";
    public string Codec { get => _codec; private set => SetProperty(ref _codec, value); }

    private bool _hasSpeakToChat;
    public bool HasSpeakToChat { get => _hasSpeakToChat; private set => SetProperty(ref _hasSpeakToChat, value); }

    private bool _speakToChat;
    public bool SpeakToChat { get => _speakToChat; private set => SetProperty(ref _speakToChat, value); }

    public bool KeepSpeakToChatOff
    {
        get => _settings.KeepSpeakToChatOff;
        set
        {
            if (_settings.KeepSpeakToChatOff == value) return;
            _settings.KeepSpeakToChatOff = value;
            _settingsStore.Save(_settings);
            OnPropertyChanged();
        }
    }

    private bool _hasAdaptiveVolume;
    public bool HasAdaptiveVolume { get => _hasAdaptiveVolume; private set => SetProperty(ref _hasAdaptiveVolume, value); }

    private bool _adaptiveVolume;
    public bool AdaptiveVolume { get => _adaptiveVolume; private set => SetProperty(ref _adaptiveVolume, value); }

    private bool _hasPairedDevices;
    public bool HasPairedDevices { get => _hasPairedDevices; private set => SetProperty(ref _hasPairedDevices, value); }

    private IReadOnlyList<PairedDeviceInfo> _pairedDevices = Array.Empty<PairedDeviceInfo>();
    public IReadOnlyList<PairedDeviceInfo> PairedDevices
    {
        get => _pairedDevices;
        private set
        {
            if (SetProperty(ref _pairedDevices, value))
            {
                OnPropertyChanged(nameof(ThisPcDevice));
                OnPropertyChanged(nameof(PlaybackDevice));
                OnPropertyChanged(nameof(IsPlaybackPinnedToThisPc));
            }
        }
    }

    private bool _hasPlaybackPinState;
    public bool HasPlaybackPinState { get => _hasPlaybackPinState; private set => SetProperty(ref _hasPlaybackPinState, value); }

    private bool _playbackPinned;
    public bool PlaybackPinned
    {
        get => _playbackPinned;
        private set
        {
            if (SetProperty(ref _playbackPinned, value))
            {
                OnPropertyChanged(nameof(IsPlaybackPinnedToThisPc));
            }
        }
    }

    private bool _hasMultipointSetting;
    public bool HasMultipointSetting { get => _hasMultipointSetting; private set => SetProperty(ref _hasMultipointSetting, value); }

    private bool _multipointEnabled;
    public bool MultipointEnabled { get => _multipointEnabled; private set => SetProperty(ref _multipointEnabled, value); }

    private string _multipointDiagnostics = "";
    public string MultipointDiagnostics
    {
        get => _multipointDiagnostics;
        private set
        {
            if (SetProperty(ref _multipointDiagnostics, value))
            {
                OnPropertyChanged(nameof(MultipointLoading));
            }
        }
    }

    private bool _refreshingMultipoint;
    public bool RefreshingMultipoint { get => _refreshingMultipoint; private set => SetProperty(ref _refreshingMultipoint, value); }

    private bool _multipointBusy;
    public bool MultipointBusy { get => _multipointBusy; private set => SetProperty(ref _multipointBusy, value); }

    public bool MultipointLoading =>
        Connected && ProtocolVersion == "v2" && string.IsNullOrEmpty(MultipointDiagnostics);

    public PairedDeviceInfo? ThisPcDevice =>
        PairedDevices.FirstOrDefault(d => d.IsThisPc && d.Connected);

    public PairedDeviceInfo? PlaybackDevice =>
        Connected ? PairedDevices.FirstOrDefault(d => d.Playback) : null;

    public bool IsPlaybackPinnedToThisPc =>
        PlaybackPinned && ThisPcDevice?.Playback == true;

    public IReadOnlyList<ColorwayOption> AvailableColorways =>
        HeadphoneColorwayCatalog.GetColorways(DeviceName);

    public string SelectedColorway
    {
        get
        {
            string key = NormalizeColorwayKey(DeviceName);
            if (!string.IsNullOrEmpty(key) && _settings.SelectedColorways.TryGetValue(key, out string? saved))
            {
                if (AvailableColorways.Any(c => c.Id == saved)) return saved;
            }
            return HeadphoneColorwayCatalog.DefaultColorFor(DeviceName);
        }
    }

    public string DeviceAssetFileName =>
        HeadphoneColorwayCatalog.ResolveAssetFileName(DeviceName, SelectedColorway);

    public void SelectColorway(string colorId)
    {
        string key = NormalizeColorwayKey(DeviceName);
        if (string.IsNullOrEmpty(key)) return;
        _settings.SelectedColorways[key] = colorId;
        _settingsStore.Save(_settings);
        OnPropertyChanged(nameof(SelectedColorway));
        OnPropertyChanged(nameof(DeviceAssetFileName));
    }

    public bool IsUiVisible
    {
        get => _isUiVisible;
        set
        {
            if (_isUiVisible == value) return;
            _isUiVisible = value;
            if (_isUiVisible)
            {
                if (Connected)
                {
                    RefreshStatus();
                    StartDynamicPolling();
                }
            }
            else
            {
                StopDynamicPolling();
            }
        }
    }

    public void ConnectPreferred()
    {
        if (Connecting) return;
        Connecting = true;
        ErrorMessage = null;
        _bridge.ConnectPreferred((ok, err) => _dispatcher.Post(() => HandleConnectResult(ok, err)));
    }

    public void ConnectDevice(string mac, string name)
    {
        if (Connecting) return;
        Connecting = true;
        ErrorMessage = null;
        _bridge.ConnectDevice(mac, name, (ok, err) => _dispatcher.Post(() => HandleConnectResult(ok, err)));
    }

    public void OnSystemBluetoothConnectedHint()
    {
        if (!Connected && !Connecting)
        {
            ConnectPreferred();
        }
    }

    private void HandleConnectResult(bool ok, string? error)
    {
        Connecting = false;
        if (ok)
        {
            _s2cAutoDisablePending = true;
            SyncFromBridge();
            StartWatchdog();
            RefreshStatus();
            StartDynamicPolling();
        }
        else if (!string.IsNullOrEmpty(error))
        {
            ShowError(error);
        }
    }

    public void Disconnect()
    {
        StopWatchdog();
        StopDynamicPolling();
        _eqDebounceTimer?.Dispose();
        _eqDebounceTimer = null;
        _pendingPush = null;
        _pendingEq = null;
        _pendingListeningMode = null;
        _s2cAutoDisablePending = false;
        _bridge.Disconnect();
        Connected = false;
        DeviceName = "";
        DeviceMac = "";
        ProtocolVersion = "";
        ErrorMessage = null;
        SyncListeningModeFromSnapshot(_bridge.GetState());
        SyncMultipointFromSnapshot(_bridge.GetState());
    }

    public void RefreshStatus()
    {
        _bridge.RefreshStatus(_ => _dispatcher.Post(() =>
        {
            var st = _bridge.GetState();
            SyncFromSnapshot(st);
            if (_s2cAutoDisablePending && HasSpeakToChat)
            {
                _s2cAutoDisablePending = false;
                if (KeepSpeakToChatOff && SpeakToChat)
                {
                    SetSpeakToChat(false);
                }
            }
        }));
    }

    public void SetMode(AmbientMode newMode)
    {
        Mode = newMode;
        PushAmbientState();
    }

    public void SetAmbientLevel(int level)
    {
        AmbientLevel = Math.Clamp(level, 1, MaxAmbientLevel);
        if (Mode == AmbientMode.AmbientSound) PushAmbientState();
    }

    public void SetFocusOnVoice(bool enabled)
    {
        FocusOnVoice = enabled;
        PushAmbientState();
    }

    public void CycleAmbientMode()
    {
        if (!Connected) return;
        var next = Mode switch
        {
            AmbientMode.NoiseCanceling => AmbientMode.AmbientSound,
            AmbientMode.AmbientSound => AmbientMode.Off,
            _ => AmbientMode.NoiseCanceling,
        };
        SetMode(next);
    }

    public void ToggleFocusOnVoice()
    {
        if (!Connected || !FocusOnVoiceAvailable) return;
        if (Mode != AmbientMode.AmbientSound)
        {
            Mode = AmbientMode.AmbientSound;
        }
        SetFocusOnVoice(!FocusOnVoice);
    }

    private void PushAmbientState()
    {
        ErrorMessage = null;
        var desired = (Mode, AmbientLevel, FocusOnVoice);
        if (_pushInFlight)
        {
            _pendingPush = desired;
            return;
        }
        SendAmbientPush(desired);
    }

    private void SendAmbientPush((AmbientMode Mode, int Level, bool FocusVoice) sent)
    {
        _pushInFlight = true;
        _bridge.ApplyMode(sent.Mode, sent.Level, sent.FocusVoice, (ok, err) => _dispatcher.Post(() =>
        {
            _pushInFlight = false;
            if (_pendingPush is { } pending)
            {
                _pendingPush = null;
                if (pending != sent)
                {
                    SendAmbientPush(pending);
                    return;
                }
            }
            SyncFromBridge();
            if (!ok && !string.IsNullOrEmpty(err)) ShowError(err);
        }));
    }

    public void SetEqPreset(int presetByte)
    {
        if (presetByte == EqPresetCatalog.ManualPresetByte)
        {
            ApplyCustomEq(debounce: false);
            return;
        }

        EqPreset = presetByte;
        ActiveEqProfileName = "";
        ErrorMessage = null;
        _bridge.SetEqPreset(presetByte, (ok, err) => _dispatcher.Post(() =>
        {
            var st = _bridge.GetState();
            EqPreset = st.EqPreset;
            if (!ok)
            {
                if (!string.IsNullOrEmpty(err)) ShowError(err);
                return;
            }
            ClearBass = st.ClearBass;
            EqBands = st.EqBands.ToArray();
        }));
    }

    public void SetEqBand(int index, int value, bool debounce = true)
    {
        if (index < 0 || index >= EqBands.Length) return;
        int[] updated = EqBands.ToArray();
        updated[index] = TenBandEqualizer ? Math.Clamp(value, 0, 12) : Math.Clamp(value, -10, 10);
        EqBands = updated;
        ActiveEqProfileName = "";
        ApplyCustomEq(debounce);
    }

    public void SetClearBass(int value, bool debounce = true)
    {
        ClearBass = Math.Clamp(value, -10, 10);
        ActiveEqProfileName = "";
        ApplyCustomEq(debounce);
    }

    public void ApplyProfile(EqProfile profile)
    {
        if (TenBandEqualizer && profile.Bands.Length == 10)
        {
            EqBands = profile.Bands.ToArray();
            ClearBass = profile.ClearBass;
            ActiveEqProfileName = profile.Name;
            ApplyCustomEq(debounce: false);
        }
    }

    public void ResetFlat()
    {
        if (TenBandEqualizer)
        {
            EqBands = Enumerable.Repeat(6, 10).ToArray();
            ClearBass = 0;
            ActiveEqProfileName = "Flat";
        }
        else
        {
            EqBands = Enumerable.Repeat(0, 5).ToArray();
            ClearBass = 0;
            ActiveEqProfileName = "";
        }
        ApplyCustomEq(debounce: false);
    }

    public void SaveCustomProfile(string name)
    {
        string trimmed = name.Trim();
        if (string.IsNullOrEmpty(trimmed) || !TenBandEqualizer || EqBands.Length != 10) return;

        var profile = new EqProfile(trimmed, EqBands.ToArray(), false, ClearBass);
        _settings.CustomEqProfiles.RemoveAll(p => string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        _settings.CustomEqProfiles.Add(profile);
        _settingsStore.Save(_settings);

        EqProfiles = EqPresetCatalog.MergeProfiles(_settings.CustomEqProfiles);
        ActiveEqProfileName = trimmed;
    }

    // Only the user's own saved curves can be deleted; the built-in ones are always there.
    public bool CanDeleteActiveEqProfile => EqProfiles.Any(p =>
        !p.IsBuiltIn && string.Equals(p.Name, ActiveEqProfileName, StringComparison.OrdinalIgnoreCase));

    public void DeleteCustomProfile(string name)
    {
        _settings.CustomEqProfiles.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        _settingsStore.Save(_settings);
        EqProfiles = EqPresetCatalog.MergeProfiles(_settings.CustomEqProfiles);
        if (string.Equals(ActiveEqProfileName, name, StringComparison.OrdinalIgnoreCase))
        {
            ActiveEqProfileName = "";
        }
    }

    public void ApplyCustomEq(bool debounce = false)
    {
        EqPreset = EqPresetCatalog.ManualPresetByte;
        ErrorMessage = null;

        if (TenBandEqualizer && EqBands.Length != 10)
        {
            EqBands = Enumerable.Repeat(6, 10).ToArray();
        }
        else if (!TenBandEqualizer && EqBands.Length != 5)
        {
            EqBands = Enumerable.Repeat(0, 5).ToArray();
        }

        if (debounce && _enableTimers)
        {
            _eqDebounceTimer?.Dispose();
            _eqDebounceTimer = new Timer(_ => _dispatcher.Post(FlushCustomEq), null, 80, Timeout.Infinite);
            return;
        }

        _eqDebounceTimer?.Dispose();
        _eqDebounceTimer = null;
        FlushCustomEq();
    }

    private void FlushCustomEq()
    {
        int[] bandsToSend = TenBandEqualizer
            ? EqPresetCatalog.ComputeEffectiveTenBandValues(EqBands, ClearBass)
            : EqBands.ToArray();

        if (_eqInFlight)
        {
            _pendingEq = (ClearBass, bandsToSend);
            return;
        }
        SendCustomEq((ClearBass, bandsToSend));
    }

    private void SendCustomEq((int ClearBass, int[] Bands) sent)
    {
        _eqInFlight = true;
        _bridge.SetCustomEq(sent.ClearBass, sent.Bands, (ok, err) => _dispatcher.Post(() =>
        {
            _eqInFlight = false;
            if (_pendingEq is { } pending)
            {
                _pendingEq = null;
                if (pending.ClearBass != sent.ClearBass || !pending.Bands.SequenceEqual(sent.Bands))
                {
                    SendCustomEq(pending);
                    return;
                }
            }
            if (!ok && !string.IsNullOrEmpty(err)) ShowError(err);
        }));
    }

    public void SetDsee(bool enabled)
    {
        Dsee = enabled;
        ErrorMessage = null;
        _bridge.SetDsee(enabled, (ok, err) => _dispatcher.Post(() =>
        {
            if (!ok)
            {
                Dsee = _bridge.GetState().Dsee;
                if (!string.IsNullOrEmpty(err)) ShowError(err);
            }
        }));
    }

    public void SetVptPreset(int preset)
    {
        VptPreset = preset;
        ErrorMessage = null;
        _bridge.SetVptPreset(preset, (ok, err) => _dispatcher.Post(() =>
        {
            if (!ok)
            {
                VptPreset = _bridge.GetState().VptPreset;
                if (!string.IsNullOrEmpty(err)) ShowError(err);
            }
        }));
    }

    public void SetListeningMode(ListeningMode mode)
    {
        ListeningMode = mode;
        PushListeningMode(mode, BgmRoomSize);
    }

    public void SetBgmRoomSize(BgmRoomSize room)
    {
        BgmRoomSize = room;
        ListeningMode = ListeningMode.BackgroundMusic;
        PushListeningMode(ListeningMode.BackgroundMusic, room);
    }

    private void PushListeningMode(ListeningMode mode, BgmRoomSize room)
    {
        ErrorMessage = null;
        if (_listeningModeInFlight)
        {
            _pendingListeningMode = (mode, room);
            return;
        }
        SendListeningMode((mode, room));
    }

    private void SendListeningMode((ListeningMode Mode, BgmRoomSize Room) sent)
    {
        _listeningModeInFlight = true;
        bool bgmOn = sent.Mode == ListeningMode.BackgroundMusic;
        bool cinemaOn = sent.Mode == ListeningMode.Cinema;
        _bridge.SetListeningMode(bgmOn, cinemaOn, (int)sent.Room, (ok, err) => _dispatcher.Post(() =>
        {
            _listeningModeInFlight = false;
            if (_pendingListeningMode is { } pending)
            {
                _pendingListeningMode = null;
                if (pending != sent)
                {
                    SendListeningMode(pending);
                    return;
                }
            }
            SyncListeningModeFromSnapshot(_bridge.GetState());
            if (!ok && !string.IsNullOrEmpty(err)) ShowError(err);
        }));
    }

    public void SetAutoPowerOff(int index)
    {
        AutoPowerOff = index;
        ErrorMessage = null;
        _bridge.SetAutoPowerOff(index, (ok, err) => _dispatcher.Post(() =>
        {
            if (!ok && !string.IsNullOrEmpty(err)) ShowError(err);
        }));
    }

    public void SetSpeakToChat(bool enabled)
    {
        SpeakToChat = enabled;
        ErrorMessage = null;
        _bridge.SetSpeakToChat(enabled, (ok, err) => _dispatcher.Post(() =>
        {
            if (!ok && !string.IsNullOrEmpty(err)) ShowError(err);
        }));
    }

    public void SetAdaptiveVolume(bool enabled)
    {
        AdaptiveVolume = enabled;
        ErrorMessage = null;
        _bridge.SetAdaptiveVolume(enabled, (ok, err) => _dispatcher.Post(() =>
        {
            if (!ok && !string.IsNullOrEmpty(err)) ShowError(err);
        }));
    }

    public void SetMultipoint(bool enabled)
    {
        MultipointEnabled = enabled;
        ErrorMessage = null;
        _bridge.SetMultipoint(enabled, (ok, err) => _dispatcher.Post(() =>
        {
            if (!ok && !string.IsNullOrEmpty(err)) ShowError(err);
        }));
    }

    public void RefreshMultipoint()
    {
        if (RefreshingMultipoint) return;
        RefreshingMultipoint = true;
        _bridge.RefreshMultipoint(() => _dispatcher.Post(() =>
        {
            RefreshingMultipoint = false;
            SyncMultipointFromSnapshot(_bridge.GetState());
        }));
    }

    public void SwitchPlayback(PairedDeviceInfo device, bool fix)
    {
        MultipointBusy = true;
        ErrorMessage = null;
        _bridge.SwitchPlayback(device.Address, fix, (ok, err) => _dispatcher.Post(() =>
        {
            MultipointBusy = false;
            if (!ok && !string.IsNullOrEmpty(err)) ErrorMessage = err;
            SyncMultipointFromSnapshot(_bridge.GetState());
        }));
    }

    public void SetPlaybackPinned(bool pinned)
    {
        MultipointBusy = true;
        ErrorMessage = null;
        _bridge.SetPlaybackPinned(pinned, (ok, err) => _dispatcher.Post(() =>
        {
            MultipointBusy = false;
            if (!ok && !string.IsNullOrEmpty(err)) ErrorMessage = err;
            SyncMultipointFromSnapshot(_bridge.GetState());
        }));
    }

    public void PinPlaybackToThisPc()
    {
        if (ThisPcDevice is { } pc) SwitchPlayback(pc, fix: true);
    }

    private void StartDynamicPolling()
    {
        StopDynamicPolling();
        if (!_enableTimers || !IsUiVisible) return;
        _dynamicTick = 0;
        _dynamicTimer = new Timer(_ => _dispatcher.Post(OnDynamicTick), null, 2000, 2000);
    }

    private void StopDynamicPolling()
    {
        _dynamicTimer?.Dispose();
        _dynamicTimer = null;
    }

    public void OnDynamicTick()
    {
        if (!Connected || !IsUiVisible) return;
        _dynamicTick++;
        if (_dynamicTick % 5 == 0)
        {
            if (HasPairedDevices && !MultipointBusy && !RefreshingMultipoint)
            {
                RefreshMultipoint();
            }
            if (SupportsListeningMode && !_listeningModeInFlight)
            {
                _bridge.RefreshListeningMode(() => _dispatcher.Post(() =>
                    SyncListeningModeFromSnapshot(_bridge.GetState())));
            }
        }
        _bridge.RefreshDynamic(() => _dispatcher.Post(() =>
        {
            var st = _bridge.GetState();
            if (!AmbientPushOutstanding)
            {
                Mode = st.Mode;
                if (st.AmbientLevel > 0) AmbientLevel = st.AmbientLevel;
            }
            SyncBatteryFromSnapshot(st);
        }));
    }

    private void StartWatchdog()
    {
        StopWatchdog();
        if (!_enableTimers) return;
        _watchdogTimer = new Timer(_ => _dispatcher.Post(OnWatchdogTick), null, 3000, 3000);
    }

    private void StopWatchdog()
    {
        _watchdogTimer?.Dispose();
        _watchdogTimer = null;
    }

    public void OnWatchdogTick()
    {
        if (Connected && !_bridge.IsConnected)
        {
            HandleUnexpectedDisconnect();
        }
    }

    private void HandleUnexpectedDisconnect()
    {
        Connected = false;
        _pendingListeningMode = null;
        StopWatchdog();
        StopDynamicPolling();
        _bridge.Disconnect();
        var st = _bridge.GetState();
        SyncListeningModeFromSnapshot(st);
        SyncMultipointFromSnapshot(st);

        if (_bridge.IsSystemSonyConnected)
        {
            ErrorMessage = "Control active on your phone (Sony Sound Connect). Sony headphones allow one control app at a time. Click Reconnect when done.";
        }
        else
        {
            DeviceName = "";
            ErrorMessage = "Headphones disconnected.";
        }
    }

    public void SyncFromBridge() => SyncFromSnapshot(_bridge.GetState());

    private void SyncFromSnapshot(DeviceStateSnapshot st)
    {
        Connected = st.Connected;
        DeviceName = st.DeviceName;
        DeviceMac = st.DeviceMac;
        ProtocolVersion = st.ProtocolVersion;
        SupportsVpt = st.SupportsVpt;
        VptPreset = st.VptPreset;
        SupportsEqualizer = st.SupportsEqualizer;
        TenBandEqualizer = st.TenBandEqualizer;
        if (!EqEditOutstanding)
        {
            EqPreset = st.EqPreset;
            ClearBass = st.ClearBass;
            if (st.EqBands.Length > 0) EqBands = st.EqBands.ToArray();
        }
        SupportsDsee = st.SupportsDsee;
        Dsee = st.Dsee;
        MaxAmbientLevel = st.MaxAmbientLevel > 0 ? st.MaxAmbientLevel : 20;
        if (!AmbientPushOutstanding)
        {
            Mode = st.Mode;
            if (st.AmbientLevel > 0) AmbientLevel = st.AmbientLevel;
            FocusOnVoice = st.FocusOnVoice;
        }
        FocusOnVoiceAvailable = st.FocusOnVoiceAvailable;
        HasAutoPowerOff = st.HasAutoPowerOff;
        AutoPowerOff = st.AutoPowerOff;
        Firmware = st.HasFirmware ? st.Firmware : "";
        Codec = st.HasCodec ? st.Codec : "";
        HasSpeakToChat = st.HasSpeakToChat;
        SpeakToChat = st.SpeakToChat;
        HasAdaptiveVolume = st.HasAdaptiveVolume;
        AdaptiveVolume = st.AdaptiveVolume;

        SyncBatteryFromSnapshot(st);
        SyncListeningModeFromSnapshot(st);
        SyncMultipointFromSnapshot(st);
    }

    private void SyncBatteryFromSnapshot(DeviceStateSnapshot st)
    {
        BatteryLevel = st.BatteryLevel;
        BatteryCharging = st.BatteryCharging;
        HasDualBattery = st.HasDualBattery;
        BatteryLeft = st.BatteryLeft;
        BatteryRight = st.BatteryRight;
        BatteryCase = st.BatteryCase;
        BatteryLeftCharging = st.BatteryLeftCharging;
        BatteryRightCharging = st.BatteryRightCharging;
        BatteryCaseCharging = st.BatteryCaseCharging;
    }

    private void SyncListeningModeFromSnapshot(DeviceStateSnapshot st)
    {
        HasBgm = st.HasBgm;
        HasCinema = st.HasCinema;
        SupportsListeningMode = st.SupportsListeningMode;
        if (_listeningModeInFlight) return;
        if (Enum.IsDefined(typeof(BgmRoomSize), st.BgmRoomSize))
        {
            BgmRoomSize = (BgmRoomSize)st.BgmRoomSize;
        }
        ListeningMode = st.BgmEnabled
            ? ListeningMode.BackgroundMusic
            : (st.CinemaEnabled ? ListeningMode.Cinema : ListeningMode.Standard);
    }

    private void SyncMultipointFromSnapshot(DeviceStateSnapshot st)
    {
        HasPairedDevices = st.HasPairedDevices;
        PairedDevices = st.PairedDevices;
        HasPlaybackPinState = st.HasPlaybackPinState;
        PlaybackPinned = st.PlaybackPinned;
        HasMultipointSetting = st.HasMultipointSetting;
        MultipointEnabled = st.MultipointEnabled;
        MultipointDiagnostics = _bridge.GetMultipointDiagnostics();
    }

    // Keeps the raw text for the diagnostics report: the friendly message hides the Windows error codes support needs.
    private string? _lastRawError;

    private void ShowError(string raw)
    {
        _lastRawError = raw;
        ErrorMessage = FormatErrorMessage(raw);
    }

    public static string FormatErrorMessage(string error)
    {
        if (error.Contains("No Bluetooth radios", StringComparison.OrdinalIgnoreCase))
        {
            return "Bluetooth isn't available. Turn on Bluetooth in Windows settings (or plug in your Bluetooth adapter), then click Connect.";
        }
        if (error.Contains("RFCOMM", StringComparison.OrdinalIgnoreCase))
        {
            return "Couldn't open the control channel. Make sure your headphones are connected in Windows Bluetooth settings, and close Sony Sound Connect on your phone: the headphones accept only one control app at a time.";
        }
        return error;
    }

    // Plain text a user can paste into a bug report. The device's own Bluetooth address is left out on purpose.
    public string BuildDiagnosticsReport(string appVersion, string osDescription)
    {
        static string Yes(bool value) => value ? "yes" : "no";
        string equalizer = !SupportsEqualizer ? "no" : TenBandEqualizer ? "10-band" : "5-band";
        return string.Join(Environment.NewLine,
            "Sony Hub diagnostics",
            $"App: {appVersion}{(IsMockMode ? " (mock mode)" : "")}",
            $"OS: {osDescription}",
            $"Connected: {Yes(Connected)}",
            $"Device: {(DeviceName == "" ? "-" : DeviceName)} | protocol {(ProtocolVersion == "" ? "-" : ProtocolVersion)} | firmware {(Firmware == "" ? "-" : Firmware)} | codec {(Codec == "" ? "-" : Codec)}",
            $"Features: equalizer {equalizer}, listening modes {Yes(SupportsListeningMode)}, DSEE {Yes(SupportsDsee)}, Speak-to-Chat {Yes(HasSpeakToChat)}, adaptive volume {Yes(HasAdaptiveVolume)}, auto power-off {Yes(HasAutoPowerOff)}, multipoint switch {Yes(HasMultipointSetting)}, paired device list {Yes(HasPairedDevices)}",
            $"Last link error: {_lastRawError ?? "none"}",
            "The protocol log below can contain Bluetooth addresses of other devices paired with your headphones. Remove them before posting if you prefer.",
            "--- protocol log ---",
            MultipointDiagnostics);
    }

    private static string NormalizeColorwayKey(string deviceName) =>
        string.IsNullOrWhiteSpace(deviceName)
            ? ""
            : deviceName.Trim().ToLowerInvariant().Replace(' ', '_');

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopWatchdog();
        StopDynamicPolling();
        _eqDebounceTimer?.Dispose();
        _bridge.Dispose();
    }
}
