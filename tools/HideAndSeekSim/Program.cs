// Balance check of Hide and Seek: plays many rounds with the real menu, prices, cooldowns and curse table.
//   dotnet run -c Release --project tools/HideAndSeekSim [rounds]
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

var rounds = args.Length > 0 ? int.Parse(args[0]) : 1000;
Console.WriteLine($"{"preset",-11} {"hider",-9} {"hidden",9} {"p10",6} {"p90",6} {"questions",10} {"coins",6} {"rolls",6} {"dice",5} {"17+",6} {"21+",6} {"after 5 q.",11}");
var jobs = from preset in Enum.GetValues<HideAndSeekPreset>() from save in new[] { 2, 4, 6 } select (preset, save);
var lines = jobs.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount / 2)).Select(j => Simulation.Run(j.preset, j.save, j.preset == HideAndSeekPreset.City ? rounds : rounds / 2)).ToList();
lines.ForEach(Console.WriteLine);

internal static class Simulation
{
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
    public World(HideAndSeekPreset preset, Random random)
    {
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

        foreach (var (category, count) in new[] { ("airport", 12), ("university", 14), ("city", 35), ("hospital", 18), ("museum", city ? 25 : 200), ("park", 60) })
        {
            Places[category] = [.. Enumerable.Range(0, count).Select(i => new Place(category + i, category + i, Spread(1)))];
        }
    }

    public HideAndSeekSettings Settings { get; } = new();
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

        foreach (var (category, insight) in new[] { (QuestionCategory.Task, TaskInsight), (QuestionCategory.Photo, PhotoInsight) })
        {
            if (_possible.Count is > 1 and < 60 && IsOpen(category) && _settings.Menu.In(category).FirstOrDefault(q => !_asked.Contains(q.Id)) is { } question)
            {
                Pay(question);
                _possible = [.. _possible.Where(s => s.Id == _hider.Id || random.NextDouble() > insight)];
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
                StationName: world.Geometry.NearestStation(_seekers)?.Name);
            var yes = _possible.Count(s => world.Geometry.Suggest(question, spec, s.Location, null)?.IsYes == true);
            var no = _possible.Count - yes;
            var left = question.Kind is QuestionKind.Manual or QuestionKind.SameRegion or QuestionKind.Altitude
                ? _possible.Count * (1 - CompareInsight)
                : ((double)yes * yes + (double)no * no) / _possible.Count;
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
        Pay(asked.Question);
        var (angle, distance) = (random.NextDouble() * 2 * Math.PI, random.NextDouble() * _settings.ZoneRadiusMeters);
        var hider = World.Moved(_hider.Location, distance * Math.Cos(angle), distance * Math.Sin(angle));
        var truth = world.Geometry.Suggest(asked.Question, asked.Spec, hider, null)?.IsYes;
        _possible = truth is null
            ? [.. _possible.Where(s => s.Id == _hider.Id || random.NextDouble() > CompareInsight)]
            : [.. _possible.Where(s => s.Id == _hider.Id || world.Around[s.Id].Any(p => world.Geometry.Suggest(asked.Question, asked.Spec, p, null)?.IsYes == truth))];
    }

    private void Pay(MenuQuestion question)
    {
        var before = _possible.Count;
        _asked.Add(question.Id);
        _lastAsked[question.Category] = _now;
        var price = _settings.Menu.Prices[question.Category] * (_doubled-- > 0 ? 2 : 1);
        (_balance, Coins) = (_balance + price, Coins + price);
        if (++Questions == 5)
        {
            LeftAfterFive = (double)before / world.Stations.Count;
        }
    }

    private void SpendCoins(bool inZone)
    {
        var dice = _balance / _settings.DiePrice;
        if (dice < (inZone ? 1 : saveForDice))
        {
            return;
        }

        var sum = Enumerable.Range(0, dice).Sum(_ => random.Next(1, 7));
        (_balance, Rolls, Dice, Best) = (_balance - dice * _settings.DiePrice, Rolls + 1, Dice + dice, Math.Max(Best, sum));
        var curse = _settings.Curses.ForSum(sum);
        var minutes = _settings.CurseTime(curse).TotalMinutes;
        switch (curse.Effect)
        {
            case CurseEffect.TaskBeforeQuestion:
                // Finding the thing or the place, plus failed attempts.
                _now += 4 + curse.Sum * 0.6 + (random.NextDouble() < 0.4 ? curse.RetryMinutes : 0);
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
                Pay(question);
                left *= PreciseSpeedUp;
            }

            SpendCoins(inZone: true);
            if (_hider.Id != hiderBefore.Id)
            {
                return false;
            }
        }

        _now += left;
        return true;
    }
}
