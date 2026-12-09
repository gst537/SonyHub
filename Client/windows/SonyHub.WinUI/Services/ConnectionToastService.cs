using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using SonyHub.Logic;

namespace SonyHub.WinUI.Services;

/// <summary>A Windows toast when the headphones connect (opt-in setting). A toast never steals focus, unlike showing a window.</summary>
internal sealed class ConnectionToastService : IDisposable
{
    private readonly HeadphonesViewModel _vm;
    private bool _wasConnected;
    private bool _registered;

    public ConnectionToastService(HeadphonesViewModel vm)
    {
        _vm = vm;
        _wasConnected = vm.Connected;
        try
        {
            AppNotificationManager.Default.Register();
            _registered = true;
        }
        catch
        {
            // Notifications unavailable (policy, older build): the setting simply does nothing.
        }
        _vm.PropertyChanged += OnChanged;
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(HeadphonesViewModel.Connected)) return;
        bool now = _vm.Connected;
        bool justConnected = now && !_wasConnected;
        _wasConnected = now;
        if (!justConnected || !_registered || !_vm.Settings.NotifyOnConnect) return;
        try
        {
            AppNotificationManager.Default.Show(new AppNotificationBuilder()
                .AddText("Headphones connected")
                .AddText(string.IsNullOrWhiteSpace(_vm.DeviceName) ? "Sony headphones" : _vm.DeviceName)
                .BuildNotification());
        }
        catch { }
    }

    public void Dispose()
    {
        _vm.PropertyChanged -= OnChanged;
        if (!_registered) return;
        try { AppNotificationManager.Default.Unregister(); } catch { }
    }
}
