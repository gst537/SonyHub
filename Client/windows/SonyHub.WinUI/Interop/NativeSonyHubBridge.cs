using System.Runtime.InteropServices;
using System.Text;
using SonyHub.Logic;

namespace SonyHub.WinUI.Interop;

internal sealed unsafe class NativeSonyHubBridge : ISonyHubBridge
{
    private const string DllName = "SonyHubCore.dll";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void NativeCallback(ulong requestId, [MarshalAs(UnmanagedType.I1)] bool ok, IntPtr errorUtf8, IntPtr userData);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeDeviceEntry
    {
        public fixed byte Name[128];
        public fixed byte Mac[32];
        [MarshalAs(UnmanagedType.I1)] public bool Connected;
        [MarshalAs(UnmanagedType.I1)] public bool LooksLikeSony;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePairedDevice
    {
        public fixed byte Name[128];
        public fixed byte Address[32];
        public int Slot;
        public int ClassOfDevice;
        [MarshalAs(UnmanagedType.I1)] public bool Playback;
        [MarshalAs(UnmanagedType.I1)] public bool IsThisPc;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeStateSnapshot
    {
        [MarshalAs(UnmanagedType.I1)] public bool Connected;
        public fixed byte DeviceName[128];
        public fixed byte DeviceMac[32];
        public fixed byte ProtocolVersion[8];

        [MarshalAs(UnmanagedType.I1)] public bool SupportsVpt;
        public int VptPreset;
        public int MaxAmbientLevel;

        public int Mode;
        public int AmbientLevel;
        [MarshalAs(UnmanagedType.I1)] public bool FocusOnVoice;
        [MarshalAs(UnmanagedType.I1)] public bool FocusOnVoiceAvailable;

        public int BatteryLevel;
        [MarshalAs(UnmanagedType.I1)] public bool BatteryCharging;
        [MarshalAs(UnmanagedType.I1)] public bool HasDualBattery;
        public int BatteryLeft;
        public int BatteryRight;
        public int BatteryCase;
        [MarshalAs(UnmanagedType.I1)] public bool BatteryLeftCharging;
        [MarshalAs(UnmanagedType.I1)] public bool BatteryRightCharging;
        [MarshalAs(UnmanagedType.I1)] public bool BatteryCaseCharging;

        public int EqPreset;
        [MarshalAs(UnmanagedType.I1)] public bool SupportsEqualizer;
        public int ClearBass;
        public int EqualizerBandCount;
        [MarshalAs(UnmanagedType.I1)] public bool TenBandEqualizer;
        public fixed int EqBands[10];

        [MarshalAs(UnmanagedType.I1)] public bool SupportsDsee;
        [MarshalAs(UnmanagedType.I1)] public bool Dsee;

        [MarshalAs(UnmanagedType.I1)] public bool SupportsListeningMode;
        [MarshalAs(UnmanagedType.I1)] public bool HasBgm;
        [MarshalAs(UnmanagedType.I1)] public bool BgmEnabled;
        public int BgmRoomSize;
        [MarshalAs(UnmanagedType.I1)] public bool HasCinema;
        [MarshalAs(UnmanagedType.I1)] public bool CinemaEnabled;

        [MarshalAs(UnmanagedType.I1)] public bool HasAutoPowerOff;
        public int AutoPowerOff;
        [MarshalAs(UnmanagedType.I1)] public bool HasFirmware;
        public fixed byte Firmware[64];
        [MarshalAs(UnmanagedType.I1)] public bool HasCodec;
        public fixed byte Codec[32];
        [MarshalAs(UnmanagedType.I1)] public bool HasSpeakToChat;
        [MarshalAs(UnmanagedType.I1)] public bool SpeakToChat;
        [MarshalAs(UnmanagedType.I1)] public bool HasAdaptiveVolume;
        [MarshalAs(UnmanagedType.I1)] public bool AdaptiveVolume;

        [MarshalAs(UnmanagedType.I1)] public bool HasPairedDevices;
        public int PairedDeviceCount;
        // Reserved inline block matching SonyHubPairedDevice[8] in SonyHubCoreBridge.h (8 * 172 bytes).
        public fixed byte PairedDevicesRaw[8 * 172];
        [MarshalAs(UnmanagedType.I1)] public bool HasPlaybackPinState;
        [MarshalAs(UnmanagedType.I1)] public bool PlaybackPinned;
        [MarshalAs(UnmanagedType.I1)] public bool HasMultipointSetting;
        [MarshalAs(UnmanagedType.I1)] public bool MultipointEnabled;
    }

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sonyhub_create(int useMock);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern void sonyhub_destroy(IntPtr handle);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern void sonyhub_set_callback(IntPtr handle, NativeCallback? cb, IntPtr userData);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool sonyhub_is_connected(IntPtr handle);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool sonyhub_is_system_sony_connected(IntPtr handle);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int sonyhub_get_devices(IntPtr handle, NativeDeviceEntry* outDevices, int maxCount);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern void sonyhub_get_state(IntPtr handle, NativeStateSnapshot* outState);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool sonyhub_get_paired_device(IntPtr handle, int index, NativePairedDevice* outDevice);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern int sonyhub_get_multipoint_diagnostics(IntPtr handle, byte* outBuf, int bufLen);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_connect_preferred(IntPtr handle);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_connect_device(IntPtr handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string mac, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern void sonyhub_disconnect(IntPtr handle);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_refresh_status(IntPtr handle);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_refresh_dynamic(IntPtr handle);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_refresh_multipoint(IntPtr handle);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_refresh_listening_mode(IntPtr handle);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_apply_mode(IntPtr handle, int mode, int level, [MarshalAs(UnmanagedType.I1)] bool focusVoice);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_set_eq_preset(IntPtr handle, int preset);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_set_custom_eq(IntPtr handle, int clearBass, int* bands, int bandCount);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_set_dsee(IntPtr handle, [MarshalAs(UnmanagedType.I1)] bool enabled);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_set_vpt_preset(IntPtr handle, int preset);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_set_listening_mode(IntPtr handle, [MarshalAs(UnmanagedType.I1)] bool bgmEnabled, [MarshalAs(UnmanagedType.I1)] bool cinemaEnabled, int roomSize);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_set_auto_power_off(IntPtr handle, int index);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_set_speak_to_chat(IntPtr handle, [MarshalAs(UnmanagedType.I1)] bool enabled);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_set_adaptive_volume(IntPtr handle, [MarshalAs(UnmanagedType.I1)] bool enabled);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_set_multipoint(IntPtr handle, [MarshalAs(UnmanagedType.I1)] bool enabled);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_switch_playback(IntPtr handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string address, [MarshalAs(UnmanagedType.I1)] bool fix);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong sonyhub_set_playback_pinned(IntPtr handle, [MarshalAs(UnmanagedType.I1)] bool pinned);

    private IntPtr _handle;
    private readonly NativeCallback _callbackDelegate;
    private readonly object _pendingLock = new();
    private readonly Dictionary<ulong, Action<bool, string?>> _pendingRequests = new();
    private Action<bool>? _statusProgressCallback;
    private ulong _activeStatusRequestId;

    public NativeSonyHubBridge(bool useMock)
    {
        if (sizeof(NativePairedDevice) != 172)
        {
            throw new InvalidOperationException($"Unexpected NativePairedDevice size: {sizeof(NativePairedDevice)}");
        }
        if (sizeof(NativeStateSnapshot) != 1784)
        {
            throw new InvalidOperationException($"Unexpected NativeStateSnapshot size: {sizeof(NativeStateSnapshot)}");
        }
        _handle = sonyhub_create(useMock ? 1 : 0);
        _callbackDelegate = OnNativeCallback;
        sonyhub_set_callback(_handle, _callbackDelegate, IntPtr.Zero);
    }

    public bool IsConnected => _handle != IntPtr.Zero && sonyhub_is_connected(_handle);
    public bool IsSystemSonyConnected => _handle != IntPtr.Zero && sonyhub_is_system_sony_connected(_handle);

    private void OnNativeCallback(ulong requestId, bool ok, IntPtr errorUtf8, IntPtr userData)
    {
        string? err = errorUtf8 != IntPtr.Zero ? Marshal.PtrToStringUTF8(errorUtf8) : null;
        if (requestId == 0)
        {
            Action<bool>? progress;
            lock (_pendingLock) progress = _statusProgressCallback;
            progress?.Invoke(false);
            return;
        }

        Action<bool, string?>? completion = null;
        Action<bool>? statusDone = null;
        lock (_pendingLock)
        {
            if (_pendingRequests.Remove(requestId, out completion) && requestId == _activeStatusRequestId)
            {
                statusDone = _statusProgressCallback;
                _statusProgressCallback = null;
                _activeStatusRequestId = 0;
            }
        }
        statusDone?.Invoke(true);
        completion?.Invoke(ok, err);
    }

    private void EnqueueAndTrack(Func<ulong> enqueue, Action<bool, string?> completion)
    {
        ulong requestId;
        lock (_pendingLock)
        {
            requestId = enqueue();
            if (requestId != 0)
            {
                _pendingRequests[requestId] = completion;
            }
        }
        if (requestId == 0)
        {
            completion(false, "Request failed to enqueue.");
        }
    }

    public IReadOnlyList<DeviceEntry> GetDevices()
    {
        if (_handle == IntPtr.Zero) return Array.Empty<DeviceEntry>();
        var buffer = new NativeDeviceEntry[16];
        int count;
        fixed (NativeDeviceEntry* ptr = buffer)
        {
            count = sonyhub_get_devices(_handle, ptr, buffer.Length);
        }
        var list = new List<DeviceEntry>(count);
        for (int i = 0; i < count; i++)
        {
            fixed (byte* namePtr = buffer[i].Name)
            fixed (byte* macPtr = buffer[i].Mac)
            {
                list.Add(new DeviceEntry(
                    ReadFixedUtf8(namePtr, 128),
                    ReadFixedUtf8(macPtr, 32),
                    buffer[i].Connected,
                    buffer[i].LooksLikeSony));
            }
        }
        return list;
    }

    public DeviceStateSnapshot GetState()
    {
        if (_handle == IntPtr.Zero) return new DeviceStateSnapshot();
        NativeStateSnapshot st;
        sonyhub_get_state(_handle, &st);

        int bandCount = Math.Clamp(st.EqualizerBandCount, 0, 10);
        var bands = new int[bandCount];
        for (int i = 0; i < bandCount; i++) bands[i] = st.EqBands[i];

        var paired = new List<PairedDeviceInfo>(Math.Clamp(st.PairedDeviceCount, 0, 8));
        for (int i = 0; i < st.PairedDeviceCount && i < 8; i++)
        {
            NativePairedDevice pd;
            if (sonyhub_get_paired_device(_handle, i, &pd))
            {
                paired.Add(new PairedDeviceInfo(
                    ReadFixedUtf8(pd.Name, 128),
                    ReadFixedUtf8(pd.Address, 32),
                    pd.Slot,
                    pd.ClassOfDevice,
                    pd.Playback,
                    pd.IsThisPc));
            }
        }

        return new DeviceStateSnapshot
        {
            Connected = st.Connected,
            DeviceName = ReadFixedUtf8(st.DeviceName, 128),
            DeviceMac = ReadFixedUtf8(st.DeviceMac, 32),
            ProtocolVersion = ReadFixedUtf8(st.ProtocolVersion, 8),
            SupportsVpt = st.SupportsVpt,
            VptPreset = st.VptPreset,
            MaxAmbientLevel = st.MaxAmbientLevel,
            Mode = (AmbientMode)st.Mode,
            AmbientLevel = st.AmbientLevel,
            FocusOnVoice = st.FocusOnVoice,
            FocusOnVoiceAvailable = st.FocusOnVoiceAvailable,
            BatteryLevel = st.BatteryLevel,
            BatteryCharging = st.BatteryCharging,
            HasDualBattery = st.HasDualBattery,
            BatteryLeft = st.BatteryLeft,
            BatteryRight = st.BatteryRight,
            BatteryCase = st.BatteryCase,
            BatteryLeftCharging = st.BatteryLeftCharging,
            BatteryRightCharging = st.BatteryRightCharging,
            BatteryCaseCharging = st.BatteryCaseCharging,
            EqPreset = st.EqPreset,
            SupportsEqualizer = st.SupportsEqualizer,
            ClearBass = st.ClearBass,
            EqualizerBandCount = bandCount,
            TenBandEqualizer = st.TenBandEqualizer,
            EqBands = bands,
            SupportsDsee = st.SupportsDsee,
            Dsee = st.Dsee,
            SupportsListeningMode = st.SupportsListeningMode,
            HasBgm = st.HasBgm,
            BgmEnabled = st.BgmEnabled,
            BgmRoomSize = st.BgmRoomSize,
            HasCinema = st.HasCinema,
            CinemaEnabled = st.CinemaEnabled,
            HasAutoPowerOff = st.HasAutoPowerOff,
            AutoPowerOff = st.AutoPowerOff,
            HasFirmware = st.HasFirmware,
            Firmware = ReadFixedUtf8(st.Firmware, 64),
            HasCodec = st.HasCodec,
            Codec = ReadFixedUtf8(st.Codec, 32),
            HasSpeakToChat = st.HasSpeakToChat,
            SpeakToChat = st.SpeakToChat,
            HasAdaptiveVolume = st.HasAdaptiveVolume,
            AdaptiveVolume = st.AdaptiveVolume,
            HasPairedDevices = st.HasPairedDevices,
            PairedDevices = paired,
            HasPlaybackPinState = st.HasPlaybackPinState,
            PlaybackPinned = st.PlaybackPinned,
            HasMultipointSetting = st.HasMultipointSetting,
            MultipointEnabled = st.MultipointEnabled,
        };
    }

    public string GetMultipointDiagnostics()
    {
        if (_handle == IntPtr.Zero) return "";
        byte[] buf = new byte[4096];
        int written;
        fixed (byte* ptr = buf)
        {
            written = sonyhub_get_multipoint_diagnostics(_handle, ptr, buf.Length);
        }
        return written > 0 ? Encoding.UTF8.GetString(buf, 0, written) : "";
    }

    public void ConnectPreferred(Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_connect_preferred(_handle), completion);

    public void ConnectDevice(string mac, string name, Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_connect_device(_handle, mac, name), completion);

    public void Disconnect() => sonyhub_disconnect(_handle);

    public void RefreshStatus(Action<bool> onUpdate)
    {
        lock (_pendingLock)
        {
            _statusProgressCallback = onUpdate;
            ulong req = sonyhub_refresh_status(_handle);
            _activeStatusRequestId = req;
            if (req != 0) _pendingRequests[req] = (_, _) => { };
        }
    }

    public void RefreshDynamic(Action onDone)
        => EnqueueAndTrack(() => sonyhub_refresh_dynamic(_handle), (_, _) => onDone());

    public void RefreshMultipoint(Action onDone)
        => EnqueueAndTrack(() => sonyhub_refresh_multipoint(_handle), (_, _) => onDone());

    public void RefreshListeningMode(Action onDone)
        => EnqueueAndTrack(() => sonyhub_refresh_listening_mode(_handle), (_, _) => onDone());

    public void ApplyMode(AmbientMode mode, int level, bool focusVoice, Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_apply_mode(_handle, (int)mode, level, focusVoice), completion);

    public void SetEqPreset(int preset, Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_set_eq_preset(_handle, preset), completion);

    public void SetCustomEq(int clearBass, IReadOnlyList<int> bands, Action<bool, string?> completion)
    {
        int[] arr = bands.ToArray();
        fixed (int* ptr = arr)
        {
            int* rawPtr = ptr;
            EnqueueAndTrack(() => sonyhub_set_custom_eq(_handle, clearBass, rawPtr, arr.Length), completion);
        }
    }

    public void SetDsee(bool enabled, Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_set_dsee(_handle, enabled), completion);

    public void SetVptPreset(int preset, Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_set_vpt_preset(_handle, preset), completion);

    public void SetListeningMode(bool bgmEnabled, bool cinemaEnabled, int roomSize, Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_set_listening_mode(_handle, bgmEnabled, cinemaEnabled, roomSize), completion);

    public void SetAutoPowerOff(int index, Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_set_auto_power_off(_handle, index), completion);

    public void SetSpeakToChat(bool enabled, Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_set_speak_to_chat(_handle, enabled), completion);

    public void SetAdaptiveVolume(bool enabled, Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_set_adaptive_volume(_handle, enabled), completion);

    public void SetMultipoint(bool enabled, Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_set_multipoint(_handle, enabled), completion);

    public void SwitchPlayback(string address, bool fix, Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_switch_playback(_handle, address, fix), completion);

    public void SetPlaybackPinned(bool pinned, Action<bool, string?> completion)
        => EnqueueAndTrack(() => sonyhub_set_playback_pinned(_handle, pinned), completion);

    private static string ReadFixedUtf8(byte* ptr, int maxBytes)
    {
        int len = 0;
        while (len < maxBytes && ptr[len] != 0) len++;
        return len == 0 ? "" : Encoding.UTF8.GetString(ptr, len);
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero)
        {
            sonyhub_set_callback(_handle, null, IntPtr.Zero);
            sonyhub_destroy(_handle);
            _handle = IntPtr.Zero;
        }
    }
}
