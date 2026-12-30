// Balance check of Hide and Seek: plays many rounds with the real menu, prices, cooldowns and curse table.
//   dotnet run -c Release --project tools/HideAndSeekSim [rounds] [expert]
// The players are a model, not people: seekers always ask the question that splits the remaining stations best and
// ride towards them; photos, tasks and the search on foot are probabilities (see the constants). Read the results as
// "what changes when a number changes", not as a forecast of a real game.
using TransitGames.Core.Geography;
using TransitGames.Core.Stations;
using TransitGames.Games.HideAndSeek;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Places;
using TransitGames.Geo.Weather;
using TransitGames.Games.HideAndSeek.Cards;

var rounds = args.Length > 0 ? int.Parse(args[0]) : 1000;
if (args.Contains("expert"))
{
    Console.WriteLine($"{"preset",-11} {"hidden",7} {"bonus",6} {"score",6} {"p10",6} {"p90",6} {"questions",10} {"no",5} {"drawn",6} {"refused",8} {"swapped",8} {"curses",7} {"moved",6} {"after 5 q.",11}");
    Enum.GetValues<HideAndSeekPreset>().AsParallel().AsOrdered().Select(p => Simulation.RunExpert(p, p == HideAndSeekPreset.City ? rounds : rounds / 2)).ToList().ForEach(Console.WriteLine);
    return;
}

Console.WriteLine($"{"preset",-11} {"hider",-9} {"hidden",9} {"p10",6} {"p90",6} {"questions",10} {"coins",6} {"rolls",6} {"dice",5} {"17+",6} {"21+",6} {"after 5 q.",11}");
var jobs = from preset in Enum.GetValues<HideAndSeekPreset>() from save in new[] { 2, 4, 6 } select (preset, save);
var lines = jobs.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount / 2)).Select(j => Simulation.Run(j.preset, j.save, j.preset == HideAndSeekPreset.City ? rounds : rounds / 2)).ToList();
lines.ForEach(Console.WriteLine);

internal static class Simulation
{
    public static string RunExpert(HideAndSeekPreset preset, int rounds)
    {
        var random = new Random(17);
        var world = new World(preset, random, expert: true);
        var results = Enumerable.Range(0, rounds).Select(_ => new Round(world, 0, random).Play()).ToList();
        var scores = results.Select(r => r.Hidden + r.Bonus).Order().ToList();
        string Time(double minutes) => $"{(int)minutes / 60}:{(int)minutes % 60:00}";
        return $"{preset,-11} {Time(results.Average(r => r.Hidden)),7} {Time(results.Average(r => r.Bonus)),6} {Time(scores.Average()),6} {Time(scores[scores.Count / 10]),6} {Time(scores[scores.Count * 9 / 10]),6} "
            + $"{results.Average(r => r.Questions),10:0.0} {results.Sum(r => r.Misses) / (double)results.Sum(r => r.Guesses),5:P0} {results.Average(r => r.Drawn),6:0.0} {results.Average(r => r.Refused),8:0.0} {results.Average(r => r.Swapped),8:0.0} "
            + $"{results.Average(r => r.Rolls),7:0.0} {results.Average(r => r.Moved ? 1.0 : 0),6:P0} {results.Average(r => r.LeftAfterFive),11:P1}";
    }

    public static string Run(HideAndSeekPreset preset, int saveForDice, int rounds)
    {
        var random = new Random(17);
        var world = new World(preset, random);
        var results = Enumerable.Range(0, rounds).Select(_ => new Round(world, saveForDice, random).Play()).ToList();
        var times = results.Select(r => r.Hidden).Order().ToList();
        string Time(double minutes) => $"{(int)minutes / 60}:{(int)minutes % 60:00}";
        return $"{preset,-11} {"saves " + saveForDice,-9} {Time(times.Average()),9} {Time(times[times.Count / 10]),6} {Time(times[times.Count * 9 / 10]),6} "
            + $"{results.Average(r => r.Questions),10:0.0} {results.Average(r => r.Coins),6:0} {results.Average(r => r.Rolls),6:0.0} {results.Average(r => r.Dice),5:0.0} "
            + $"{results.Average(r => r.Best >= 17 ? 1.0 : 0),6:P0} {results.Average(r => r.Best >= 21 ? 1.0 : 0),6:P0} {results.Average(r => r.LeftAfterFive),11:P1}";
    }
}

