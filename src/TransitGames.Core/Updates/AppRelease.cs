using System.Text.Json;

namespace TransitGames.Core.Updates;

/// <summary>A published version of the app.</summary>
/// <param name="Notes">What is new, as written by the author of the release.</param>
/// <param name="Sha256">Checksum of the package in lower-case hex; null when the feed does not give one.</param>
public sealed record AppRelease(Version Version, string Notes, Uri Package, long Size, string? Sha256)
{
    private const string PackageExtension = ".apk";
    private const string DigestPrefix = "sha256:";

    /// <summary>Reads the "latest release" answer of the GitHub API. Null when it has no version number or no package.</summary>
    /// <exception cref="JsonException">The answer is not JSON of the expected shape.</exception>
    public static AppRelease? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var release = document.RootElement;
        if (release.ValueKind != JsonValueKind.Object || ParseVersion(Text(release, "tag_name")) is not { } version
            || !release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var asset in assets.EnumerateArray())
        {
            if (Text(asset, "name")?.EndsWith(PackageExtension, StringComparison.OrdinalIgnoreCase) == true
                && Uri.TryCreate(Text(asset, "browser_download_url"), UriKind.Absolute, out var package))
            {
                var digest = Text(asset, "digest");
                return new AppRelease(
                    version,
                    Text(release, "body")?.Trim() ?? string.Empty,
                    package,
                    asset.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0,
                    digest?.StartsWith(DigestPrefix, StringComparison.Ordinal) == true ? digest[DigestPrefix.Length..].ToLowerInvariant() : null);
            }
        }

        return null;
    }

    /// <summary>"v0.3.0" or "0.3" as three numbers, so that versions written differently compare correctly.</summary>
    public static Version? ParseVersion(string? text) =>
        Version.TryParse(text?.Trim().TrimStart('v', 'V'), out var version)
            ? new Version(version.Major, version.Minor, Math.Max(0, version.Build))
            : null;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
