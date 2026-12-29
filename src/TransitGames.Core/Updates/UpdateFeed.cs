using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace TransitGames.Core.Updates;

/// <summary>
/// Looks for new versions of the app and downloads them. The package needs no trust of its own: Android installs it
/// only when it is signed with the same key as the app. The checksum finds broken downloads.
/// </summary>
public sealed class UpdateFeed(HttpClient http, Uri latestRelease)
{
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(15);

    /// <returns>The newest release when it is newer than <paramref name="installed"/>, otherwise null.</returns>
    /// <exception cref="HttpRequestException">The feed cannot be reached.</exception>
    public async Task<AppRelease?> FindNewerAsync(Version installed, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(CheckTimeout);
        using var request = Request(latestRelease);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        try
        {
            using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null; // nothing has been released yet
            }

            response.EnsureSuccessStatusCode();
            var release = AppRelease.Parse(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
            return release is not null && release.Version > AppRelease.ParseVersion(installed.ToString()) && release.Package.Scheme == latestRelease.Scheme
                ? release
                : null;
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException("The update check timed out.", ex);
        }
    }

    /// <summary>Downloads the package to <paramref name="path"/>, which exists only when it is complete.</summary>
    /// <param name="progress">From 0 to 1.</param>
    /// <exception cref="HttpRequestException">The download failed.</exception>
    /// <exception cref="InvalidDataException">The file is not the released one.</exception>
    public async Task DownloadAsync(AppRelease release, string path, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var part = path + ".part";
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long received = 0, reported = 0;
        using (var request = Request(release.Package))
        using (var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var file = File.Create(part);
            var buffer = new byte[128 * 1024];
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                received += read;
                if (release.Size > 0 && Math.Min(100, received * 100 / release.Size) is var percent && percent > reported)
                {
                    // Not after every read: the network gives small pieces and the screen would be busy only with this.
                    reported = percent;
                    progress?.Report(percent / 100.0);
                }
            }
        }

        if (release.Size > 0 && received != release.Size
            || release.Sha256 is { } expected && Convert.ToHexStringLower(hash.GetHashAndReset()) != expected)
        {
            File.Delete(part);
            throw new InvalidDataException("The downloaded update is damaged.");
        }

        File.Move(part, path, overwrite: true);
    }

    private static HttpRequestMessage Request(Uri uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("TransitGames", null)); // GitHub refuses requests without one
        return request;
    }
}