/// <summary>A made-up region with stations denser towards the middle, and places for the comparisons.</summary>
internal sealed class World
{
    public World(HideAndSeekPreset preset, Random random, bool expert = false)
    {
        Settings.ApplyExpertMode(expert);
        Settings.ApplyPreset(preset);
        var city = preset == HideAndSeekPreset.City;
        HalfSize = city ? 9_000 : 280_000;
        SpeedPerMinute = city ? 300 : 1000; // door to door, waiting included: 18 and 60 km/h
        SearchMinutes = city ? 25 : 55;
        GeoPoint At(double x, double y) => new(52 + y / 111_320, 19.5 + x / (111_320 * Math.Cos(52 * Math.PI / 180)));
        GeoPoint Spread(double power) => At(Side() * HalfSize, Side() * HalfSize);
        double Side() => (random.Next(2) == 0 ? -1 : 1) * Math.Pow(random.NextDouble(), 1.4);
        Area = GameArea.FromVertices("Sim", [At(-HalfSize, -HalfSize), At(HalfSize, -HalfSize), At(HalfSize, HalfSize), At(-HalfSize, HalfSize)]);
        Stations = [.. Enumerable.Range(0, city ? 180 : 900).Select(i => new Station { Id = "s" + i, Name = RandomName(random), Location = Spread(1.4) })];
        Geometry = new QuestionGeometry(Area, Stations);
        var reach = 2 * Settings.ZoneRadiusMeters;
        foreach (var station in Stations)
        {
            // Everywhere the hider may have answered from when this is the station of the zone (as in the app).
            Around[station.Id] =
            [
                station.Location,
                .. Enumerable.Range(0, 8).Select(i => Moved(station.Location, reach * Math.Cos(i * Math.PI / 4), reach * Math.Sin(i * Math.PI / 4))),
            ];
        }

        foreach (var (category, count) in new[] { ("airport", 12), ("university", 14), ("city", 35), ("hospital", 18), ("museum", city ? 25 : 200), ("park", 60),
            ("cinema", city ? 14 : 200), ("theatre", city ? 12 : 120), ("courthouse", city ? 5 : 150), ("zoo", 40), ("castle", 200), ("golf", 40),
            ("library", 60), ("mall", 15), ("stadium", 12), ("swimming", 18), ("police", 12), ("fire", 14) })
        {
            Places[category] = [.. Enumerable.Range(0, count).Select(i => new Place(category + i, category + i, Spread(1)))];
        }
    }

    public HideAndSeekSettings Settings { get; } = new();

    /// <summary>A smooth field of values, different for every question.</summary>
    public WeatherGrid RandomWeather(Random random)
    {
        var (southWest, northEast) = Area.Bounds;
        var (a, b, phase) = (random.NextDouble() * 5 - 2.5, random.NextDouble() * 5 - 2.5, random.NextDouble() * 6);
        return new(southWest.Latitude, southWest.Longitude, northEast.Latitude, northEast.Longitude, 10, 10,
            [.. Enumerable.Range(0, 100).Select(i => a * (i / 10) / 9.0 + b * (i % 10) / 9.0 + Math.Sin(phase + i / 10 * 0.7) + Math.Cos(phase * 2 + i % 10 * 0.8))]);
    }

    public GameArea Area { get; }
    public QuestionGeometry Geometry { get; }
    public IReadOnlyList<Station> Stations { get; }
    public Dictionary<string, IReadOnlyList<Place>> Places { get; } = [];
    public Dictionary<string, IReadOnlyList<GeoPoint>> Around { get; } = [];
    public double HalfSize { get; }
    public double SpeedPerMinute { get; }

    /// <summary>Average search on foot in the zone, before precise questions shorten it.</summary>
    public double SearchMinutes { get; }

    public static GeoPoint Moved(GeoPoint from, double east, double north) =>
        new(from.Latitude + north / 111_320, from.Longitude + east / (111_320 * Math.Cos(from.Latitude * Math.PI / 180)));

    private static string RandomName(Random random) => new([.. Enumerable.Range(0, random.Next(4, 18)).Select(_ => (char)('a' + random.Next(26)))]);
}

