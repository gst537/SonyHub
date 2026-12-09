using SonyHub.Logic;
using Xunit;

namespace SonyHub.Tests;

public class DiagnosticsTests
{
    private const string RfcommFailure =
        "Failed to open Sony RFCOMM channel (v1=10060, v2=10060). Ensure headphones are connected and no phone companion app holds the control channel.";

    private static HeadphonesViewModel NewViewModel(FakeBridge bridge) =>
        new(bridge, new InlineDispatcher(), new MemorySettingsStore(), enableTimers: false);

    [Theory]
    [InlineData("No Bluetooth radios were found - is your adapter connected?", "Turn on Bluetooth")]
    [InlineData(RfcommFailure, "Sony Sound Connect")]
    public void KnownConnectionErrors_BecomeAdvice_WithoutJargon(string raw, string advice)
    {
        string shown = HeadphonesViewModel.FormatErrorMessage(raw);

        Assert.Contains(advice, shown);
        Assert.DoesNotContain("RFCOMM", shown);
    }

    [Fact]
    public void OtherErrors_AreShownAsTheyAre()
    {
        const string raw = "No paired Sony headset found. Pair your headphones in Windows Bluetooth settings first.";

        Assert.Equal(raw, HeadphonesViewModel.FormatErrorMessage(raw));
    }

    [Fact]
    public void Report_KeepsTheRawErrorThatTheFriendlyMessageHides()
    {
        var vm = NewViewModel(new FakeBridge { ConnectError = RfcommFailure });

        vm.ConnectPreferred();

        Assert.NotNull(vm.ErrorMessage);
        Assert.DoesNotContain("10060", vm.ErrorMessage); // the user sees advice...
        string report = vm.BuildDiagnosticsReport("1.2.3", "Windows test");
        Assert.Contains("v1=10060", report);             // ...support still gets the Windows error codes
        Assert.Contains("Connected: no", report);
    }

    [Fact]
    public void Report_DescribesTheDevice_ButNotItsBluetoothAddress()
    {
        var bridge = new FakeBridge { Diagnostics = "T1 d0 d1 01 -> d1 d1 00" };
        bridge.State = bridge.State with { HasFirmware = true, Firmware = "3.1.5", HasCodec = true, Codec = "LDAC" };
        var vm = NewViewModel(bridge);
        vm.ConnectPreferred(); // the fake's address is AA:BB:CC:DD:EE:01

        string report = vm.BuildDiagnosticsReport("1.2.3", "Windows test 10.0.26100 Arm64");

        Assert.Contains("1.2.3", report);
        Assert.Contains("Windows test 10.0.26100 Arm64", report);
        Assert.Contains("WH-1000XM6", report);
        Assert.Contains("v2", report);
        Assert.Contains("3.1.5", report);
        Assert.Contains("LDAC", report);
        Assert.Contains("T1 d0 d1 01 -> d1 d1 00", report); // the protocol log, which is what support needs
        Assert.DoesNotContain("AA:BB:CC:DD:EE:01", report);
        Assert.Contains("Bluetooth addresses", report);     // warns that the log can name other paired devices
    }
}
