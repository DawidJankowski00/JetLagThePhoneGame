using System.Globalization;
using TransitGames.Core.Geography;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Elimination;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Sync;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Places;
using TransitGames.Geo.Weather;

namespace TransitGames.Games.HideAndSeek.Tests;

public class QuestionTests
{
    [Theory]
    [InlineData(HideAndSeekPreset.City)]
    [InlineData(HideAndSeekPreset.Expedition)]
    public void The_menu_has_76_complete_questions(HideAndSeekPreset preset)
    {
        var settings = new HideAndSeekSettings();
        settings.ApplyPreset(preset);
        var menu = settings.Menu;
        Assert.Equal(76, menu.Questions.Count);
        Assert.Equal([16, 10, 14, 12, 24], menu.Categories.Order().Select(c => menu.In(c).Count()));
        Assert.Equal([40, 30, 15, 10, 10], menu.Categories.Order().Select(c => menu.Prices[c]));
        Assert.Equal(1, menu.In(QuestionCategory.Radar).Count(q => settings.RadarRadius(q) is null));
        foreach (var question in menu.Questions)
        {
            foreach (var texts in new[] { question.Text, question.Rule }.Where(t => t.Count > 0))
            {
                Assert.All(["pl", "en"], language => Assert.False(string.IsNullOrWhiteSpace(texts[language]), question.Id));
            }

            Assert.Equal(question.Options.GetValueOrDefault("pl")?.Count, question.Options.GetValueOrDefault("en")?.Count);
            Assert.Equal(question.Kind is QuestionKind.SameNearest or QuestionKind.CloserToPlace, question.Place is not null);
            Assert.Equal(question.Kind == QuestionKind.SameRegion, question.Level.Count > 0);
            if (question.Place is { } place)
            {
                Assert.NotNull(PlaceCategories.Get(place));
            }
        }
    }

    [Fact]
    public void A_category_rests_and_a_question_is_asked_once_per_round()
    {
        var table = new HideTable().StartGame();
        var t = table.SeekingStart;
        var menu = table.Host.Settings.Menu;
        AskBlock Block(string id, DateTimeOffset at) => table.Seeker.CanAsk(menu.Find(id)!, at).Block;

        Assert.Equal(AskBlock.WrongPhase, Block("cmp-latitude", t.AddMinutes(-1)));
        Assert.Equal(AskBlock.NotSeeker, table.Hider.CanAsk(menu.Find("cmp-latitude")!, t).Block);
        table.AskAndAnswer("cmp-latitude", t);
        Assert.Equal(AskBlock.AlreadyAsked, Block("cmp-latitude", t.AddHours(1)));
        Assert.Equal(new AskStatus(AskBlock.Cooldown, t.AddMinutes(10)), table.Seeker.CanAsk(menu.Find("cmp-longitude")!, t.AddMinutes(9)));
        Assert.Equal(AskBlock.None, Block("cmp-longitude", t.AddMinutes(10)));
        Assert.Equal(AskBlock.None, Block("radar-1", t.AddMinutes(1)));

        table.AskAndAnswer("exact-roof", t.AddMinutes(2));
        Assert.Equal(AskBlock.None, Block("exact-stairs", t.AddMinutes(2)));

        table.Find(t.AddMinutes(20));
        Assert.Equal(AskBlock.None, table.Seeker.CanAsk(menu.Find("cmp-latitude")!, t.AddMinutes(20) + table.Host.Settings.HidingTime).Block);
    }

    [Fact]
    public void Only_the_hider_answers_and_only_once()
    {
        var table = new HideTable().StartGame();
        var asked = table.Ask("cmp-latitude", table.SeekingStart);
        table.Send(HideAndSeekMessages.AnswerQuestion(table.Seeker, new AnswerPayload(asked.Id, HiderAnswer.No, table.SeekingStart)));
        Assert.All(table.Devices, d => Assert.False(d.Questions[0].IsAnswered));

        table.Answer(asked, table.SeekingStart.AddMinutes(1));
        table.Answer(asked, table.SeekingStart.AddMinutes(2), HiderAnswer.No);
        Assert.All(table.Devices, d => Assert.True(d.Questions[0].Answer!.IsYes));
    }

