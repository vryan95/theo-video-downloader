using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VideoDownloader.Services;

public sealed record GitHubAsset(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("browser_download_url")] string DownloadUrl,
    [property: JsonPropertyName("size")] long Size);

public sealed record GitHubRelease(
    [property: JsonPropertyName("tag_name")] string TagName,
    [property: JsonPropertyName("assets")] List<GitHubAsset> Assets);

[JsonSerializable(typeof(GitHubRelease))]
internal partial class GitHubJsonContext : JsonSerializerContext;

/// <summary>Minimal client for "latest release" lookups and file downloads from GitHub.</summary>
public static class GitHubReleases
{
    public static HttpClient Http { get; } = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("VideoDownloader", AppInfo.Version));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return http;
    }

    public static async Task<GitHubRelease> GetLatestAsync(string ownerRepo, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await using var stream = await Http.GetStreamAsync($"https://api.github.com/repos/{ownerRepo}/releases/latest", timeout.Token);
        return await JsonSerializer.DeserializeAsync(stream, GitHubJsonContext.Default.GitHubRelease, timeout.Token)
               ?? throw new InvalidDataException("Empty release response");
    }

    /// <summary>Downloads to a temp file next to <paramref name="destination"/> and moves it into place when complete.</summary>
    public static async Task DownloadFileAsync(string url, string destination, IProgress<double>? progress, CancellationToken ct)
    {
        var tmp = destination + ".part";
        using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? -1;
            await using var src = await response.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(tmp);
            var buffer = new byte[81920];
            long read = 0;
            int n;
            while ((n = await src.ReadAsync(buffer, ct)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n), ct);
                read += n;
                if (total > 0) progress?.Report((double)read / total);
            }
        }
        File.Move(tmp, destination, overwrite: true);
    }
}
