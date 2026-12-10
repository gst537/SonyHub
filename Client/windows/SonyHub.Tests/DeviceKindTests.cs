using SonyHub.Logic;
using Xunit;

namespace SonyHub.Tests;

public class DeviceKindTests
{
    // Class-of-device values as real devices report them: the major class sits in bits 8-12, and the
    // service-class bits above it (audio, telephony, networking...) vary per device and must not matter.
    [Theory]
    [InlineData(0x02010C, DeviceKind.Computer)] // laptop with a networking service bit
    [InlineData(0x5A020C, DeviceKind.Phone)]    // smartphone with telephony + audio + object-transfer bits
    [InlineData(0x240418, DeviceKind.Other)]    // headphones: audio/video major class
    [InlineData(0xFFFFFF, DeviceKind.Other)]    // paired but not connected: the headset reports all ones
    [InlineData(-1, DeviceKind.Other)]          // the headset did not report a class at all
    [InlineData(0, DeviceKind.Other)]
    public void Kind_ComesFromTheMajorDeviceClass(int classOfDevice, DeviceKind expected)
    {
        var device = new PairedDeviceInfo("name", "AA:BB:CC:DD:EE:01", Slot: 1, classOfDevice, Playback: false, IsThisPc: false);

        Assert.Equal(expected, device.Kind);
    }
}
