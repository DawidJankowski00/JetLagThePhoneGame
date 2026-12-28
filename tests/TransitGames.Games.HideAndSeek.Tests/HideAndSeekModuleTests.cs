using System.Text.Json;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Persistence;
using TransitGames.Core.Sessions;
using TransitGames.Games.HideAndSeek.Legacy;
using TransitGames.Games.HideAndSeek.Questions;

namespace TransitGames.Games.HideAndSeek.Tests;

public class HideAndSeekModuleTests
{
    private static readonly DateTimeOffset Now = HideTable.Start;
    private readonly IGameModule _module = new HideAndSeekModule();

    [Fact]
    public void Online_only_and_everybody_joins_as_a_seeker()
    {
        Assert.True(_module.RequiresOnline);
        Assert.Equal(HideAndSeekRoles.Seeker, _module.InitialRoleId);
        Assert.Equal([HideAndSeekRoles.Hider, HideAndSeekRoles.Seeker], _module.Roles.Select(r => r.Id));
    }

    [Fact]
    public void Hider_sees_seekers_and_is_never_shared()
    {
        var sharing = _module.LocationSharing;
        Assert.True(sharing.CanSee(HideAndSeekRoles.Hider, HideAndSeekRoles.Seeker));
        Assert.False(sharing.IsShared(HideAndSeekRoles.Hider));
        Assert.Throws<LocationPrivacyException>(() => sharing.EnsureMayShare(HideAndSeekRoles.Hider));
    }

    [Fact]
    public void Positions_are_shared_only_while_a_round_is_on_and_not_at_night()
    {
        var table = new HideTable(change: s =>
        {
            s.GameDuration = TimeSpan.FromDays(2);
            s.NightBreakEnabled = true;
        });
        Assert.False(_module.IsLocationShared(table.Host, Now));

        table.StartGame();
        var seeker = table.Seeker;
        Assert.True(_module.IsLocationShared(seeker, Now.AddMinutes(1)));
        Assert.False(_module.IsLocationShared(seeker, Now.Date.AddHours(20)));
        Assert.True(_module.IsLocationShared(seeker, Now.Date.AddHours(32)));
        Assert.False(_module.IsLocationShared(seeker, Now.AddDays(5)));
        Assert.False(_module.IsLocationShared(table.Hider, Now.AddMinutes(1)));
    }

    [Fact]
    public void A_running_game_survives_a_restart_of_the_app()
    {
        var table = new HideTable().StartGame();
        var at = table.SeekingStart.AddMinutes(5);
        table.AskAndAnswer("photo-tree", at, new HiderAnswer(Media: new(Guid.NewGuid(), "image/jpeg")));
        table.Roll("quiet-car", at.AddMinutes(2), 6, 6);
        table.Hider.SetZone(World.At(0, 0));

        var restored = (HideAndSeekSession)_module.RestoreSession(table.Hider.CreateSnapshot(at));

        Assert.True(restored.IsHider);
        Assert.Equal(table.Hider.Local.ZoneCenter, restored.Local.ZoneCenter);
        Assert.Equal(table.Hider.Coins(0), restored.Coins(0));
        Assert.Equal(table.Hider.Questions.Single().Answer, restored.Questions.Single().Answer);
        Assert.Equal(table.Hider.HiddenFor(table.Hider.CurrentRound!, at), restored.HiddenFor(restored.CurrentRound!, at));
        Assert.Single(restored.ActiveCurses(at.AddMinutes(3)));
    }

    [Fact]
    public void Presets_set_everything_and_the_menu()
    {
        var settings = new HideAndSeekSettings();
        Assert.Equal((HideAndSeekPreset.City, 400d, false), (settings.Preset, settings.ZoneRadiusMeters, settings.NightBreakEnabled));
        Assert.NotNull(settings.Menu.Find("cmp-district"));

        settings.ApplyPreset(HideAndSeekPreset.Expedition);
        Assert.Equal((800d, true, TimeSpan.FromMinutes(30)), (settings.ZoneRadiusMeters, settings.NightBreakEnabled, settings.CategoryCooldown));
        Assert.Null(settings.Menu.Find("cmp-district"));
        Assert.NotNull(settings.Menu.Find("cmp-region"));
    }

    [Fact]
    public void Notifications_tell_the_hider_about_time_and_questions()
    {
        var table = new HideTable().StartGame();
        var hiding = _module.PlanNotifications(table.Hider, true, Now.AddMinutes(1));
        Assert.Contains(hiding, n => n.At == table.SeekingStart - TimeSpan.FromMinutes(10));
        Assert.Contains(hiding, n => n.At == table.SeekingStart);

        var asked = table.Ask("cmp-latitude", table.SeekingStart);
        Assert.Contains(_module.PlanNotifications(table.Hider, true, table.SeekingStart), n => n.At == table.Hider.AnswerDeadline(asked) - TimeSpan.FromMinutes(2));
        Assert.DoesNotContain(_module.PlanNotifications(table.Seeker, true, table.SeekingStart), n => n.Key.StartsWith("answer.", StringComparison.Ordinal));
    }

    [Fact]
    public void Games_of_the_old_rules_become_read_only_with_their_result()
    {
        var created = Now;
        var old = new GameSessionSnapshot
        {
            SessionId = Guid.NewGuid(),
            GameId = HideAndSeekModule.GameId,
            LocalRoleId = HideAndSeekRoles.Hider,
            Status = SessionStatus.Running,
            CreatedAt = created,
            UpdatedAt = created.AddHours(3),
            SettingsJson = """{"size":"small","hidingTime":"00:30:00","hidingZoneRadiusMeters":500,"stations":[{"id":"s1","name":"Centrum","location":{"latitude":52.2,"longitude":21.0}}]}""",
            StateJson = $$"""{"questions":[{},{}],"cardsPlayed":[{"kind":"timeBonus","minutes":15},{"kind":"curse"}],"foundAt":{{JsonSerializer.Serialize(created.AddHours(2), GameJson.Options)}},"hiderStationId":"s1"}""",
        };

        var migration = new CardRoundMigration();
        var upgraded = migration.Migrate(old)!;
        var session = (HideAndSeekSession)_module.RestoreSession(upgraded);
        var result = _module.DescribeResult(session, created.AddDays(30));

        Assert.Equal(SessionStatus.Finished, session.Status);
        Assert.True(session.Settings.IsLegacy);
        Assert.Contains("1:45:00", result.Headline); // 2 h − 30 min of hiding + 15 min of bonus
        Assert.Contains(result.Lines, l => l.Value == "Centrum");
        Assert.Null(migration.Migrate(upgraded)); // once
    }
}