    [Fact]
    public void The_question_with_the_nearest_deadline_is_urgent()
    {
        var table = new HideTable().StartGame();
        var photo = table.Ask("photo-tree", table.SeekingStart); // 10 minutes
        var compare = table.Ask("cmp-latitude", table.SeekingStart.AddMinutes(1)); // 5 minutes
        Assert.Equal(compare.Id, table.Hider.MostUrgentQuestion?.Id);
        table.Answer(compare, table.SeekingStart.AddMinutes(2));
        Assert.Equal(photo.Id, table.Hider.MostUrgentQuestion?.Id);
    }

    [Fact]
    public void Coins_come_from_questions_pay_for_dice_and_end_with_the_round()
    {
        var table = new HideTable().StartGame();
        var t = table.SeekingStart;
        table.Ask("cmp-latitude", t);
        Assert.Equal(40, table.Hider.Coins(0)); // paid when asked
        Assert.Equal(RollBlock.OpenQuestion, table.Hider.CanRoll(1, t));
        table.Answer(table.Seeker.Questions[0], t.AddMinutes(1), HiderAnswer.CannotDo);
        table.AskAndAnswer("radar-1", t.AddMinutes(2));
        Assert.Equal(70, table.Hider.Coins(0));
        Assert.Equal(RollBlock.NotEnoughCoins, table.Hider.CanRoll(2, t.AddMinutes(4)));
        Assert.Equal(RollBlock.NotHider, table.Seeker.CanRoll(1, t.AddMinutes(4)));

        var roll = table.Hider.CreateRoll(1, t.AddMinutes(4), new Random(3));
        table.Send(HideAndSeekMessages.RollDice(table.Hider, roll));
        Assert.All(table.Devices, d => Assert.Equal(20, d.Coins(0)));
        Assert.Equal(roll.Dice.Sum(), table.Seeker.CurseOf(table.Seeker.Rolls[0]).Sum);

        table.Find(t.AddMinutes(30));
        Assert.Equal(0, table.Hider.Coins(1));
    }

    [Fact]
    public void Double_fare_covers_the_next_three_questions()
    {
        var table = new HideTable().StartGame();
        var t = table.SeekingStart;
        table.AskAndAnswer("cmp-latitude", t);
        table.Roll("double-fare", t.AddMinutes(2));
        string[] ids = ["exact-roof", "exact-stairs", "exact-door", "exact-floors"];
        for (var i = 0; i < ids.Length; i++)
        {
            table.AskAndAnswer(ids[i], t.AddMinutes(3 + 2 * i));
        }

        Assert.Equal([40, 20, 20, 20, 10], table.Hider.Questions.Select(table.Hider.PriceOf));
        Assert.Empty(table.Seeker.ActiveCurses(t.AddMinutes(20)));
    }

    [Fact]
    public void Curses_block_questions_until_done_or_over()
    {
        var table = new HideTable().StartGame();
        var t = table.SeekingStart;
        var menu = table.Host.Settings.Menu;
        AskStatus Status(string id, DateTimeOffset at) => table.Seeker.CanAsk(menu.Find(id)!, at);

        var task = table.Roll("on-time", t);
        Assert.Equal(new AskStatus(AskBlock.Task), Status("exact-roof", t.AddMinutes(1)));
        table.Send(HideAndSeekMessages.ReportTask(table.Seeker, new TaskPayload(task.Id, false, t.AddMinutes(1))));
        Assert.Equal(new AskStatus(AskBlock.Task, t.AddMinutes(11)), Status("exact-roof", t.AddMinutes(2)));
        table.Send(HideAndSeekMessages.ReportTask(table.Seeker, new TaskPayload(task.Id, true, t.AddMinutes(12))));
        Assert.True(Status("exact-roof", t.AddMinutes(12)).IsAllowed);

        table.Roll("broken-cable", t.AddMinutes(20)); // 45 minutes, a third of it in the city
        Assert.Equal(new AskStatus(AskBlock.Cursed, t.AddMinutes(35)), Status("radar-1", t.AddMinutes(21)));
        Assert.True(Status("exact-roof", t.AddMinutes(21)).IsAllowed);

        table.Roll("closed-office", t.AddMinutes(25));
        Assert.Equal(new AskStatus(AskBlock.Cursed, t.AddMinutes(50)), Status("radar-1", t.AddMinutes(26)));
        Assert.True(Status("radar-1", t.AddMinutes(50)).IsAllowed);
    }

