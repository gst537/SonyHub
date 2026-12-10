using SonyHub.Logic;
using Xunit;

namespace SonyHub.Tests;

internal sealed class InlineDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}

internal sealed class MemorySettingsStore : ISettingsStore
{
    // Round-trips through JSON like the real store, so a test only ever sees what was actually Saved.
    private string _json = System.Text.Json.JsonSerializer.Serialize(new AppSettingsData());
    public AppSettingsData Data => System.Text.Json.JsonSerializer.Deserialize<AppSettingsData>(_json)!;
    public AppSettingsData Load() => Data;
    public void Save(AppSettingsData settings) => _json = System.Text.Json.JsonSerializer.Serialize(settings);
}

internal sealed class FakeBridge : ISonyHubBridge
{
    public bool IsConnected { get; set; }
    public bool IsSystemSonyConnected { get; set; }
    public DeviceStateSnapshot State { get; set; } = new();
    public string Diagnostics { get; set; } = "init 01";

    public List<(AmbientMode Mode, int Level, bool Focus)> SentModes { get; } = new();
    public List<(int ClearBass, int[] Bands)> SentEqs { get; } = new();
    public List<bool> SentSpeakToChats { get; } = new();
    public Action<bool, string?>? DeferredEqCompletion { get; set; }
    public bool DeferEqCompletion { get; set; }
    public Action? DeferredModeCompletion { get; set; }
    public bool DeferModeCompletion { get; set; }

    public DeviceStateSnapshot GetState() => State;
    public IReadOnlyList<DeviceEntry> GetDevices() => Array.Empty<DeviceEntry>();
    public string GetMultipointDiagnostics() => Diagnostics;

    public string? ConnectError { get; set; }

    public void ConnectPreferred(Action<bool, string?> completion)
    {
        if (ConnectError is not null)
        {
            completion(false, ConnectError);
            return;
        }
        IsConnected = true;
        State = State with
        {
            Connected = true,
            DeviceName = "WH-1000XM6",
            DeviceMac = "AA:BB:CC:DD:EE:01",
            ProtocolVersion = "v2",
            TenBandEqualizer = true,
            EqualizerBandCount = 10,
            EqBands = Enumerable.Repeat(6, 10).ToArray(),
            SupportsEqualizer = true,
            HasSpeakToChat = true,
            SpeakToChat = true,
        };
        completion(true, null);
    }

    public void ConnectDevice(string mac, string name, Action<bool, string?> completion) => ConnectPreferred(completion);

    public void Disconnect()
    {
        IsConnected = false;
        State = State with { Connected = false };
    }

    public void RefreshStatus(Action<bool> onUpdate) => onUpdate(true);
    public void RefreshDynamic(Action onDone) => onDone();
    public void RefreshMultipoint(Action onDone) => onDone();
    public void RefreshListeningMode(Action onDone) => onDone();

    public void ApplyMode(AmbientMode mode, int level, bool focusVoice, Action<bool, string?> completion)
    {
        SentModes.Add((mode, level, focusVoice));
        void Land()
        {
            State = State with { Mode = mode, AmbientLevel = level, FocusOnVoice = focusVoice };
            completion(true, null);
        }
        if (DeferModeCompletion)
        {
            // The device has not taken the change yet, so polls keep reporting the old state.
            DeferredModeCompletion = Land;
            return;
        }
        Land();
    }

    public void SetEqPreset(int preset, Action<bool, string?> completion) => completion(true, null);

    public void SetCustomEq(int clearBass, IReadOnlyList<int> bands, Action<bool, string?> completion)
    {
        SentEqs.Add((clearBass, bands.ToArray()));
        if (DeferEqCompletion)
        {
            DeferredEqCompletion = completion;
            return;
        }
        completion(true, null);
    }

    public void SetDsee(bool enabled, Action<bool, string?> completion) => completion(true, null);
    public void SetVptPreset(int preset, Action<bool, string?> completion) => completion(true, null);
    public void SetListeningMode(bool bgmEnabled, bool cinemaEnabled, int roomSize, Action<bool, string?> completion)
    {
        State = State with { BgmEnabled = bgmEnabled, CinemaEnabled = cinemaEnabled, BgmRoomSize = roomSize };
        completion(true, null);
    }

    public void SetAutoPowerOff(int index, Action<bool, string?> completion) => completion(true, null);

    public void SetSpeakToChat(bool enabled, Action<bool, string?> completion)
    {
        SentSpeakToChats.Add(enabled);
        State = State with { SpeakToChat = enabled };
        completion(true, null);
    }

    public void SetAdaptiveVolume(bool enabled, Action<bool, string?> completion) => completion(true, null);
    public void SetMultipoint(bool enabled, Action<bool, string?> completion) => completion(true, null);
    public void SwitchPlayback(string address, bool fix, Action<bool, string?> completion) => completion(true, null);
    public void SetPlaybackPinned(bool pinned, Action<bool, string?> completion) => completion(true, null);
    public void Dispose() { }
}

public class ViewModelTests
{
    [Fact]
    public void ColorwayCatalog_ResolvesModelsAndEarbudsCorrectly()
    {
        Assert.Equal("wh-1000xm6-blue.png", HeadphoneColorwayCatalog.ResolveAssetFileName("WH-1000XM6", null));
        Assert.Equal("wf-1000xm5-black.png", HeadphoneColorwayCatalog.ResolveAssetFileName("LE_WF-1000XM5", null));
        Assert.Equal("wh-ult900n-forest-gray.png", HeadphoneColorwayCatalog.ResolveAssetFileName("ULT WEAR", "forest-gray"));
        Assert.Equal(6, HeadphoneColorwayCatalog.GetColorways("WH-1000XM6").Count);
    }

