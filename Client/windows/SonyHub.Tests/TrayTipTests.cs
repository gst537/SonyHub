using SonyHub.Logic;
using Xunit;

namespace SonyHub.Tests;

public class TrayTipTests
{
    private static HeadphonesViewModel NewViewModel(MemorySettingsStore store) =>
        new(new FakeBridge(), new InlineDispatcher(), store, enableTimers: false);

    [Fact]
    public void TipShowsOnFirstRun_AndStaysDismissedAfterRestart()
    {
        var store = new MemorySettingsStore();
        var first = NewViewModel(store);
        var raised = new List<string?>();
        first.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        Assert.True(first.ShowTrayTip);

        first.DismissTrayTip();

        Assert.False(first.ShowTrayTip);
        Assert.Contains(nameof(HeadphonesViewModel.ShowTrayTip), raised);
        Assert.False(NewViewModel(store).ShowTrayTip); // a new view model reading the saved JSON
    }

    [Fact]
    public void AppearanceSettings_DefaultToTheBrandLook_AndSurviveASaveLoad()
    {
        var store = new MemorySettingsStore();
        var fresh = store.Load();
        Assert.Equal("midnight", fresh.Theme);
        Assert.Equal("solid", fresh.Material);
        Assert.False(fresh.NotifyOnConnect);

        fresh.Theme = "light";
        fresh.Material = "mica";
        fresh.NotifyOnConnect = true;
        store.Save(fresh);

        var again = store.Load();
        Assert.Equal(("light", "mica", true), (again.Theme, again.Material, again.NotifyOnConnect));
    }
}
