using System.Net;
using TransitGames.Core.Sync;

namespace TransitGames.Sync.Tests;

public sealed class MediaTests : IAsyncLifetime
{
    private static readonly byte[] CleanPhoto = [0xFF, 0xD8, 0xFF, 0xDA, 0, 3, 1, 42, 0xFF, 0xD9];
    private static readonly byte[] PhotoWithPosition = [0xFF, 0xD8, 0xFF, 0xE1, 0, 4, 1, 2, 0xFF, 0xDA, 0, 3, 1, 42, 0xFF, 0xD9];
    private readonly ServerFactory _server = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _server.DisposeAsync();

    private async Task<(OnlineLink Host, OnlineLink Guest)> CreateGameAsync(OnlineServerClient api)
    {
        var host = await api.CreateLobbyAsync(ServerFactory.Url, TestGame.CreateRequest(Guid.NewGuid()));
        var guest = await api.JoinLobbyAsync(ServerFactory.Url, host.Code, new JoinLobbyRequest(TestGame.Seeker, "Bartek"));
        return (OnlineLink.From(ServerFactory.Url, host, "Anna"), OnlineLink.From(ServerFactory.Url, guest.Ticket, "Bartek"));
    }

    [Fact]
    public async Task A_photo_reaches_the_players_of_the_game_and_nobody_else()
    {
        var api = _server.CreateRestClient();
        var (host, guest) = await CreateGameAsync(api);
        var (stranger, _) = await CreateGameAsync(api);

        var photo = await api.UploadAsync(host, CleanPhoto, OnlineMedia.Jpeg);
        Assert.Equal(OnlineMedia.Jpeg, photo.ContentType);
        Assert.Equal(CleanPhoto, await api.DownloadAsync(guest, photo.Id));
        await Assert.ThrowsAsync<OnlineException>(() => api.DownloadAsync(stranger, photo.Id));
        await Assert.ThrowsAsync<OnlineException>(() => api.DownloadAsync(guest with { Token = "wrong" }, photo.Id));
        await Assert.ThrowsAsync<OnlineException>(() => api.UploadAsync(guest with { Token = "wrong" }, CleanPhoto, OnlineMedia.Jpeg));
    }

    [Fact]
    public async Task Photos_with_a_position_other_types_and_large_files_are_refused()
    {
        var api = _server.CreateRestClient();
        var (host, _) = await CreateGameAsync(api);

        await Assert.ThrowsAsync<OnlineException>(() => api.UploadAsync(host, PhotoWithPosition, OnlineMedia.Jpeg));
        await Assert.ThrowsAsync<OnlineException>(() => api.UploadAsync(host, [], OnlineMedia.WavAudio));
        await Assert.ThrowsAsync<OnlineException>(() => api.UploadAsync(host, [1, 2, 3], "text/html"));
        await Assert.ThrowsAsync<OnlineException>(() => api.UploadAsync(host, new byte[OnlineMedia.MaxBytes + 1], OnlineMedia.WavAudio));
        Assert.Equal(OnlineMedia.WavAudio, (await api.UploadAsync(host, new byte[OnlineMedia.MaxBytes], OnlineMedia.WavAudio)).ContentType);

        using var http = _server.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync($"{OnlineMedia.Path}/{Guid.NewGuid()}")).StatusCode);
    }
}
