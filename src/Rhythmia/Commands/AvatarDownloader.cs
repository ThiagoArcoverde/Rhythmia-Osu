using System.Globalization;
using System.Net;
using Rhythmia.Persistence;

namespace Rhythmia.Commands;

public sealed class AvatarDownloader : IDisposable
{
    private const int MaxBytes = 1024 * 1024;
    private readonly HttpClient http;
    private readonly ImageCache? cache;

    public AvatarDownloader(HttpMessageHandler? handler = null, ImageCache? cache = null)
    {
        this.cache = cache;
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

    public async Task<byte[]?> DownloadAsync(string? url)
    {
        if (!IsAllowed(url)) return null;
        // Only plain https://a.ppy.sh/{user id} addresses identify a player.
        if (cache is null || !long.TryParse(new Uri(url!).AbsolutePath.Trim('/'), NumberStyles.None,
            CultureInfo.InvariantCulture, out var userId))
            return await DownloadImageAsync(url!);
        var (saved, fresh) = cache.ReadAvatar(userId);
        if (fresh) return saved;
        var image = await DownloadImageAsync(url!);
        if (image is null) return saved;
        cache.SaveAvatar(userId, image);
        return image;
    }

    public Task<byte[]?> DownloadAvatarAsync(long? userId) =>
        userId is > 0 ? DownloadAsync($"https://a.ppy.sh/{userId.Value}") : Task.FromResult<byte[]?>(null);

    public Task<byte[]?> DownloadBeatmapCoverAsync(long? setId) => DownloadCoverAsync(setId, "list");

    /// <summary>The wide version, for covers that span a whole card.</summary>
    public Task<byte[]?> DownloadBeatmapBannerAsync(long? setId) => DownloadCoverAsync(setId, "cover");

    private async Task<byte[]?> DownloadCoverAsync(long? setId, string variant)
    {
        if (setId is null or <= 0) return null;
        if (cache?.ReadCover(setId.Value, variant) is { } saved) return saved;
        var image = await DownloadImageAsync($"https://assets.ppy.sh/beatmaps/{setId.Value}/covers/{variant}@2x.jpg");
        if (image is not null)
            cache?.SaveCover(setId.Value, variant, image);
        else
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
