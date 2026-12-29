using TransitGames.Core.Sessions;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Players;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Sync;

namespace TransitGames.Games.HideAndSeek.Tests;

public class RoundTests
{
    private static readonly DateTimeOffset Start = HideTable.Start;

    [Fact]
    public void The_start_needs_the_host_and_two_players_and_draws_the_order()
    {
        var table = new HideTable();
        GamePlayer[] roster = [.. table.Ids.Select(id => new GamePlayer(id, "P"))];
        Assert.Null(table.Host.CreateStart(Start, roster[..1], new Random(1)));
        Assert.Null(table.Devices[1].CreateStart(Start, roster, new Random(1)));

        var firsts = Enumerable.Range(0, 60).Select(seed => table.Host.CreateStart(Start, roster, new Random(seed))!.Players[0].Id).ToHashSet();
        Assert.Equal(table.Ids.Count, firsts.Count);
    }

    [Fact]
    public void Phases_follow_the_clock()
    {
        var table = new HideTable();
        Assert.Equal(HideAndSeekPhase.Setup, table.Host.Phase(Start));
        table.StartGame();
        Assert.Equal(HideAndSeekPhase.Hiding, table.Host.Phase(table.SeekingStart.AddSeconds(-1)));
        Assert.Equal(HideAndSeekPhase.Seeking, table.Host.Phase(table.SeekingStart));
        Assert.Equal(HideAndSeekPhase.GameOver, table.Host.Phase(Start.AddHours(6)));
    }

    [Fact]
    public void After_a_find_the_next_player_hides_from_there_and_the_roles_swap()
    {
        var table = new HideTable().StartGame();
        Assert.Equal(table.Ids[0], table.Host.CurrentRound!.HiderId);
        var foundAt = table.SeekingStart.AddMinutes(50);
        table.Find(foundAt, World.At(700, 0));

        foreach (var device in table.Devices)
        {
            Assert.Equal((1, table.Ids[1], foundAt), (device.CurrentRound!.Index, device.CurrentRound.HiderId, device.CurrentRound.StartedAt));
            Assert.Equal(device.IsHider ? HideAndSeekRoles.Hider : HideAndSeekRoles.Seeker, device.LocalRoleId);
            Assert.Equal(TimeSpan.FromMinutes(50), device.HiddenFor(device.Rounds[0], foundAt.AddHours(1)));
            Assert.Equal(World.At(700, 0), device.Rounds[0].FoundPoint);
        }

        Assert.Equal([table.Ids[2], table.Ids[0]], new[] { table.Ids[1], table.Ids[2] }.Select(id => HidingOrder.Next(table.Ids, id)));
    }

    [Fact]
    public void A_repeated_or_late_find_changes_nothing()
    {
        var table = new HideTable().StartGame();
        var at = table.SeekingStart.AddMinutes(10);
        var byHider = HideAndSeekMessages.ConfirmFind(table.Hider, table.Hider.CreateFound(at, null));
        var second = HideAndSeekMessages.ConfirmFind(table.Host, new FoundPayload(0, at.AddSeconds(5), null, Forced: true));
        table.Send(byHider);
        table.Send(byHider);
        table.Send(second);

        Assert.All(table.Devices, d => Assert.Equal((2, false), (d.Rounds.Count, d.Rounds[0].Forced)));
        Assert.Equal(table.Ids[1], table.Devices.Single(d => d.LocalRoleId == HideAndSeekRoles.Hider).LocalPlayerId);
    }

    [Fact]
    public void Only_the_hider_or_the_host_confirms_and_only_while_seeking()
    {
        var table = new HideTable().StartGame();
        table.Find(table.SeekingStart); // now player 2 hides; player 1 is the host and seeks
        var seeking = table.Host.HidingEndsAt(table.Host.CurrentRound!);
        Assert.False(table.Hider.CanConfirmFind(seeking.AddMinutes(-1)));
        Assert.True(table.Hider.CanConfirmFind(seeking));
        Assert.True(table.Host.CanConfirmFind(seeking));
        Assert.False(table.Devices[2].CanConfirmFind(seeking));
        Assert.True(table.Host.CreateFound(seeking, null).Forced);
        Assert.True(table.Devices[2].CanReportFind(seeking));
        Assert.False(table.Hider.CanReportFind(seeking));
    }

