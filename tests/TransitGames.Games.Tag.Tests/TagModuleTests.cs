using TransitGames.Core.Games;
using TransitGames.Games.Tag.Coins;
using TransitGames.Games.Tag.Destinations;
using TransitGames.Games.Tag.PowerUps;

namespace TransitGames.Games.Tag.Tests;

public class TagModuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ExposesRunnerAndChaserRoles_AndIsOnlineOnly()
    {
        var module = new TagModule();

        Assert.Equal([TagRoles.Runner, TagRoles.Chaser], module.Roles.Select(r => r.Id));
        Assert.True(module.RequiresOnline);
    }

    [Fact]
    public void Settings_SurviveSnapshotRoundTrip()
    {
        IGameModule module = new TagModule();
        var settings = new TagSettings { DestinationMode = DestinationMode.RandomStations, NightBreakEnd = TimeSpan.FromHours(7) };
        settings.ApplyPreset(TagPreset.Expedition);
        settings.FaresPerMinute[TransportMode.Metro] = 9;
        settings.PowerUpPrices[PowerUpKind.Stealth] = 77;
        var session = module.CreateSession(settings, TagRoles.Chaser);
        session.InitializeDevice(Guid.NewGuid(), isHost: false);
        session.Start(Now);

        var restored = (TagSession)module.RestoreSession(session.CreateSnapshot(Now));

        Assert.Equal((TagPreset.Expedition, TimeSpan.FromHours(72), 2000), (restored.Settings.Preset, restored.Settings.GameDuration, restored.Settings.StartingCoins));
        Assert.Equal((9, 77), (restored.Settings.FaresPerMinute[TransportMode.Metro], restored.Settings.PriceOf(PowerUpKind.Stealth)));
        Assert.Equal((true, TimeSpan.FromHours(7)), (restored.Settings.NightBreakEnabled, restored.Settings.NightBreakEnd));
        Assert.Equal(DestinationMode.RandomStations, restored.Settings.DestinationMode);
        Assert.Equal(session.LocalDeviceId, restored.LocalDeviceId);
        Assert.False(restored.IsHost);
    }

    [Fact]
    public void A_running_game_survives_the_app_being_killed()
    {
        var table = new TagTable();
        table.StartGame(runner: table.Ids[1]);
        table.Take("cu-double", TagTable.Start.AddMinutes(3));
        IGameModule module = new TagModule();

        var restored = (TagSession)module.RestoreSession(table.Of(table.Ids[1]).CreateSnapshot(TagTable.Start.AddMinutes(4)));

        Assert.True(restored.IsLocalRunner);
        Assert.Equal(1500, restored.Balance(table.Ids[1]));
        Assert.Single(restored.ActiveCurses(table.Ids[1], TagTable.Start.AddMinutes(5)));
        Assert.Equal(TagPhase.HeadStart, restored.Phase(TagTable.Start.AddMinutes(5)));
    }

    [Fact]
    public void Presets_scale_a_short_game_down()
    {
        var settings = new TagSettings();
        var card = new Cards.CardDefinition { Id = "x", Type = Cards.CardType.Challenge, Reward = 620 };

        Assert.Equal((TagPreset.City, false), (settings.Preset, settings.NightBreakEnabled));
        Assert.Equal(125, settings.RewardOf(card)); // 20 % = 124, rounded to 5
        Assert.Equal(50, settings.PriceOf(PowerUpKind.DoubleCard));

        settings.ApplyPreset(TagPreset.Expedition);
        Assert.Equal((620, 250), (settings.RewardOf(card), settings.PriceOf(PowerUpKind.DoubleCard)));
        Assert.Equal((TimeSpan.FromMinutes(45), TimeSpan.FromMinutes(30)), (settings.HeadStart, settings.VetoDuration));
    }

    [Fact]
    public void Only_the_runner_sends_the_position_live_and_only_while_the_game_is_on()
    {
        IGameModule module = new TagModule();
        var table = new TagTable();
        Assert.False(module.IsLocationShared(table.Host, TagTable.Start)); // setup
        table.StartGame(runner: table.Ids[0]);
        var chaser = table.Of(table.Ids[1]);

        Assert.True(module.IsLocationShared(table.Host, TagTable.Start.AddMinutes(1)));
        Assert.False(module.IsLocationShared(chaser, TagTable.Start.AddMinutes(1)));
        Assert.False(module.IsLocationShared(table.Host, TagTable.Start.AddHours(2))); // time is up
        Assert.True(module.GetLocationShareInterval(table.Host.Settings) < TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void ChasersSeeTheRunner_TheRunnerNeverSeesChasers()
    {
        var sharing = new TagModule().LocationSharing;

        Assert.True(sharing.CanSee(TagRoles.Chaser, TagRoles.Runner));
        Assert.False(sharing.CanSee(TagRoles.Runner, TagRoles.Chaser));
        Assert.False(sharing.IsShared(TagRoles.Chaser));
        Assert.Throws<LocationPrivacyException>(() => sharing.EnsureMayShare(TagRoles.Chaser));
    }
}
