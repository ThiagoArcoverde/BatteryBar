using System.Net.Http;
using System.Text;
using BatteryBar.Core.Updates;

namespace BatteryBar.Infrastructure;

/// <summary>Reads the latest release from GitHub. The only network access of the app.</summary>
internal sealed class GitHubReleaseSource : IReleaseSource
{
    private const int MaxReleaseBytes = 1024 * 1024;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);

    // Created on the first request: with the automatic check off the network stack is never loaded.
    private readonly Lazy<HttpClient> _client;

    /// <param name="version">Sent in the User-Agent, which GitHub requires. Nothing else identifies the user.</param>
    public GitHubReleaseSource(string version) => _client = new Lazy<HttpClient>(() => CreateClient(version));

    public async Task<Release?> GetLatestAsync(CancellationToken cancellationToken)
    {
        try
        {
            var body = await _client.Value.GetByteArrayAsync(ReleaseFeed.LatestReleaseUrl, cancellationToken);
            return Release.Parse(Encoding.UTF8.GetString(body));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or FormatException ||
                                   (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new ReleaseSourceException("The latest release could not be read.", ex);
        }
    }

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