    [Fact]
    public void After_a_move_earlier_answers_no_longer_count()
    {
        var table = new HideTable().StartGame();
        var t = table.SeekingStart;
        table.AskAndAnswer("cmp-latitude", t);
        table.Hider.SetZone(World.At(0, 0));
        Assert.Single(table.Seeker.MapAnswers());

        table.Roll("new-hideout", t.AddMinutes(5));
        Assert.Empty(table.Seeker.MapAnswers());
        Assert.Null(table.Hider.Local.ZoneCenter);
        Assert.Equal(AskBlock.WrongPhase, table.Seeker.CanAsk(table.Host.Settings.Menu.Find("exact-roof")!, t.AddMinutes(6)).Block);
        table.AskAndAnswer("cmp-longitude", t.AddMinutes(21));
        Assert.Equal("cmp-longitude", Assert.Single(table.Seeker.MapAnswers()).Question.Id);
    }

    [Fact]
    public void The_curse_table_covers_every_sum()
    {
        var table = CurseTable.BuiltIn;
        Assert.Equal(Enumerable.Range(1, 21), table.Curses.Select(c => c.Sum));
        Assert.Equal("new-hideout", table.ForSum(60).Id);
        Assert.All(table.Curses, c => Assert.All(["pl", "en"], l => Assert.False(string.IsNullOrWhiteSpace(c.Text[l] + c.Title[l]))));
        Assert.Throws<System.Text.Json.JsonException>(() => CurseTable.Parse("""{"curses":[{"id":"a","sum":2,"effect":"duty","title":{"pl":"a"},"text":{"pl":"a"}}]}"""));

        var settings = new HideAndSeekSettings();
        Assert.Equal(TimeSpan.FromMinutes(20), settings.CurseTime(table.ForSum(19)));
        Assert.Equal(TimeSpan.FromMinutes(3), settings.CurseTime(table.ForSum(2))); // not scaled
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(2, 12, 1 / 36.0)]
    [InlineData(4, 21, 35 / 1296.0)] // 24..21: 1 + 4 + 10 + 20
    [InlineData(3, 19, 0)]
    public void Dice_odds(int dice, int sum, double expected) => Assert.Equal(expected, DiceOdds.AtLeast(dice, sum), 9);

    [Fact]
    public void A_walk_is_sent_without_its_place()
    {
        var walk = Enumerable.Range(0, 1000).Select(i => World.At(i, Math.Min(i, 500))).ToList();
        var shape = TraceShape.From(walk);
        Assert.InRange(shape.Count, 4, 400);
        Assert.Equal([0, 0], shape.Take(2));
        Assert.InRange(TraceShape.Length(shape), 1180, 1230);
        Assert.Empty(TraceShape.From(walk[..1]));
    }

    [Fact]
    public void Places_are_small_enough_for_a_message()
    {
        var places = Enumerable.Range(0, 1500).Select(i => new Place("node/123456789" + i, "Muzeum " + i, new GeoPoint(50 + i / 777.0, 20.123456789))).ToList();
        var spec = new QuestionSpec("cmp-museum", World.At(0, 0), Places: QuestionPlaces.Compact(places));
        var json = System.Text.Json.JsonSerializer.Serialize(spec, Core.Games.GameJson.Options);
        Assert.InRange(json.Length, 1000, 200 * 1024);
        Assert.Null(QuestionPlaces.Compact([]));
        Assert.Null(QuestionPlaces.Compact([.. places, .. places]));

        var region = QuestionPlaces.Region(World.Area, 10)!;
        Assert.True(GeoJson.ReadPolygonal(region[0].AreaGeoJson!).IsValid);
    }

    // ---- What an answer rules out ----------------------------------------------------------------------------

