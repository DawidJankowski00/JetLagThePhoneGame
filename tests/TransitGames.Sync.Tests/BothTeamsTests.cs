using TransitGames.Core.Games;
using TransitGames.Core.Sync;
using TransitGames.Core.Timing;

namespace TransitGames.Sync.Tests;

/// <summary>Games in which both teams act at once: a common clock, and positions visible both ways.</summary>
public sealed class BothTeamsTests : IAsyncLifetime
{
    private readonly ServerFactory _server = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _server.DisposeAsync();

    [Fact]
    public async Task Positions_go_both_ways_when_the_game_says_so()
    {
        var api = _server.CreateRestClient();
        var request = TestGame.CreateRequest(Guid.NewGuid()) with
        {
            SharingRules = [new LocationSharingRule(TestGame.Hider, TestGame.Seeker), new LocationSharingRule(TestGame.Seeker, TestGame.Hider)],
        };
        var first = await api.CreateLobbyAsync(ServerFactory.Url, request);
        var second = (await api.JoinLobbyAsync(ServerFactory.Url, first.Code, new JoinLobbyRequest(TestGame.Seeker, "Bartek"))).Ticket;
        await using var a = new TestDevice(_server.ConnectionOptions());
        await using var b = new TestDevice(_server.ConnectionOptions());
        await a.JoinAsync(first, "Anna");
        await b.JoinAsync(second, "Bartek");

        await a.Sync.PublishAsync(TestGame.Location(52.1, 21));
        await b.Sync.PublishAsync(TestGame.Location(52.2, 21));

        await a.WaitForAsync(m => m.Type == SyncMessageTypes.Location && m.SenderDeviceId == second.DeviceId, "position of the second team");
        await b.WaitForAsync(m => m.Type == SyncMessageTypes.Location && m.SenderDeviceId == first.DeviceId, "position of the first team");
    }

    [Fact]
    public async Task Connecting_corrects_the_clock_of_the_phone()
    {
        var ticket = await _server.CreateRestClient().CreateLobbyAsync(ServerFactory.Url, TestGame.CreateRequest(Guid.NewGuid()));
        await using var device = new TestDevice(_server.ConnectionOptions());
        await device.Store.SaveLinkAsync(OnlineLink.From(ServerFactory.Url, ticket, "Anna"));
        var clock = new GameClock(SystemClock.Instance);
        var now = DateTimeOffset.UtcNow;
        clock.Synchronize(now, now.AddHours(1), now); // an old, wrong correction
        await using var sync = new SignalRGameSyncService(device.Store, _server.ConnectionOptions(), clock: clock);

        await sync.ConnectAsync(ticket.SessionId, ticket.RoleId);
        await Eventually.Async(() => clock.Offset.Duration() < TimeSpan.FromSeconds(5), "clock corrected");
    }
}
