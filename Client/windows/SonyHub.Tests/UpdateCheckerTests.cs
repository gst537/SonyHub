using SonyHub.Logic;
using Xunit;

namespace SonyHub.Tests;

public class UpdateCheckerTests
{
    private const string Page = "https://github.com/gst537/SonyHub/releases/tag/";

    private static string Release(string tag, bool prerelease = false, bool draft = false, string? url = null) =>
        $$"""{"tag_name":"{{tag}}","html_url":"{{url ?? Page + tag}}","prerelease":{{prerelease.ToString().ToLower()}},"draft":{{draft.ToString().ToLower()}}}""";

    [Theory]
    [InlineData("v1.3.0", "1.2.0", true)]
    [InlineData("v1.2.1", "1.2.0.0", true)]
    [InlineData("v1.2", "1.1.9", true)]
    [InlineData("v1.2.0", "1.2.0", false)]
    [InlineData("v1.2", "1.2.0.0", false)]   // "1.2" and "1.2.0.0" are the same release
    [InlineData("v1.1.0", "1.2.0", false)]
    public void OffersOnlyStrictlyNewerReleases(string tag, string running, bool expectBanner)
    {
        var found = UpdateChecker.FindNewer(Release(tag), Version.Parse(running));

        Assert.Equal(expectBanner, found is not null);
        if (expectBanner) Assert.Equal(tag, found!.Value.Tag);
    }

    [Fact]
    public void DevBuilds_NeverGetABanner() =>
        Assert.Null(UpdateChecker.FindNewer(Release("v9.0.0"), new Version(0, 0, 0, 0)));

    [Fact]
    public void PrereleasesAndDrafts_AreIgnored()
    {
        Assert.Null(UpdateChecker.FindNewer(Release("v9.0.0", prerelease: true), new Version(1, 0, 0)));
        Assert.Null(UpdateChecker.FindNewer(Release("v9.0.0", draft: true), new Version(1, 0, 0)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"tag_name":"nightly","html_url":"https://github.com/gst537/SonyHub/releases/tag/nightly"}""")]
    public void Garbage_MeansNoBanner_NotACrash(string json) =>
        Assert.Null(UpdateChecker.FindNewer(json, new Version(1, 0, 0)));

    [Fact]
    public void LinksOutsideTheProjectRepo_AreRefused() =>
        Assert.Null(UpdateChecker.FindNewer(Release("v9.0.0", url: "https://evil.example/download"), new Version(1, 0, 0)));

    private static HeadphonesViewModel NewViewModel() =>
        new(new FakeBridge(), new InlineDispatcher(), new MemorySettingsStore(), enableTimers: false);

    [Fact]
    public async Task ViewModel_ExposesTheNewerRelease_AndNotifies()
    {
        var vm = NewViewModel();
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        await vm.CheckForUpdateAsync(new Version(1, 0, 0), _ => Task.FromResult(Release("v1.1.0")));

        Assert.Equal("v1.1.0", vm.UpdateTag);
        Assert.Equal(Page + "v1.1.0", vm.UpdateUrl);
        Assert.Contains(nameof(HeadphonesViewModel.UpdateTag), raised);
    }

    [Fact]
    public async Task ViewModel_StaysQuiet_WhenTheNetworkFails()
    {
        var vm = NewViewModel();

        await vm.CheckForUpdateAsync(new Version(1, 0, 0), _ => throw new HttpRequestException("offline"));

        Assert.Null(vm.UpdateTag);
        Assert.Null(vm.ErrorMessage);
    }
}
