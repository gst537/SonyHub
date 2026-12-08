using SonyHub.Logic;
using Windows.Devices.Enumeration;

namespace SonyHub.WinUI.Services;

internal sealed class BluetoothDeviceWatcherService : IDisposable
{
    // Bluetooth Classic Association Endpoint protocol GUID.
    private const string BluetoothClassicAqs =
        "System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\"";

    private static readonly string[] SonyKeywords =
    {
        "wh-", "wf-", "wi-", "mdr-", "xb", "linkbuds", "ult", "sony", "xm6", "xm5", "xm4", "xm3", "1000x"
    };

    private readonly HeadphonesViewModel _viewModel;
    private readonly IUiDispatcher _dispatcher;
    private DeviceWatcher? _watcher;

    public BluetoothDeviceWatcherService(HeadphonesViewModel viewModel, IUiDispatcher dispatcher)
    {
        _viewModel = viewModel;
        _dispatcher = dispatcher;
    }

    public void Start()
    {
        if (_watcher is not null) return;
        try
        {
            string[] properties = { "System.Devices.Aep.IsConnected" };
            _watcher = DeviceInformation.CreateWatcher(
                BluetoothClassicAqs,
                properties,
                DeviceInformationKind.AssociationEndpoint);

            _watcher.Added += OnDeviceAddedOrUpdated;
            _watcher.Updated += OnDeviceUpdated;
            _watcher.Start();
        }
        catch
        {
            // Machines without Bluetooth or restricted environments shouldn't crash startup.
        }
    }

    private void OnDeviceAddedOrUpdated(DeviceWatcher sender, DeviceInformation info)
    {
        if (IsConnectedSonyDevice(info.Name, info.Properties))
        {
            TriggerAutoConnect();
        }
    }

    private void OnDeviceUpdated(DeviceWatcher sender, DeviceInformationUpdate update)
    {
        if (update.Properties.TryGetValue("System.Devices.Aep.IsConnected", out object? val)
            && val is true)
        {
            TriggerAutoConnect();
        }
    }

    private void TriggerAutoConnect()
    {
        // Brief settle delay matching macOS (1s) so Windows finishes RFCOMM SDP registration.
        Task.Delay(1000).ContinueWith(_ => _dispatcher.Post(() => _viewModel.OnSystemBluetoothConnectedHint()));
    }

    private static bool IsConnectedSonyDevice(string? name, IReadOnlyDictionary<string, object> props)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (!props.TryGetValue("System.Devices.Aep.IsConnected", out object? val) || val is not true)
        {
            return false;
        }
        string lower = name.ToLowerInvariant();
        return SonyKeywords.Any(k => lower.Contains(k, StringComparison.Ordinal));
    }

    public void Dispose()
    {
        if (_watcher is null) return;
        try
        {
            if (_watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
            {
                _watcher.Stop();
            }
        }
        catch { }
        _watcher = null;
    }
}