internal sealed class Round(World world, int saveForDice, Random random)
{
    // How much a manual answer tells: the chance that a wrong station is recognized as wrong.
    private const double PhotoInsight = 0.35;
    private const double TaskInsight = 0.3;
    private const double CompareInsight = 0.45;
    private const double PreciseSpeedUp = 0.82;

    private readonly HideAndSeekSettings _settings = world.Settings;
    private readonly HashSet<string> _asked = [];
    private readonly Dictionary<QuestionCategory, double> _lastAsked = [];
    private readonly Dictionary<QuestionCategory, double> _bannedUntil = [];
    private double _now;
    private double _paused;
    private int _balance;
    private int _doubled;
    private GeoPoint _seekers;
    private Station _hider = world.Stations[0];
    private List<Station> _possible = [];

    public double Hidden { get; private set; }
    public int Questions { get; private set; }
    public int Coins { get; private set; }
    public int Rolls { get; private set; }
    public int Dice { get; private set; }
    public int Best { get; private set; }
    public double LeftAfterFive { get; private set; } = 1;

    // Expert mode.
    public double Bonus { get; private set; }
    public int Guesses { get; private set; }
    public int Misses { get; private set; }
    public int Drawn { get; private set; }
    public int Refused { get; private set; }
    public int Swapped { get; private set; }
    public bool Moved { get; private set; }

    private readonly List<(CardDefinition Card, double Minutes)> _hand = [];
    private readonly List<CardDefinition> _deck = [.. world.Settings.Deck.Cards.SelectMany(c => Enumerable.Repeat(c, c.Count))];
    private int _room = world.Settings.HandLimit;
    private bool _keepsMore;

    private double Scale => _settings.BonusTimePercent / 100.0;

    /// <summary>What a card is worth to a sensible hider, in minutes.</summary>
    private double Value((CardDefinition Card, double Minutes) held) => held.Card.Kind switch
    {
        CardKind.Bonus => held.Minutes,
        CardKind.RandomBonus => 35 * Scale,
        CardKind.Refusal => 45 * Scale,
        CardKind.Swap => 22 * Scale,
        CardKind.Copy => _hand.Where(h => h.Card.IsBonus).Select(h => h.Minutes).DefaultIfEmpty(20 * Scale).Max(),
        CardKind.Trade => 18 * Scale,
        CardKind.Room => 60 * Scale,
        _ => 26 * Scale + (held.Card.Curse!.Minutes > 0 ? _settings.CurseTime(held.Card.Curse).TotalMinutes * 0.3 : 0),
    };

    private void Draw(int count, int keep)
    {
        var drawn = new List<(CardDefinition Card, double Minutes)>();
        for (var i = 0; i < count; i++)
        {
            if (_deck.Count == 0)
            {
                _deck.AddRange(_settings.Deck.Cards.SelectMany(c => Enumerable.Repeat(c, c.Count)));
            }

            var index = random.Next(_deck.Count);
            var card = _deck[index];
            _deck.RemoveAt(index);
            drawn.Add((card, card.IsBonus ? _settings.BonusMinutes(card.Minutes * (card.Kind == CardKind.RandomBonus ? random.Next(1, 7) : 1)) : 0));
        }

        Drawn += count;
        _hand.AddRange(drawn.OrderByDescending(Value).Take(keep));
        while (_hand.Count > _room)
        {
            _hand.Remove(_hand.MinBy(Value));
        }
    }

    /// <summary>Plays what is worth more on the table than in the hand.</summary>
    private void PlayCards()
    {
        for (var i = 0; i < _hand.Count; i++)
        {
            var held = _hand[i];
            var cheapest = _hand.Where((_, n) => n != i).OrderBy(Value).Take(held.Card.Discard).ToList();
            if (cheapest.Count < held.Card.Discard || held.Card.Kind is not (CardKind.Room or CardKind.Trade or CardKind.Curse)
                || held.Card.DiscardAll && _hand.Sum(Value) > 90 * Scale
                || !held.Card.DiscardAll && cheapest.Sum(Value) > (held.Card.Kind == CardKind.Trade ? 14 * held.Card.Discard * Scale : 30 * Scale))
            {
                continue;
            }

            _hand.RemoveAt(i);
            cheapest.ForEach(c => _hand.Remove(c));
            if (held.Card.DiscardAll)
            {
                _hand.Clear();
                Moved = true;
            }

            if (held.Card.Kind == CardKind.Room)
            {
                _room++;
            }

            if (held.Card.Curse is { } curse)
            {
                Rolls++;
                Suffer(curse, 14);
            }

            if (held.Card.Draw > 0)
            {
                Draw(held.Card.Draw, held.Card.Draw);
            }

            i = -1; // the hand has changed
        }
    }