    [Fact]
    public void ClearBassMath_OffsetsSubBassAndMidBassAndClamps()
    {
        int[] baseBands = { 6, 6, 6, 6, 6, 6, 6, 6, 6, 6 };
        int[] boosted = EqPresetCatalog.ComputeEffectiveTenBandValues(baseBands, 10);
        Assert.Equal(12, boosted[0]); // 6 + 6
        Assert.Equal(10, boosted[1]); // 6 + 4
        Assert.Equal(6, boosted[2]);

        int[] cut = EqPresetCatalog.ComputeEffectiveTenBandValues(new[] { 1, 1, 6, 6, 6, 6, 6, 6, 6, 6 }, -10);
        Assert.Equal(0, cut[0]);
        Assert.Equal(0, cut[1]);
    }

    [Fact]
    public void Connect_DisablesSpeakToChatOnceWhenSafeguardArmed()
    {
        var bridge = new FakeBridge();
        var vm = new HeadphonesViewModel(bridge, new InlineDispatcher(), new MemorySettingsStore(), enableTimers: false);

        vm.ConnectPreferred();

        Assert.Single(bridge.SentSpeakToChats);
        Assert.False(bridge.SentSpeakToChats[0]);
        Assert.False(vm.SpeakToChat);
    }

    [Fact]
    public void EqCoalescing_SendsLatestPendingValuesAfterInFlightCompletes()
    {
        var bridge = new FakeBridge { DeferEqCompletion = true };
        var vm = new HeadphonesViewModel(bridge, new InlineDispatcher(), new MemorySettingsStore(), enableTimers: false);
        vm.ConnectPreferred();

        vm.SetEqBand(2, 8, debounce: false);
        vm.SetEqBand(2, 10, debounce: false);
        vm.SetEqBand(2, 11, debounce: false);

        // Only first request should have gone on the wire while in flight.
        Assert.Single(bridge.SentEqs);
        Assert.Equal(8, bridge.SentEqs[0].Bands[2]);

        bridge.DeferEqCompletion = false;
        bridge.DeferredEqCompletion!(true, null);

        // Coalesced final value (11) should be flushed, skipping intermediate (10).
        Assert.Equal(2, bridge.SentEqs.Count);
        Assert.Equal(11, bridge.SentEqs[1].Bands[2]);
    }

    [Fact]
    public void UnexpectedDisconnect_WhileSystemBtConnected_ShowsPreemptionMessage()
    {
        var bridge = new FakeBridge { IsSystemSonyConnected = true };
        var vm = new HeadphonesViewModel(bridge, new InlineDispatcher(), new MemorySettingsStore(), enableTimers: false);
        vm.ConnectPreferred();

        bridge.IsConnected = false;
        vm.OnWatchdogTick();

        Assert.False(vm.Connected);
        Assert.Contains("Sony Sound Connect", vm.ErrorMessage);
    }

    [Fact]
    public void Sync_DoesNotMoveEqSlidersWhileAnEqEditIsInFlight()
    {
        var bridge = new FakeBridge { DeferEqCompletion = true };
        var vm = new HeadphonesViewModel(bridge, new InlineDispatcher(), new MemorySettingsStore(), enableTimers: false);
        vm.ConnectPreferred();

        vm.SetEqBand(2, 10, debounce: false); // on the wire, not yet confirmed
        vm.SyncFromBridge(); // e.g. a mode change finishing: the snapshot still holds the old curve

        Assert.Equal(10, vm.EqBands[2]);

        bridge.DeferEqCompletion = false;
        bridge.DeferredEqCompletion!(true, null);
        bridge.State = bridge.State with { EqBands = Enumerable.Repeat(7, 10).ToArray() };
        vm.SyncFromBridge(); // write confirmed: the snapshot is trusted again
        Assert.Equal(7, vm.EqBands[2]);
    }

    [Fact]
    public void DynamicPoll_DoesNotRevertAModeChangeStillInFlight()
    {
        var bridge = new FakeBridge();
        var vm = new HeadphonesViewModel(bridge, new InlineDispatcher(), new MemorySettingsStore(), enableTimers: false);
        vm.ConnectPreferred();
        bridge.State = bridge.State with { Mode = AmbientMode.NoiseCanceling, AmbientLevel = 0 };
        vm.SyncFromBridge();

        bridge.DeferModeCompletion = true;
        vm.SetMode(AmbientMode.AmbientSound);
        vm.OnDynamicTick(); // stale poll: the device still reports Noise Canceling

        Assert.Equal(AmbientMode.AmbientSound, vm.Mode);

        bridge.DeferModeCompletion = false;
        bridge.DeferredModeCompletion!();
        Assert.Equal(AmbientMode.AmbientSound, vm.Mode);

        bridge.State = bridge.State with { Mode = AmbientMode.Off }; // changed on the headphones' own button
        vm.OnDynamicTick();
        Assert.Equal(AmbientMode.Off, vm.Mode);
    }

    [Fact]
    public void ListeningMode_BgmOrCinema_LocksEqualizer()
    {
        var bridge = new FakeBridge();
        bridge.State = bridge.State with { SupportsListeningMode = true, HasBgm = true, HasCinema = true };
        var vm = new HeadphonesViewModel(bridge, new InlineDispatcher(), new MemorySettingsStore(), enableTimers: false);
        vm.ConnectPreferred();

        Assert.False(vm.IsEqualizerLockedByListeningMode);
        vm.SetListeningMode(ListeningMode.Cinema);
        Assert.True(vm.IsEqualizerLockedByListeningMode);
        vm.SetListeningMode(ListeningMode.Standard);
        Assert.False(vm.IsEqualizerLockedByListeningMode);
    }
}
