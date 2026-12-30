using System.Net;

namespace Rhythmia.Commands;

public sealed class AvatarDownloader : IDisposable
{
    private const int MaxBytes = 1024 * 1024;
    private readonly HttpClient http;

    public AvatarDownloader(HttpMessageHandler? handler = null)
    {
        http = new HttpClient(handler ?? new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            Credentials = null,
            AutomaticDecompression = DecompressionMethods.None
        }) { Timeout = TimeSpan.FromSeconds(5) };
    }

    public static bool IsAllowed(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        string.Equals(uri.IdnHost, "a.ppy.sh", StringComparison.OrdinalIgnoreCase) &&
        uri.Port == 443 && string.IsNullOrEmpty(uri.UserInfo);

    public Task<byte[]?> DownloadAsync(string? url) =>
        IsAllowed(url) ? DownloadImageAsync(url!) : Task.FromResult<byte[]?>(null);

    public Task<byte[]?> DownloadAvatarAsync(long? userId) =>
        userId is > 0 ? DownloadAsync($"https://a.ppy.sh/{userId.Value}") : Task.FromResult<byte[]?>(null);

    public Task<byte[]?> DownloadBeatmapCoverAsync(long? setId) => DownloadCoverAsync(setId, "list@2x");

    /// <summary>The wide version, for covers that span a whole card.</summary>
    public Task<byte[]?> DownloadBeatmapBannerAsync(long? setId) => DownloadCoverAsync(setId, "cover@2x");

    private async Task<byte[]?> DownloadCoverAsync(long? setId, string variant)
    {
        if (setId is null or <= 0) return null;
        var image = await DownloadImageAsync($"https://assets.ppy.sh/beatmaps/{setId.Value}/covers/{variant}.jpg");
        if (image is null)
            Console.Error.WriteLine($"Capa do beatmapset {setId.Value} indisponível.");
        return image;
    }

    private async Task<byte[]?> DownloadImageAsync(string url)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxBytes ||
                response.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true)
                return null;
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var output = new MemoryStream();
            var buffer = new byte[8192];
            int count;
            while ((count = await input.ReadAsync(buffer, timeout.Token)) > 0)
            {
                if (output.Length + count > MaxBytes) return null;
                output.Write(buffer, 0, count);
            }
            return output.Length == 0 ? null : output.ToArray();
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or IOException)
        {
            return null;
        }
    }

    public void Dispose() => http.Dispose();
}
