using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace SonyHub.Logic;

public enum AmbientMode
{
    Off = 0,
    NoiseCanceling = 1,
    AmbientSound = 2,
}

public enum ListeningMode
{
    Standard = 0,
    BackgroundMusic = 1,
    Cinema = 2,
}

public enum BgmRoomSize
{
    MyRoom = 0,
    LivingRoom = 1,
    Cafe = 2,
}

public sealed record DeviceEntry(string Name, string Mac, bool Connected, bool LooksLikeSony);

public enum DeviceKind
{
    Other = 0,
    Computer = 1,
    Phone = 2,
}

public sealed record PairedDeviceInfo(
    string Name,
    string Address,
    int Slot,
    int ClassOfDevice,
    bool Playback,
    bool IsThisPc)
{
    public bool Connected => Slot != 0;

    // Major device class is bits 8-12 of the class of device (1 = computer, 2 = phone). "Not reported" (-1) and the
    // all-ones value a headset sends for a paired-but-disconnected device both land on class 31, so they fall to Other.
    public DeviceKind Kind => ((ClassOfDevice >> 8) & 0x1F) switch
    {
        1 => DeviceKind.Computer,
        2 => DeviceKind.Phone,
        _ => DeviceKind.Other,
    };
}

public sealed record DeviceStateSnapshot
{
    public bool Connected { get; init; }
    public string DeviceName { get; init; } = "";
    public string DeviceMac { get; init; } = "";
    public string ProtocolVersion { get; init; } = "";

    public bool SupportsVpt { get; init; }
    public int VptPreset { get; init; }
    public int MaxAmbientLevel { get; init; } = 20;

    public AmbientMode Mode { get; init; } = AmbientMode.Off;
    public int AmbientLevel { get; init; } = 10;
    public bool FocusOnVoice { get; init; }
    public bool FocusOnVoiceAvailable { get; init; }

    public int BatteryLevel { get; init; } = -1;
    public bool BatteryCharging { get; init; }
    public bool HasDualBattery { get; init; }
    public int BatteryLeft { get; init; } = -1;
    public int BatteryRight { get; init; } = -1;
    public int BatteryCase { get; init; } = -1;
    public bool BatteryLeftCharging { get; init; }
    public bool BatteryRightCharging { get; init; }
    public bool BatteryCaseCharging { get; init; }

    public int EqPreset { get; init; }
    public bool SupportsEqualizer { get; init; }
    public int ClearBass { get; init; }
    public int EqualizerBandCount { get; init; } = 5;
    public bool TenBandEqualizer { get; init; }
    public int[] EqBands { get; init; } = Array.Empty<int>();

    public bool SupportsDsee { get; init; }
    public bool Dsee { get; init; }

    public bool SupportsListeningMode { get; init; }
    public bool HasBgm { get; init; }
    public bool BgmEnabled { get; init; }
    public int BgmRoomSize { get; init; } = 1;
    public bool HasCinema { get; init; }
    public bool CinemaEnabled { get; init; }

    public bool HasAutoPowerOff { get; init; }
    public int AutoPowerOff { get; init; }
    public bool HasFirmware { get; init; }
    public string Firmware { get; init; } = "";
    public bool HasCodec { get; init; }
    public string Codec { get; init; } = "";
    public bool HasSpeakToChat { get; init; }
    public bool SpeakToChat { get; init; }
    public bool HasAdaptiveVolume { get; init; }
    public bool AdaptiveVolume { get; init; }

    public bool HasPairedDevices { get; init; }
    public IReadOnlyList<PairedDeviceInfo> PairedDevices { get; init; } = Array.Empty<PairedDeviceInfo>();
    public bool HasPlaybackPinState { get; init; }
    public bool PlaybackPinned { get; init; }
    public bool HasMultipointSetting { get; init; }
    public bool MultipointEnabled { get; init; }
}

public sealed record EqProfile(string Name, int[] Bands, bool IsBuiltIn, int ClearBass = 0);

public sealed class AppSettingsData
{
    public bool KeepSpeakToChatOff { get; set; } = true;
    public bool LaunchAtStartup { get; set; } = false;
    /// <summary>"midnight" (default), "signature", "graphite", "light" or "system". Read once at launch.</summary>
    public string Theme { get; set; } = Palette.FollowWindows;
    /// <summary>"solid" (default) or "mica". Read once at launch.</summary>
    public string Material { get; set; } = "mica";
    public bool NotifyOnConnect { get; set; } = false;
    public bool TrayTipDismissed { get; set; } = false;
    public string HotkeyCycleAnc { get; set; } = "Ctrl+Shift+Alt+A";
    public string HotkeyToggleVoice { get; set; } = "Ctrl+Shift+Alt+V";
    public Dictionary<string, string> SelectedColorways { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<EqProfile> CustomEqProfiles { get; set; } = new();
}

public interface ISettingsStore
{
    AppSettingsData Load();
    void Save(AppSettingsData settings);
}

public interface IUiDispatcher
{
    void Post(Action action);
}

public interface ISonyHubBridge : IDisposable
{
    bool IsConnected { get; }
    bool IsSystemSonyConnected { get; }
    DeviceStateSnapshot GetState();
    IReadOnlyList<DeviceEntry> GetDevices();
    string GetMultipointDiagnostics();

    void ConnectPreferred(Action<bool, string?> completion);
    void ConnectDevice(string mac, string name, Action<bool, string?> completion);
    void Disconnect();

    void RefreshStatus(Action<bool> onUpdate);
    void RefreshDynamic(Action onDone);
    void RefreshMultipoint(Action onDone);
    void RefreshListeningMode(Action onDone);

    void ApplyMode(AmbientMode mode, int level, bool focusVoice, Action<bool, string?> completion);
    void SetEqPreset(int preset, Action<bool, string?> completion);
    void SetCustomEq(int clearBass, IReadOnlyList<int> bands, Action<bool, string?> completion);
    void SetDsee(bool enabled, Action<bool, string?> completion);
    void SetVptPreset(int preset, Action<bool, string?> completion);
    void SetListeningMode(bool bgmEnabled, bool cinemaEnabled, int roomSize, Action<bool, string?> completion);
    void SetAutoPowerOff(int index, Action<bool, string?> completion);
    void SetSpeakToChat(bool enabled, Action<bool, string?> completion);
    void SetAdaptiveVolume(bool enabled, Action<bool, string?> completion);
    void SetMultipoint(bool enabled, Action<bool, string?> completion);
    void SwitchPlayback(string address, bool fix, Action<bool, string?> completion);
    void SetPlaybackPinned(bool pinned, Action<bool, string?> completion);
}

public class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
    public void Execute(object? parameter) => _execute();
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