    /// <summary>
    /// The rule that must never break: whatever is asked, the answer suggested to the hider keeps their station on the
    /// map, even when they walk to another end of the zone afterwards.
    /// </summary>
    [Theory]
    [InlineData(HideAndSeekPreset.City, false)]
    [InlineData(HideAndSeekPreset.Expedition, false)]
    [InlineData(HideAndSeekPreset.City, true)]
    [InlineData(HideAndSeekPreset.Expedition, true)]
    public void Honest_answers_never_rule_out_the_hider(HideAndSeekPreset preset, bool expert)
    {
        var settings = new HideAndSeekSettings();
        settings.ApplyExpertMode(expert);
        settings.ApplyPreset(preset);
        var geometry = new QuestionGeometry(World.Area, World.Stations);
        var random = new Random(5);
        double Around(double center, double radius) => center + (random.NextDouble() * 2 - 1) * radius * 0.7;
        for (var game = 0; game < 25; game++)
        {
            var station = World.Stations[random.Next(World.Stations.Count)];
            var home = World.Projection.Project(station.Location);
            var (x, y) = (Around(home.X, settings.ZoneRadiusMeters), Around(home.Y, settings.ZoneRadiusMeters));
            var answers = new List<(MenuQuestion, AskedQuestion)>();
            foreach (var question in settings.Menu.Questions.Where(q => q.Kind is not (QuestionKind.Manual or QuestionKind.WalkToStation or QuestionKind.Altitude)))
            {
                var seekers = World.At(random.Next(-5000, 5000), random.Next(-5000, 5000));
                var spec = new QuestionSpec(
                    question.Id,
                    seekers,
                    RadiusMeters: question.Kind == QuestionKind.Radar ? settings.RadarRadius(question) ?? 3000 : null,
                    Places: question.Kind == QuestionKind.SameRegion ? QuestionPlaces.Region(World.Area, 10)
                        : [.. Enumerable.Range(0, 8).Select(i => World.PlaceAt("p" + i, random.Next(-5000, 5000), random.Next(-5000, 5000)))],
                    StationName: geometry.NearestStation(seekers)!.Name,
                    From: World.At(random.Next(-5000, 5000), random.Next(-5000, 5000)),
                    Weather: RandomWeather(random));

                // Small radars are asked in the end game, where the hider does not move; the others while they walk around.
                var isEndgame = question.Kind == QuestionKind.Radar && spec.RadiusMeters <= 2 * settings.ZoneRadiusMeters;
                var hider = isEndgame ? World.At(x, y) : World.At(Around(x, settings.ZoneRadiusMeters), Around(y, settings.ZoneRadiusMeters));
                var answer = geometry.Suggest(question, spec, hider, null);
                Assert.True(answer is not null, question.Id);
                Assert.NotNull(geometry.YesRegion(question, spec));
                answers.Add((question, new AskedQuestion { Id = Guid.NewGuid(), Round = 0, Spec = spec, AskedAt = HideTable.Start, Answer = answer }));
            }

            var result = EliminationEngine.Compute(World.Area, World.Stations, settings.ZoneRadiusMeters, answers);
            Assert.True(result.Stations.Single(s => s.Station.Id == station.Id).IsPossible, $"game {game}: the station is gone");
        }
    }

    private static WeatherGrid RandomWeather(Random random)
    {
        var (southWest, northEast) = World.Area.Bounds;
        return new(southWest.Latitude, southWest.Longitude, northEast.Latitude, northEast.Longitude, 5, 6, [.. Enumerable.Range(0, 30).Select(_ => Math.Round(random.NextDouble() * 9, 1))]);
    }

    [Fact]
    public void Weather_regions_are_exactly_where_the_value_is_higher()
    {
        var random = new Random(8);
        var geometry = new QuestionGeometry(World.Area, World.Stations);
        var settings = new HideAndSeekSettings();
        settings.ApplyExpertMode(true);
        var question = settings.Menu.Find("weather-temperature")!;
        for (var i = 0; i < 10; i++)
        {
            var spec = new QuestionSpec(question.Id, World.At(random.Next(-5000, 5000), random.Next(-5000, 5000)), Weather: RandomWeather(random));
            var region = geometry.YesRegion(question, spec)!;
            for (var n = 0; n < 100; n++)
            {
                var place = World.At(random.Next(-7000, 7000), random.Next(-7000, 7000)); // also beyond the grid
                if (region.IsEmpty || region.Boundary.Distance(TransitGames.Geo.Projection.GeometryFactories.Local.CreatePoint(World.Projection.Project(place))) > 5)
                {
                    Assert.Equal(geometry.Suggest(question, spec, place, null)!.IsYes, World.Contains(region, place));
                }
            }
        }

        Assert.True(geometry.YesRegion(question, new QuestionSpec(question.Id, World.At(0, 0), Weather: new(52, 20.9, 52.4, 21.1, 2, 2, [5, 5, 5, 5])))!.IsEmpty);
    }