    [Fact]
    public void Late_answers_and_moves_stop_the_clock_once()
    {
        var table = new HideTable().StartGame();
        var t = table.SeekingStart;
        var compare = table.Ask("cmp-latitude", t); // 5 minutes
        var photo = table.Ask("photo-tree", t.AddMinutes(1)); // 10 minutes
        table.Answer(compare, t.AddMinutes(15)); // 10 late: 5–15
        table.Answer(photo, t.AddMinutes(20)); // 9 late: 11–20, overlapping
        Assert.Equal(TimeSpan.FromMinutes(30 - 15), table.Hider.HiddenFor(table.Hider.CurrentRound!, t.AddMinutes(30)));

        table.Roll("new-hideout", t.AddMinutes(30), 6, 6, 6, 6);
        Assert.Equal(HideAndSeekPhase.Relocating, table.Hider.Phase(t.AddMinutes(31)));
        Assert.Equal(HideAndSeekPhase.Seeking, table.Hider.Phase(t.AddMinutes(45)));
        Assert.Equal(TimeSpan.FromMinutes(20), table.Hider.HiddenFor(table.Hider.CurrentRound!, t.AddMinutes(50)));
    }

    [Fact]
    public void An_unanswered_question_stands_the_clock_still_until_now()
    {
        var table = new HideTable().StartGame();
        table.Ask("cmp-latitude", table.SeekingStart);
        Assert.Equal(TimeSpan.FromMinutes(5), table.Hider.HiddenFor(table.Hider.CurrentRound!, table.SeekingStart.AddMinutes(40)));
    }

    [Fact]
    public void Nights_do_not_count()
    {
        var table = new HideTable(change: s =>
        {
            s.ApplyPreset(HideAndSeekPreset.Expedition);
            s.HidingTime = TimeSpan.FromHours(2);
        }).StartGame();
        var evening = new DateTimeOffset(2026, 9, 1, 17, 30, 0, TimeSpan.Zero);
        Assert.Equal(HideAndSeekPhase.NightBreak, table.Host.Phase(evening.AddHours(3)));
        Assert.Equal(TimeSpan.FromHours(7.5), table.Host.HiddenFor(table.Host.CurrentRound!, evening.AddHours(3)));
        Assert.Equal(TimeSpan.FromHours(8.5), table.Host.HiddenFor(table.Host.CurrentRound!, evening.AddHours(15)));
    }

    [Fact]
    public void The_longest_single_run_wins_not_the_sum()
    {
        var table = new HideTable(players: 2).StartGame();
        var length = table.Host.Settings.HidingTime;
        table.Find(table.SeekingStart.AddMinutes(30)); // P1: 30
        table.Find(table.SeekingStart.AddMinutes(30) + length + TimeSpan.FromMinutes(40)); // P2: 40
        table.Find(table.SeekingStart.AddMinutes(70) + 2 * length + TimeSpan.FromMinutes(20)); // P1: 20

        var end = Start.AddHours(4);
        table.Send(HideAndSeekMessages.EndGame(table.Host, new EndPayload(end)));
        var standings = table.Host.Standings(end.AddDays(1));
        Assert.Equal(["P2", "P1"], standings.Select(s => s.Player.Name));
        Assert.Equal([40, 30], standings.Select(s => (int)s.Best!.Time.TotalMinutes));
        Assert.All(table.Devices, d => Assert.Equal(HideAndSeekPhase.GameOver, d.Phase(end)));
    }

