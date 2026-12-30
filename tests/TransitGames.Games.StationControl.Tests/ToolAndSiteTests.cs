using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Games.StationControl.Challenges;
using TransitGames.Games.StationControl.Tools;
using TransitGames.Geo.Network;
using TransitGames.Geo.Places;

namespace TransitGames.Games.StationControl.Tests;

public class ToolAndSiteTests
{
    private static readonly IReadOnlyList<Station> Stations = [.. Enumerable.Range(0, 30).Select(Table.Station)];

    private static readonly NetworkGraph Network = new(Stations, Enumerable.Range(0, 29).Select(i => new StationLink($"S{i}", $"S{i + 1}", TransitModes.Rail)));

    [Fact]
    public void The_deck_has_thirty_cards_in_both_languages()
    {
        var deck = ChallengeDeck.BuiltIn;
        Assert.Equal((18, 6, 3, 3), (Count(ChallengeKind.Fixed), Count(ChallengeKind.CallYourShot), Count(ChallengeKind.Multiplier), Count(ChallengeKind.Steal)));
        Assert.All(deck, c => Assert.True(new[] { c.Title, c.Text }.Concat(c.Unit is null ? [] : [c.Unit]).All(t => t["pl"].Length > 0 && t["en"].Length > 0)));

        int Count(ChallengeKind kind) => deck.Count(c => c.Kind == kind);
    }

    [Theory]
    [InlineData("""[{"id":"a","kind":"fixed","reward":1,"places":["park"],"title":{"pl":"a"},"text":{"pl":"a"}}]""")]
    [InlineData("""{"id":"a"}""")]
    public void A_broken_deck_is_refused(string json) => Assert.Throws<System.Text.Json.JsonException>(() => ChallengeDeck.Parse(json));

    [Fact]
    public void Rewards_follow_the_size_of_the_network()
    {
        var settings = new StationControlSettings { Stations = [.. Enumerable.Range(0, 60).Select(Table.Station)] };
        var deck = ChallengeDeck.BuiltIn;
        Assert.Equal(20, settings.EffectiveStartingChips);
        Assert.Equal(8, settings.BaseReward(deck.First(c => c.Id == "last-train")));
        Assert.Equal(40, settings.BaseReward(deck.First(c => c.Id == "terminus")));
        Assert.Equal(45, settings.BaseReward(deck.First(c => c.Kind == ChallengeKind.Multiplier)));

        settings.ApplyPreset(StationControlPreset.Expedition);
        Assert.Equal((50, 100), (settings.EffectiveStartingChips, settings.BaseReward(deck.First(c => c.Id == "terminus"))));
    }

    [Fact]
    public void Every_card_gets_a_fitting_place_and_the_first_three_pay_a_set_reward()
    {
        var places = ChallengePlaces.OnTheMap.SelectMany((k, i) => Enumerable.Range(0, 3).Select(n => new NearbyPlace(k.Id, $"{k.Id} {n}", new GeoPoint(52.003, 21 + (i * 3 + n) * 0.0146)))).ToList();
        for (var seed = 0; seed < 20; seed++)
        {
            var sites = ChallengeSiteBuilder.Build(ChallengeDeck.BuiltIn, Stations, Network, Stations, places, new Random(seed));
            var kinds = ChallengeDeck.BuiltIn.ToDictionary(c => c.Id, c => c.Kind);
            Assert.Equal(90, sites.Count);
            Assert.All(sites.Take(3), s => Assert.Equal(ChallengeKind.Fixed, kinds[s.CardId]));
            Assert.Contains("bakery", sites.First(s => s.CardId == "bakery").Place);
            Assert.All(sites.Where(s => s.CardId == "terminus"), s => Assert.Contains(s.StationId, new[] { "S0", "S29" }));
            Assert.All(sites, s => Assert.Equal(s.CardId == "hot-cold", s.Target is not null));
        }
    }

    [Fact]
    public void Without_map_data_only_cards_for_stations_are_used()
    {
        var sites = ChallengeSiteBuilder.Build(ChallengeDeck.BuiltIn, Stations, new NetworkGraph(Stations, []), [], [], new Random(1));
        Assert.DoesNotContain(sites, s => s.CardId is "bakery" or "terminus" or "hot-cold");
        Assert.True(sites.Count > 20);
    }

