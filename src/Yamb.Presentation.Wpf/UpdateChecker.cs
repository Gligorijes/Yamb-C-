using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Yamb.Presentation.Wpf;

public enum UpdateCheckStatus
{
    UpToDate,
    Available,
    Failed
}

public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    string? LatestVersion,
    string? ReleaseUrl,
    string? Error);

/// <summary>
/// Optional, read-only version check against the public GitHub release feed.
/// It runs only when the player asks for it and sends no game data.
/// </summary>
public static class UpdateChecker
{
    private const string LatestReleaseUrl = "https://api.github.com/repos/Gligorijes/Yamb-C-/releases/latest";

    private static readonly HttpClient Client = CreateClient();

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await Client.GetAsync(LatestReleaseUrl, cancellationToken);
            response.EnsureSuccessStatusCode();

            var release = await response.Content.ReadFromJsonAsync<GitHubRelease>(cancellationToken);
            if (string.IsNullOrWhiteSpace(release?.TagName))
                return new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, "empty release");

            string latest = release.TagName.TrimStart('v', 'V');
            return IsNewer(latest, BuildInfo.Version)
                ? new UpdateCheckResult(UpdateCheckStatus.Available, latest, release.HtmlUrl, null)
                : new UpdateCheckResult(UpdateCheckStatus.UpToDate, latest, release.HtmlUrl, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, null, null, ex.Message);
        }
    }

    public static bool IsNewer(string candidate, string current)
    {
        if (!Version.TryParse(Normalize(candidate), out var next)) return false;
        if (!Version.TryParse(Normalize(current), out var now)) return false;
        return next > now;
    }

    private static string Normalize(string value)
    {
        string trimmed = value.Trim().TrimStart('v', 'V');
        int suffix = trimmed.IndexOfAny(['-', '+']);
        return suffix >= 0 ? trimmed[..suffix] : trimmed;
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Yamb/{BuildInfo.Version}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    private sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }
    }
}