    /// <summary>A question in the expert mode: a card may take it away, otherwise it brings cards.</summary>
    /// <returns>False when it is not answered.</returns>
    private bool PayWithCards(MenuQuestion question, bool? isYes, double leaves)
    {
        var isGuess = question.Category is not (QuestionCategory.Photo or QuestionCategory.Weather);
        if (leaves < 0.55 && _hand.FindIndex(h => h.Card.Kind == CardKind.Refusal) is >= 0 and var refusal)
        {
            _hand.RemoveAt(refusal);
            Refused++;
            _asked.Remove(question.Id);
            return false;
        }

        if (leaves < 0.4 && _hand.FindIndex(h => h.Card.Kind == CardKind.Swap) is >= 0 and var swap)
        {
            _hand.RemoveAt(swap);
            Swapped++;
            _asked.Remove(question.Id);
            Draw(2, 1); // the other question is answered instead and rarely says much
            return false;
        }

        var miss = isGuess && isYes == false;
        Guesses += isGuess ? 1 : 0;
        Misses += miss ? 1 : 0;
        var (draw, keep) = question.Category == QuestionCategory.Photo ? (1, 1) : miss ? (4, 2) : (2, 1);
        if (_doubled-- > 0)
        {
            (draw, keep) = (draw * 2, keep * 2);
        }

        if (_keepsMore)
        {
            (draw, keep) = question.Category == QuestionCategory.Photo ? (0, 0) : (draw, keep + 1);
        }

        Draw(draw, keep);
        PlayCards();
        return true;
    }

    public Round Play()
    {
        _seekers = world.Stations[random.Next(world.Stations.Count)].Location;
        Hide(_settings.HidingTime.TotalMinutes * 0.8);
        while (_now < _settings.GameDuration.TotalMinutes)
        {
            AskWhatHelps();
            SpendCoins(inZone: false);
            var target = _possible.MinBy(s => s.Location.DistanceTo(Middle()) + s.Location.DistanceTo(_seekers) * 0.5)!;
            if (_possible.Count > 6)
            {
                // Ride towards the middle of what is left, asking on the way.
                Ride(target.Location, maxMinutes: 10);
                continue;
            }

            target = _possible.MinBy(s => s.Location.DistanceTo(_seekers))!;
            Ride(target.Location, maxMinutes: double.MaxValue);
            if (target.Id == _hider.Id)
            {
                if (Search())
                {
                    break;
                }
            }
            else
            {
                _now += 4; // look around the wrong station
                _possible.Remove(target);
            }
        }

        Hidden = _now - _paused;
        var best = _hand.Where(h => h.Card.IsBonus).Select(h => h.Minutes).DefaultIfEmpty().Max();
        Bonus = _hand.Sum(h => h.Card.Kind == CardKind.Copy ? best : h.Minutes);
        return this;
    }

    private void Hide(double travelMinutes)
    {
        var reach = travelMinutes * world.SpeedPerMinute;
        var near = world.Stations.Where(s => s.Location.DistanceTo(_seekers) <= reach).ToList();
        _hider = near[random.Next(near.Count)];
        _possible = near;
    }

    private GeoPoint Middle() => new(_possible.Average(s => s.Location.Latitude), _possible.Average(s => s.Location.Longitude));

    private void Ride(GeoPoint to, double maxMinutes)
    {
        var distance = _seekers.DistanceTo(to);
        var minutes = Math.Min(maxMinutes, distance / world.SpeedPerMinute + 1);
        var part = distance < 1 ? 1 : Math.Min(1, minutes * world.SpeedPerMinute / distance);
        _seekers = new GeoPoint(_seekers.Latitude + (to.Latitude - _seekers.Latitude) * part, _seekers.Longitude + (to.Longitude - _seekers.Longitude) * part);
        _now += minutes;
    }

    private bool IsOpen(QuestionCategory category) =>
        _now >= _bannedUntil.GetValueOrDefault(category)
        && _now - _lastAsked.GetValueOrDefault(category, double.MinValue / 2) >= _settings.CategoryCooldown.TotalMinutes;