    [Fact]
    public void The_code_marks_repeated_colours_like_the_board_game()
    {
        var game = new CodeGame(new Random(3));
        var code = game.Code.ToArray();
        var wrong = Enumerable.Range(0, CodeGame.Colors).First(c => !code.Contains(c));
        Assert.Equal((0, 0), Marks(game.Guess([wrong, wrong, wrong, wrong])));
        Assert.Equal((1, 0), Marks(game.Guess([code[0], wrong, wrong, wrong])));
        Assert.Equal((4, 0), Marks(game.Guess(code)));
        Assert.True(game is { IsSolved: true, IsOver: true });

        static (int, int) Marks(CodeGuess g) => (g.Exact, g.Misplaced);
    }

    [Fact]
    public void Changing_the_stop_wins_two_times_out_of_three()
    {
        var wins = 0;
        for (var seed = 0; seed < 3000; seed++)
        {
            var game = new ThreeStopsGame(new Random(seed));
            game.Choose(0);
            Assert.False(game.Decide(game.Empty!.Value));
            Assert.NotEqual(0, game.Empty);
            wins += game.Decide(3 - game.Empty.Value) ? 1 : 0;
        }

        Assert.InRange(wins / 3000.0, 0.62, 0.71);
    }

    [Fact]
    public void Steps_never_repeat_and_stay_on_the_grid()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var path = StepsPath.Create(new Random(seed));
            Assert.Equal(StepsPath.Steps, path.Distinct().Count());
            Assert.All(path, t => Assert.True(t.Column is >= 0 and < StepsPath.Columns && t.Row is >= 0 and < StepsPath.Rows));
        }
    }

    [Fact]
    public void Quiz_answers_are_right_and_two_stations_are_enough()
    {
        var quiz = new StationQuiz(Stations, new Random(1));
        for (var i = 0; i < 200; i++)
        {
            var question = quiz.Next();
            Assert.NotEqual(question.Answers[0], question.Answers[1]);
        }

        Assert.NotNull(new StationQuiz([.. Stations.Take(2)], new Random(1)).Next());
    }

    [Fact]
    public void Warmer_and_colder_ignore_small_movements()
    {
        var target = new GeoPoint(52, 21);
        var game = new HotColdGame(target);
        Assert.Equal(Warmth.Same, game.Move(new GeoPoint(52.005, 21)));
        Assert.Equal(Warmth.Same, game.Move(new GeoPoint(52.0051, 21)));
        Assert.Equal(Warmth.Warmer, game.Move(new GeoPoint(52.004, 21)));
        Assert.Equal(Warmth.Colder, game.Move(new GeoPoint(52.006, 21)));
        Assert.Equal(Warmth.Found, game.Move(new GeoPoint(52.0001, 21)));
    }

    [Fact]
    public void A_tool_draws_the_same_for_a_team_every_time()
    {
        var id = Guid.NewGuid();
        Assert.Equal(new CodeGame(ToolSeed.For(id, 3, Teams.First)).Code, new CodeGame(ToolSeed.For(id, 3, Teams.First)).Code);
        Assert.NotEqual(ToolSeed.For(id, 3, Teams.First).Next(), ToolSeed.For(id, 3, Teams.Second).Next());
    }

    [Fact]
    public void A_fast_train_passes_every_station_between_two_fixes()
    {
        var now = Table.Start;
        var passed = PassDetector.Passed(new GeoPoint(52, 20.99), now, new GeoPoint(52, 21.035), now.AddSeconds(60), Stations, 150);
        Assert.Equal(["S0", "S1", "S2"], passed.Select(s => s.Id));
        Assert.Empty(PassDetector.Passed(new GeoPoint(52, 20.99), now, new GeoPoint(52, 21.035), now.AddMinutes(5), Stations, 150));
        Assert.Equal("S3", PassDetector.StationAt(new GeoPoint(52.0005, 21 + 3 * 0.0146), Stations, 150)!.Id);
        Assert.Null(PassDetector.StationAt(new GeoPoint(52.01, 21), Stations, 150));
    }
}
