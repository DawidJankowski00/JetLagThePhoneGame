using System.Net;
using System.Security.Cryptography;
using TransitGames.Core.Updates;

namespace TransitGames.Core.Tests;

public sealed class UpdateTests : IDisposable
{
    private static readonly Uri Feed = new("https://feed.test/latest");
    private readonly string _folder = Directory.CreateTempSubdirectory("transitgames-update").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Release(string tag, string url = "https://files.test/app.apk", long size = 4, string? digest = null) => $$"""
        { "tag_name": "{{tag}}", "body": " Nowości\n", "assets": [
          { "name": "notes.txt", "browser_download_url": "https://files.test/notes.txt", "size": 1 },
          { "name": "TransitGames.apk", "browser_download_url": "{{url}}", "size": {{size}}, "digest": {{(digest is null ? "null" : $"\"{digest}\"")}} } ] }
        """;

    private static UpdateFeed With(HttpStatusCode status, string text) => new(new HttpClient(new Answer(status, new StringContent(text))), Feed);

    private static UpdateFeed With(byte[] package) => new(new HttpClient(new Answer(HttpStatusCode.OK, new ByteArrayContent(package))), Feed);

    [Theory]
    [InlineData("v0.3.0", "0.2.0", true)]
    [InlineData("v0.10.0", "0.9.9", true)]
    [InlineData("v0.2.0", "0.2.0", false)]
    [InlineData("v0.2.0", "0.2.0.0", false)]
    [InlineData("v0.2", "0.2.0", false)]
    [InlineData("v0.1.9", "0.2.0", false)]
    [InlineData("nightly", "0.2.0", false)]
    public async Task Only_a_higher_version_is_an_update(string tag, string installed, bool expected) =>
        Assert.Equal(expected, await With(HttpStatusCode.OK, Release(tag)).FindNewerAsync(new Version(installed)) is not null);

    [Fact]
    public async Task The_release_is_read_with_its_package()
    {
        var release = await With(HttpStatusCode.OK, Release("v1.2.3", size: 1234, digest: "sha256:ABCD")).FindNewerAsync(new Version(1, 0));
        Assert.Equal(new AppRelease(new Version(1, 2, 3), "Nowości", new Uri("https://files.test/app.apk"), 1234, "abcd"), release);
    }

    [Fact]
    public async Task No_release_no_package_or_an_unsafe_address_is_no_update()
    {
        var old = new Version(0, 1);
        Assert.Null(await With(HttpStatusCode.NotFound, "{}").FindNewerAsync(old));
        Assert.Null(await With(HttpStatusCode.OK, """{ "tag_name": "v9.0.0", "assets": [] }""").FindNewerAsync(old));
        Assert.Null(await With(HttpStatusCode.OK, Release("v9.0.0", "http://files.test/app.apk")).FindNewerAsync(old));
        await Assert.ThrowsAsync<HttpRequestException>(() => With(HttpStatusCode.Forbidden, "{}").FindNewerAsync(old));
    }

    [Fact]
    public async Task A_download_is_kept_only_when_it_is_complete_and_right()
    {
        byte[] package = [1, 2, 3, 4];
        var right = new AppRelease(new Version(1, 0, 0), string.Empty, new Uri("https://files.test/app.apk"), 4, Convert.ToHexStringLower(SHA256.HashData(package)));
        var path = Path.Combine(_folder, "app.apk");

        await Assert.ThrowsAsync<InvalidDataException>(() => With(package).DownloadAsync(right with { Size = 5 }, path));
        await Assert.ThrowsAsync<InvalidDataException>(() => With(package).DownloadAsync(right with { Sha256 = new string('0', 64) }, path));
        Assert.Empty(Directory.GetFiles(_folder));

        await With(package).DownloadAsync(right, path);
        Assert.Equal(package, File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(_folder));
    }

    private sealed class Answer(HttpStatusCode status, HttpContent content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.NotEmpty(request.Headers.UserAgent);
            return Task.FromResult(new HttpResponseMessage(status) { Content = content });
        }
    }
}