    private void AskWhatHelps()
    {
        if (_possible.Count > 1 && IsOpen(QuestionCategory.Compare) && BestSplit(QuestionCategory.Compare) is { } compare)
        {
            Ask(compare);
        }

        if (_possible.Count > 1 && IsOpen(QuestionCategory.Radar) && BestSplit(QuestionCategory.Radar) is { } radar)
        {
            Ask(radar);
        }

        if (_settings.ExpertMode && _possible.Count > 1 && IsOpen(QuestionCategory.Weather) && BestSplit(QuestionCategory.Weather) is { } weather)
        {
            Ask(weather);
        }

        foreach (var (category, insight) in new[] { (QuestionCategory.Task, TaskInsight), (QuestionCategory.Photo, PhotoInsight) })
        {
            if (_possible.Count is > 1 and < 60 && IsOpen(category) && _settings.Menu.In(category).FirstOrDefault(q => !_asked.Contains(q.Id)) is { } question)
            {
                var before = _hider;
                if (Pay(question, null, 1 - insight) && _hider.Id == before.Id)
                {
                    _possible = [.. _possible.Where(s => s.Id == _hider.Id || random.NextDouble() > insight)];
                }
            }
        }
    }

    /// <summary>The unused question whose answer leaves the fewest stations on average.</summary>
    private (MenuQuestion Question, QuestionSpec Spec)? BestSplit(QuestionCategory category)
    {
        ((MenuQuestion, QuestionSpec)? Question, double Left) best = (null, _possible.Count * 0.85);
        foreach (var question in _settings.Menu.In(category).Where(q => !_asked.Contains(q.Id)))
        {
            var spec = new QuestionSpec(
                question.Id,
                _seekers,
                RadiusMeters: question.Kind == QuestionKind.Radar ? _settings.RadarRadius(question) ?? Median() : null,
                Places: question.Place is { } place ? world.Places[place] : null,
                StationName: world.Geometry.NearestStation(_seekers)?.Name,
                Weather: question.Kind == QuestionKind.MoreWeather ? world.RandomWeather(random) : null);
            var yes = _possible.Count(s => world.Geometry.Suggest(question, spec, s.Location, null)?.IsYes == true);
            var no = _possible.Count - yes;
            var left = question.Kind is QuestionKind.Manual or QuestionKind.SameRegion or QuestionKind.Altitude
                ? _possible.Count * (1 - CompareInsight)
                : ((double)yes * yes + (double)no * no) / _possible.Count;
            if (_settings.ExpertMode && category != QuestionCategory.Weather && left < _possible.Count)
            {
                left += _possible.Count * 0.15 * no / _possible.Count; // a miss is expensive
            }

            if (left < best.Left)
            {
                best = ((question, spec), left);
            }
        }

        return best.Question;

        double Median() => _possible.Select(s => s.Location.DistanceTo(_seekers)).Order().ElementAt(_possible.Count / 2);
    }

    private void Ask((MenuQuestion Question, QuestionSpec Spec) asked)
    {
        var (angle, distance) = (random.NextDouble() * 2 * Math.PI, random.NextDouble() * _settings.ZoneRadiusMeters);
        var hider = World.Moved(_hider.Location, distance * Math.Cos(angle), distance * Math.Sin(angle));
        var truth = world.Geometry.Suggest(asked.Question, asked.Spec, hider, null)?.IsYes;
        List<Station> after = truth is null
            ? [.. _possible.Where(s => s.Id == _hider.Id || random.NextDouble() > CompareInsight)]
            : [.. _possible.Where(s => s.Id == _hider.Id || world.Around[s.Id].Any(p => world.Geometry.Suggest(asked.Question, asked.Spec, p, null)?.IsYes == truth))];
        var before = _hider;
        if (Pay(asked.Question, truth ?? random.Next(2) == 0, (double)after.Count / _possible.Count) && _hider.Id == before.Id)
        {
            _possible = after;
        }
    }