    [Fact]
    public void The_game_is_decided_when_nobody_can_beat_the_leader()
    {
        var table = new HideTable(players: 2, change: s => s.GameDuration = TimeSpan.FromHours(4)).StartGame();
        var foundAt = table.SeekingStart.AddMinutes(100);
        Assert.Null(table.Host.DecidedWinner(table.SeekingStart.AddMinutes(50))); // P2 could still hide for 100 minutes
        table.Find(foundAt); // P1: 100 min; 95 min are left and P2 needs 45 of them to hide

        Assert.Equal("P1", table.Host.DecidedWinner(foundAt.AddMinutes(1))?.Name);

        var open = new HideTable(players: 2).StartGame();
        open.Find(open.SeekingStart.AddMinutes(30));
        Assert.Null(open.Host.DecidedWinner(open.SeekingStart.AddMinutes(31)));
    }

    [Fact]
    public void The_running_leader_wins_once_the_next_player_has_no_time_left()
    {
        var table = new HideTable(players: 2, change: s => s.GameDuration = TimeSpan.FromHours(3)).StartGame();
        Assert.Null(table.Host.DecidedWinner(table.SeekingStart.AddMinutes(10)));
        Assert.Equal("P1", table.Host.DecidedWinner(table.SeekingStart.AddMinutes(60))?.Name);
    }

    [Fact]
    public void The_zone_needs_a_station_and_stays_on_the_hiders_phone()
    {
        var table = new HideTable().StartGame();
        table.Hider.SetZone(World.At(200, 100));
        Assert.Equal(World.At(200, 100), table.Hider.Local.ZoneCenter);
        Assert.NotNull(table.Hider.Local.ZoneStation);

        table.Hider.SetZone(World.At(750, 750)); // over 1 km from every station
        Assert.Contains(World.Stations, s => s.Location == table.Hider.Local.ZoneCenter);

        table.Seeker.SetZone(World.At(0, 0));
        Assert.All(table.Devices.Where(d => !d.IsHider), d => Assert.Null(d.Local.ZoneCenter));
    }

    [Fact]
    public void The_end_game_begins_when_a_seeker_enters_the_zone()
    {
        var table = new HideTable().StartGame();
        var hider = table.Hider;
        hider.SetZone(World.At(0, 0));
        Assert.False(hider.NoticeSeeker(World.At(100, 0), table.SeekingStart.AddMinutes(-1)));
        Assert.False(hider.NoticeSeeker(World.At(500, 0), table.SeekingStart));
        Assert.True(hider.NoticeSeeker(World.At(300, 0), table.SeekingStart));
        Assert.False(hider.NoticeSeeker(World.At(200, 0), table.SeekingStart));

        Assert.True(hider.MustRefuse(hider.Settings.Menu.Find("photo-tree")!));
        Assert.False(hider.MustRefuse(hider.Settings.Menu.Find("exact-photo-up")!));

        table.Find(table.SeekingStart.AddMinutes(10));
        Assert.All(table.Devices, d => Assert.Null(d.Local.EndgameAt));
    }

    [Fact]
    public void Nothing_happens_after_the_time_limit()
    {
        var table = new HideTable().StartGame();
        var late = Start.AddHours(7);
        table.Send(HideAndSeekMessages.ConfirmFind(table.Hider, new FoundPayload(0, late, null, false)));
        table.Send(HideAndSeekMessages.EndGame(table.Host, new EndPayload(late)));
        Assert.Single(table.Host.Rounds);
        Assert.Equal(Start.AddHours(6), table.Host.GameEndsAt);
        Assert.Equal(TimeSpan.FromHours(6) - table.Host.Settings.HidingTime, table.Host.HiddenFor(table.Host.Rounds[0], late));
        Assert.Equal(SessionStatus.Running, table.Host.Status);
        Assert.Empty(table.Host.ActiveCurses(late));
        Assert.Equal(RollBlock.WrongPhase, table.Hider.CanRoll(1, late));
    }
}
