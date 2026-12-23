using System.Net.Http;
using System.Text;
using BatteryBar.Core.Updates;

namespace BatteryBar.Infrastructure;

/// <summary>Reads and downloads releases from GitHub. The only network access of the app.</summary>
internal sealed class GitHubReleaseSource : IReleaseSource
{
    private const int MaxReleaseBytes = 1024 * 1024;

    /// <summary>For a whole release answer, or for each part of a download: a slow line is fine, a stalled one is not.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);

    // Created on the first request: with the automatic check off the network stack is never loaded.
    private readonly Lazy<HttpClient> _client;

    /// <param name="version">Sent in the User-Agent, which GitHub requires. Nothing else identifies the user.</param>
    public GitHubReleaseSource(string version) => _client = new Lazy<HttpClient>(() => CreateClient(version));

    public Task<Release?> GetLatestAsync(CancellationToken cancellationToken) =>
        GetReleaseAsync(ReleaseFeed.LatestReleaseUrl, cancellationToken);

    public Task<Release?> GetAsync(ReleaseVersion version, CancellationToken cancellationToken) =>
        GetReleaseAsync(ReleaseFeed.ReleaseUrl(version), cancellationToken);

    public async Task DownloadAsync(
        string url, Stream destination, long maxBytes, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        using var stalled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            using var response = await _client.Value.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stalled.Token);
            response.EnsureSuccessStatusCode();
            var length = response.Content.Headers.ContentLength;
            await using var content = await response.Content.ReadAsStreamAsync(stalled.Token);

            var buffer = new byte[81920];
            long total = 0;
            while (true)
            {
                stalled.CancelAfter(RequestTimeout);
                var read = await content.ReadAsync(buffer, stalled.Token);
                if (read == 0)
                {
                    return;
                }

                total += read;
                if (total > maxBytes)
                {
                    throw new ReleaseSourceException("The download is larger than expected.");
                }

                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                if (length > 0)
                {
                    progress?.Report((double)total / length.Value);
                }
            }
        }
        catch (Exception ex) when (IsNetworkFailure(ex, cancellationToken))
        {
            throw new ReleaseSourceException("The download failed.", ex);
        }
    }

    private async Task<Release?> GetReleaseAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            var body = await _client.Value.GetByteArrayAsync(url, cancellationToken);
            return Release.Parse(Encoding.UTF8.GetString(body));
        }
        catch (Exception ex) when (ex is FormatException || IsNetworkFailure(ex, cancellationToken))
        {
            throw new ReleaseSourceException("The release could not be read.", ex);
        }
    }

    private static bool IsNetworkFailure(Exception ex, CancellationToken cancellationToken) =>
        ex is HttpRequestException or IOException ||
        // A timeout, not the caller giving up.
        (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    private static HttpClient CreateClient(string version)
    {
        var client = new HttpClient(new SocketsHttpHandler { UseCookies = false })
        {
            Timeout = RequestTimeout,
            MaxResponseContentBufferSize = MaxReleaseBytes,
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"BatteryBar/{version}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