    /// <param name="leaves">The share of stations its answer leaves.</param>
    /// <returns>False when a card took the question away.</returns>
    private bool Pay(MenuQuestion question, bool? isYes, double leaves)
    {
        var before = _possible.Count;
        _asked.Add(question.Id);
        _lastAsked[question.Category] = _now;
        if (++Questions == 5)
        {
            LeftAfterFive = (double)before / world.Stations.Count;
        }

        if (_settings.ExpertMode)
        {
            return PayWithCards(question, isYes, leaves);
        }

        var price = _settings.Menu.Prices[question.Category] * (_doubled-- > 0 ? 2 : 1);
        (_balance, Coins) = (_balance + price, Coins + price);
        return true;
    }

    private void SpendCoins(bool inZone)
    {
        var dice = _balance / _settings.DiePrice;
        if (_settings.ExpertMode || dice < (inZone ? 1 : saveForDice))
        {
            return;
        }

        var sum = Enumerable.Range(0, dice).Sum(_ => random.Next(1, 7));
        (_balance, Rolls, Dice, Best) = (_balance - dice * _settings.DiePrice, Rolls + 1, Dice + dice, Math.Max(Best, sum));
        var curse = _settings.Curses.ForSum(sum);
        Suffer(curse, curse.Sum);
    }

    /// <param name="weight">How hard its task is, as a sum of the dice table.</param>
    private void Suffer(CurseDefinition curse, int weight)
    {
        var minutes = _settings.CurseTime(curse).TotalMinutes;
        switch (curse.Effect)
        {
            case CurseEffect.TaskBeforeQuestion:
                // Finding the thing or the place, plus failed attempts.
                _now += 4 + weight * 0.6 + (random.NextDouble() < 0.4 ? curse.RetryMinutes : 0);
                break;
            case CurseEffect.NoQuestions:
                Ban(minutes, Enum.GetValues<QuestionCategory>());
                break;
            case CurseEffect.NoCategories:
                Ban(minutes, [.. curse.Categories]);
                break;
            case CurseEffect.HonourTime:
                _now += minutes * 0.8;
                break;
            case CurseEffect.NoMap:
                _now += minutes * 0.3;
                break;
            case CurseEffect.DoublePay:
                _doubled = curse.Count;
                break;
            case CurseEffect.KeepMore:
                _keepsMore = true;
                break;
            case CurseEffect.CardPerStop:
                Draw(3, 3);
                break;
            case CurseEffect.OnlyUntilHit:
                Ban(_settings.CategoryCooldown.TotalMinutes * 2, [QuestionCategory.Compare, QuestionCategory.Weather, QuestionCategory.Thermometer]);
                break;
            case CurseEffect.Relocate:
                _now += _settings.RelocationTime.TotalMinutes;
                _paused += _settings.RelocationTime.TotalMinutes;
                var start = _hider.Location;
                var near = world.Stations.Where(s => s.Location.DistanceTo(start) <= _settings.RelocationTime.TotalMinutes * 0.8 * world.SpeedPerMinute).ToList();
                _possible = near;
                _hider = near[random.Next(near.Count)];
                break;
        }

        void Ban(double length, IReadOnlyList<QuestionCategory> categories)
        {
            foreach (var category in categories)
            {
                _bannedUntil[category] = _now + length;
            }
        }
    }

    /// <summary>The search on foot; false when the hider got away to another place.</summary>
    private bool Search()
    {
        var hiderBefore = _hider;
        var left = -Math.Log(1 - random.NextDouble() * 0.98) * world.SearchMinutes + 3;
        foreach (var question in _settings.Menu.In(QuestionCategory.Precise))
        {
            if (left <= 8)
            {
                break;
            }

            _now += 8;
            left -= 8;
            if (_now >= _bannedUntil.GetValueOrDefault(QuestionCategory.Precise))
            {
                Pay(question, null, 1);
                left *= PreciseSpeedUp;
            }

            SpendCoins(inZone: true);
            if (_hider.Id != hiderBefore.Id)
            {
                return false;
            }
        }

        if (_settings.ExpertMode)
        {
            // Photos from where the hider sits take the place of precise questions; one goes out per cooldown.
            for (var i = 0; i < 3 && left > 8; i++)
            {
                var step = Math.Min(left - 4, _settings.CategoryCooldown.TotalMinutes);
                (_now, left) = (_now + step, (left - step) * PreciseSpeedUp);
                Draw(1, 1);
                PlayCards();
                if (_hider.Id != hiderBefore.Id)
                {
                    return false;
                }
            }
        }

        _now += left;
        return true;
    }
}