    [Fact]
    public void Answers_rule_out_what_is_too_far_away()
    {
        var geometry = new QuestionGeometry(World.Area, World.Stations);
        var menu = new HideAndSeekSettings().Menu;
        EliminationResult After(string id, QuestionSpec spec, HiderAnswer answer, params string[] struck) => EliminationEngine.Compute(
            World.Area, World.Stations, 400, [(menu.Find(id)!, new AskedQuestion { Id = Guid.NewGuid(), Round = 0, Spec = spec, AskedAt = HideTable.Start, Answer = answer })], struck);

        var north = After("cmp-latitude", new QuestionSpec("cmp-latitude", World.At(0, 0)), HiderAnswer.Yes);
        Assert.Equal(28, north.RemainingStations); // rows at 0, 1500, 3000 and 4500; those at -1500 are more than 800 m away
        Assert.Equal(27, After("cmp-latitude", new QuestionSpec("cmp-latitude", World.At(0, 0)), HiderAnswer.Yes, World.Stations[^1].Id).RemainingStations);

        var near = After("radar-5", new QuestionSpec("radar-5", World.At(0, 0), RadiusMeters: 1000), HiderAnswer.Yes);
        Assert.Equal(5, near.RemainingStations); // within 1000 + 800 m
        Assert.Equal(49, near.TotalStations);
        Assert.Equal(49, After("cmp-latitude", new QuestionSpec("cmp-latitude", World.At(0, 0)), HiderAnswer.CannotDo).RemainingStations);
        Assert.Equal(49, After("cmp-latitude", new QuestionSpec("cmp-latitude"), HiderAnswer.Yes).RemainingStations); // the seekers had no GPS
        Assert.Null(geometry.YesRegion(menu.Find("cmp-altitude")!, new QuestionSpec("cmp-altitude", World.At(0, 0), 120)));
    }

    [Fact]
    public void A_small_radar_counts_exactly_for_the_hider_but_not_for_the_station()
    {
        var radar = new HideAndSeekSettings().Menu.Find("radar-3")!; // 250 m, asked in the zone
        var asked = new AskedQuestion
        {
            Id = Guid.NewGuid(), Round = 0, AskedAt = HideTable.Start, Answer = HiderAnswer.Yes, Spec = new QuestionSpec(radar.Id, World.At(300, 0), RadiusMeters: 250),
        };
        var result = EliminationEngine.Compute(World.Area, World.Stations, 400, [(radar, asked)]);
        Assert.Equal(World.At(0, 0), Assert.Single(result.Stations, s => s.IsPossible).Station.Location);
        Assert.True(World.Contains(result.PossibleLocal, World.At(400, 0)));
        Assert.False(World.Contains(result.PossibleLocal, World.At(0, 0)));
    }

    [Fact]
    public void Altitude_is_suggested_only_when_the_difference_is_clear()
    {
        var geometry = new QuestionGeometry(World.Area, World.Stations);
        var question = new HideAndSeekSettings().Menu.Find("cmp-altitude")!;
        var spec = new QuestionSpec(question.Id, World.At(0, 0), AltitudeMeters: 100);
        Assert.Null(geometry.Suggest(question, spec, World.At(10, 10), 105));
        Assert.Equal(HiderAnswer.Yes, geometry.Suggest(question, spec, World.At(10, 10), 140));
        Assert.Null(geometry.Suggest(question, spec, World.At(10, 10), null));
    }

    [Fact]
    public void Texts_follow_the_language()
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            var settings = new HideAndSeekSettings();
            var question = settings.Menu.Find("cmp-latitude")!;
            CultureInfo.CurrentUICulture = new CultureInfo("en");
            Assert.Equal("North", HideAndSeekTexts.Answer(question, HiderAnswer.Yes));
            Assert.Contains("25 min", settings.Curses.ForSum(20).LocalizedText(settings));
            CultureInfo.CurrentUICulture = new CultureInfo("pl-PL");
            Assert.Equal("Na południe", HideAndSeekTexts.Answer(question, HiderAnswer.No));
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}
