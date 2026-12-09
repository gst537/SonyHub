using System.Text.Json;

namespace SonyHub.Logic;

/// <summary>Reads GitHub's "latest release" JSON and says whether it is newer than the running build.</summary>
public static class UpdateChecker
{
    public const string LatestReleaseApi = "https://api.github.com/repos/gst537/SonyHub/releases/latest";

    /// <returns>(tag, page url) when a newer stable release exists; null otherwise, including on any malformed input.</returns>
    public static (string Tag, string Url)? FindNewer(string json, Version current)
    {
        // Dev builds are stamped 0.0.0 (only tag builds get a real version): never nag those.
        if (current.Major == 0 && current.Minor == 0) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("draft", out var d) && d.GetBoolean()) return null;
            if (root.TryGetProperty("prerelease", out var p) && p.GetBoolean()) return null;
            string? tag = root.GetProperty("tag_name").GetString();
            string? url = root.GetProperty("html_url").GetString();
            if (tag is null || url is null) return null;
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest)) return null;
            // Only offer https links to the project's own GitHub pages.
            if (!url.StartsWith("https://github.com/gst537/SonyHub/", StringComparison.Ordinal)) return null;
            return latest > current ? (tag, url) : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }
}
