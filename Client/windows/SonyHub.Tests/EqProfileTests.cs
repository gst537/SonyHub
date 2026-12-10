using SonyHub.Logic;
using Xunit;

namespace SonyHub.Tests;

public class EqProfileTests
{
    private static (HeadphonesViewModel Vm, MemorySettingsStore Store) ConnectedViewModel()
    {
        var store = new MemorySettingsStore();
        var vm = new HeadphonesViewModel(new FakeBridge(), new InlineDispatcher(), store, enableTimers: false);
        vm.ConnectPreferred(); // the fake is a ten-band WH-1000XM6
        return (vm, store);
    }

    [Fact]
    public void SavedCurve_CanBeDeleted_AndStaysDeletedAfterARestart()
    {
        var (vm, store) = ConnectedViewModel();
        vm.SetEqBand(2, 10, debounce: false);
        vm.SaveCustomProfile("Late Night");
        Assert.True(vm.CanDeleteActiveEqProfile);
        Assert.Contains(store.Data.CustomEqProfiles, p => p.Name == "Late Night"); // really saved

        vm.DeleteCustomProfile("Late Night");

        Assert.DoesNotContain(vm.EqProfiles, p => p.Name == "Late Night");
        Assert.Empty(store.Data.CustomEqProfiles); // what a restarted app would load
        Assert.Equal("", vm.ActiveEqProfileName);
        Assert.False(vm.CanDeleteActiveEqProfile);
    }

    [Fact]
    public void BuiltInCurve_CannotBeDeleted()
    {
        var (vm, _) = ConnectedViewModel();
        vm.ApplyProfile(vm.EqProfiles.First(p => p.Name == "Cinema"));

        Assert.Equal("Cinema", vm.ActiveEqProfileName);
        Assert.False(vm.CanDeleteActiveEqProfile);
    }

    [Fact]
    public void DeletingASavedCurveThatSharesABuiltInName_BringsTheBuiltInBack()
    {
        var (vm, _) = ConnectedViewModel();
        vm.SetEqBand(2, 11, debounce: false);
        vm.SaveCustomProfile("Cinema"); // the user's own "Cinema" now hides the built-in one
        Assert.True(vm.CanDeleteActiveEqProfile);
        Assert.False(vm.EqProfiles.Single(p => p.Name == "Cinema").IsBuiltIn);

        vm.DeleteCustomProfile("Cinema");

        Assert.True(vm.EqProfiles.Single(p => p.Name == "Cinema").IsBuiltIn);
    }
}
