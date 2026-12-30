using System.Globalization;
using System.Text.Json;
using TransitGames.Core.Games;
using TransitGames.Core.Stations;
using TransitGames.Games.StationControl;
using TransitGames.Games.StationControl.Challenges;
using TransitGames.Geo.Areas;
using TransitGames.Geo.Network;
using TransitGames.Geo.Overpass;
using TransitGames.Geo.Stations;

// Balance of "Station by Station" on a real network, with the game's own rules, deck and values.
// A model, not people: read it as "what changes when I change a number".
//
//   fetch <file> <south> <west> <north> <east> <modes>      e.g. fetch waw.json 52.10 20.85 52.37 21.25 "Rail, Subway"
//   run <file> <City|Expedition> [games] [name=value ...]   e.g. run waw.json City 200 MaxLead=5 StealShare=30
//
// The downloaded network is OpenStreetMap data (ODbL) and stays out of the repository.

if (args.Length >= 7 && args[0] == "fetch")
{
    double D(int i) => double.Parse(args[i], CultureInfo.InvariantCulture);
    var modes = Enum.Parse<TransitModes>(args[6]);
    var area = GameArea.FromVertices("sim", [new(D(2), D(3)), new(D(2), D(5)), new(D(4), D(5)), new(D(4), D(3))]);
    var client = new OverpassClient(new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, new OverpassOptions());
    var (southWest, northEast) = area.Bounds;
    var response = await client.QueryAsync(OverpassQueries.Stations(southWest, northEast, modes));
    var stations = StationDeduplicator.Deduplicate(OverpassStationParser.Parse(response, modes), area.Projection);
    var links = await new NetworkService(client).DownloadAsync(area, stations);
    File.WriteAllText(args[1], JsonSerializer.Serialize(new NetworkFile([.. stations], [.. links]), GameJson.Options));
    Console.WriteLine($"{stations.Count} stations, {links.Count} links");
    return;
}

if (args.Length < 3 || args[0] != "run")
{
    Console.WriteLine("fetch <file> <south> <west> <north> <east> <modes> | run <file> <City|Expedition> [games] [name=value ...]");
    return;
}

var network = JsonSerializer.Deserialize<NetworkFile>(File.ReadAllText(args[1]), GameJson.Options)!;
var preset = Enum.Parse<StationControlPreset>(args[2]);
var games = args.Length > 3 ? int.Parse(args[3], CultureInfo.InvariantCulture) : 100;
var options = args.Skip(4).Select(a => a.Split('=')).ToDictionary(a => a[0], a => int.Parse(a[1], CultureInfo.InvariantCulture));
var results = new GameStats[games];
Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i => results[i] = new Simulation(network, preset, options, new Random(i)).Run());

var count = results[0].StationCount;
Console.WriteLine($"{Path.GetFileNameWithoutExtension(args[1])} {preset}: {count} stations, {results[0].StartingChips} chips, rewards {results[0].RewardPercent}%, {games} games {string.Join(' ', args.Skip(4))}");
Console.WriteLine($"  free at the end {results.Average(r => r.Free) / count:P0} (10–90%: {P(r => r.Free, 0.1) / count:P0}–{P(r => r.Free, 0.9) / count:P0})");
Console.WriteLine($"  margin of stations {results.Average(r => r.Margin):0.0} ({results.Average(r => r.Margin) / count:P0}); decided by 3 stations or fewer {results.Average(r => r.Margin <= 3 ? 1 : 0):P0}");
Console.WriteLine($"  changes of the lead {results.Average(r => r.LeadChanges):0.0}; leader at half time wins {results.Average(r => r.HalfLeaderWins):P0}");
Console.WriteLine($"  challenges done per team {results.Average(r => r.Done) / 2:0.0}, failed {results.Average(r => r.Failed) / 2:0.0}; of the deck used {results.Average(r => r.SitesUsed):0} (all: {results.Average(r => r.SitesUsed >= r.Sites ? 1 : 0):P0})");
Console.WriteLine($"  multipliers {results.Average(r => r.Multipliers):0.0} worth {Avg(r => r.MultiplierChips, r => r.Multipliers):0}, steals {results.Average(r => r.Steals):0.0} worth {Avg(r => r.StealChips, r => r.Steals):0}, set rewards worth {Avg(r => r.FixedChips, r => r.Fixed):0}");
Console.WriteLine($"  team with more steals wins {results.Where(r => r.StealEdge != 0).Select(r => r.StealEdge > 0 ? 1.0 : 0).DefaultIfEmpty(0).Average():P0} ({results.Count(r => r.StealEdge != 0)} games)");
Console.WriteLine($"  stations taken from the rival {results.Average(r => r.Taken):0.0}; tolls paid {results.Average(r => r.Tolls):0.0}; time without chips {results.Average(r => r.BrokeShare):P0}; chips left {results.Average(r => r.ChipsLeft) / 2:0}");
Console.WriteLine($"  time: riding {results.Average(r => r.Riding):P0}, waiting for trains {results.Average(r => r.Waiting):P0}, stuck {results.Average(r => r.Idle):P0}, the rest challenges (and nights)");
Console.WriteLine($"  style: spreading beats stacking {results.Where(r => r.SpreaderWins is not null).Average(r => r.SpreaderWins):P0}");

double P(Func<GameStats, int> value, double share) => results.Select(value).Order().ElementAt((int)(share * (results.Length - 1)));
double Avg(Func<GameStats, int> sum, Func<GameStats, int> n) => results.Sum(sum) / Math.Max(1.0, results.Sum(n));

internal sealed record NetworkFile(List<Station> Stations, List<StationLink> Links);

internal sealed record GameStats
{
    public int StationCount, StartingChips, RewardPercent, Free, Margin, LeadChanges, Done, Failed, Sites, SitesUsed, Multipliers, MultiplierChips, Steals, StealChips, Fixed, FixedChips, StealEdge, Taken, Tolls, ChipsLeft;
    public double HalfLeaderWins, BrokeShare;
    public double Idle, Waiting, Riding;
    public double? SpreaderWins;
}

internal sealed class Simulation
{
    private static readonly DateTimeOffset Start = new(2027, 5, 3, 8, 0, 0, TimeSpan.Zero);
    private readonly StationControlSettings _settings;
    private readonly Random _random;
    private readonly List<Move> _moves = [];
    private readonly Dictionary<string, Player> _players;
    private readonly double _metersPerMinute;
    private readonly double _wait;
    private Board _board;

    public Simulation(NetworkFile network, StationControlPreset preset, Dictionary<string, int> options, Random random)
    {
        _random = random;
        _settings = new StationControlSettings { TimeZoneId = "UTC" };
        _settings.ApplyPreset(preset);

        // One connected piece, like the app: stations without lines are left out.
        var all = new NetworkGraph(network.Stations, network.Links);
        _settings.Stations = Largest(network, all);
        var ids = _settings.Stations.Select(s => s.Id).ToHashSet();
        _settings.SetNetwork(network.Links.Where(l => ids.Contains(l.A) && ids.Contains(l.B)));
        if (options.TryGetValue("MaxLead", out var lead)) _settings.MaxLead = lead;
        if (options.TryGetValue("Chips", out var chips)) _settings.StartingChips = chips;
        if (options.TryGetValue("RewardPercent", out var percent)) _settings.RewardPercent = percent;
        if (options.TryGetValue("MaxOpen", out var open)) _settings.MaxOpenChallenges = open;
        if (options.TryGetValue("Hours", out var hours)) _settings.GameDuration = TimeSpan.FromHours(hours);
        if (options.TryGetValue("StealShare", out var steal) | options.TryGetValue("MultiplierShare", out var multiplier))
        {
            _settings.CardsJson = JsonSerializer.Serialize(ChallengeDeck.BuiltIn.Select(c =>
                c.Kind == ChallengeKind.Steal && steal > 0 ? c with { Reward = steal } : c.Kind == ChallengeKind.Multiplier && multiplier > 0 ? c with { Reward = multiplier } : c), GameJson.Options);
        }

        // Map places do not matter here: every card may lie at any station.
        var deck = _settings.LoadCards().Select(c => c with { Places = c.Kind == ChallengeKind.Steal ? [ChallengePlaces.Hub] : [ChallengePlaces.Station] }).ToList();
        _settings.Challenges = ChallengeSiteBuilder.Build(deck, _settings.Stations, _settings.Network, [], [], random);
        (_metersPerMinute, _wait) = preset == StationControlPreset.Expedition ? (55_000 / 60.0, 20) : (32_000 / 60.0, 5);

        var hub = _settings.Stations.OrderByDescending(s => _settings.Network.Degree(s.Id)).First();
        var spreaderFirst = random.Next(2) == 0;
        _players = Teams.All.ToDictionary(t => t, t => new Player(t, hub.Id, IsSpreader: (t == Teams.First) == spreaderFirst));
        _board = new Board(_settings, Start, []);
    }

    public GameStats Run()
    {
        var end = _board.EndsAt;
        while (_players.Values.MinBy(p => p.At) is { } player && Start.AddMinutes(player.At) < end && _moves.Count < 6000)
        {
            var now = Start.AddMinutes(player.At);
            if (_settings.Clock.At(now) is { } night)
            {
                player.At = (night.End - Start).TotalMinutes;
                continue;
            }

            Act(player);
        }

        return Stats();
    }

    private void Act(Player me)
    {
        if (me.Route.Count > 0)
        {
            Ride(me);
            return;
        }

        if (_board.OpenSites.FirstOrDefault(s => _settings.Challenges[s].StationId == me.Station && _board.IsAvailable(s, me.Team) && Worth(s, me) > 0, -1) is >= 0 and var site)
        {
            TryChallenge(me, site);
            return;
        }

        if (Plan(me) is { } route)
        {
            me.Route = new Queue<string>(route);
            var wait = _wait * (0.5 + _random.NextDouble());
            me.Waiting += wait;
            me.At += wait;
        }
        else
        {
            me.Idle += 15;
            me.At += 15; // nothing worth doing: the other team has to move first
        }
    }

    /// <summary>One station further; chips go on every station passed.</summary>
    private void Ride(Player me)
    {
        var next = me.Route.Dequeue();
        var ride = 0.7 + Meters(me.Station, next) / _metersPerMinute;
        me.Riding += ride;
        me.At += ride;
        var chips = _board.Score(me.Team).Chips;
        var cost = _board.CostToPass(me.Team, next);
        if (cost > 0 && chips >= cost)
        {
            // A stacker keeps places where lines meet; a spreader only what it needs.
            var lead = me.IsSpreader || _settings.Network.Degree(next) < 3 ? 1 : Math.Min(_settings.MaxLead, 1 + Math.Max(0, chips - cost) / 12);
            Make(new ClaimMove(next, _board.CostOfLead(me.Team, next, lead), 0) { Id = Guid.NewGuid(), Team = me.Team, At = Now(me) });
        }
        else if (cost > 1 && chips <= 0)
        {
            Make(new TollMove(next) { Id = Guid.NewGuid(), Team = me.Team, At = Now(me) });
        }
        else if (cost > 0)
        {
            me.Route.Clear(); // cannot go on: get off and think again
            me.At += 5;
            return;
        }

        me.Station = next;
    }

    private void TryChallenge(Player me, int site)
    {
        var card = _settings.CardOf(_settings.Challenges[site]);
        me.At += 5 + _random.NextDouble() * 10; // finding the place
        Make(new OpenMove(site) { Id = Guid.NewGuid(), Team = me.Team, At = Now(me) });
        var level = card.Kind == ChallengeKind.CallYourShot ? Math.Max(1, (int)(card.MaxLevel!.Value * (0.3 + 0.35 * _random.NextDouble()))) : 0;
        Make(new BeginMove(site, level) { Id = Guid.NewGuid(), Team = me.Team, At = Now(me) });
        me.At += (_settings.TimeLimitOf(card)?.TotalMinutes ?? 20) * (0.4 + 0.5 * _random.NextDouble());
        Make(new ResultMove(site, _random.NextDouble() < Chance(card)) { Id = Guid.NewGuid(), Team = me.Team, At = Now(me) });
    }

    /// <summary>The best next trip: a challenge worth its time and chips, or free stations while there are chips to spend.</summary>
    private List<string>? Plan(Player me)
    {
        var chips = _board.Score(me.Team).Chips;
        var minutesLeft = (_board.EndsAt - Now(me)).TotalMinutes;
        List<string>? best = null;
        var bestScore = 0.0;
        foreach (var site in _board.OpenSites.Where(s => _board.IsAvailable(s, me.Team)))
        {
            if (Way(me, _settings.Challenges[site].StationId, chips) is { } way && way.Minutes + 30 < minutesLeft)
            {
                var score = (Worth(site, me) + way.Gained * 0.5 - way.Cost * 0.3) / (way.Minutes + 30);
                Consider(way.Path, score);
            }
        }

        if (chips > 0)
        {
            // Chips are only worth something on stations, more and more so towards the end.
            var hurry = minutesLeft < 90 ? 1.6 : 1;
            foreach (var target in _settings.Stations.Where(s => _board.HoldOf(s.Id)?.Team != me.Team).OrderBy(_ => _random.Next()).Take(25))
            {
                if (Way(me, target.Id, chips) is { } way && way.Minutes < minutesLeft)
                {
                    Consider(way.Path, (way.Gained - way.Cost * 0.35) * hurry / (way.Minutes + 5));
                }
            }
        }

        return best;

        void Consider(List<string> path, double score)
        {
            score *= 0.85 + 0.3 * _random.NextDouble();
            if (path.Count > 0 && score > bestScore)
            {
                (best, bestScore) = (path, score);
            }
        }
    }

    private (List<string> Path, double Minutes, int Cost, double Gained)? Way(Player me, string to, int chips)
    {
        if (to == me.Station)
        {
            return ([], 0, 0, 0);
        }

        var path = _board.Network.Cheapest(me.Station, to, s => _board.CostToPass(me.Team, s.Id));
        if (path is null || (path.Cost > chips && !(chips <= 0 && path.Stations.Skip(1).All(s => _board.HoldOf(s.Id) is not null))))
        {
            return null;
        }

        var gained = path.Stations.Skip(1).Sum(s => _board.HoldOf(s.Id) switch { null => 1.0, { } h when h.Team == me.Team => 0, _ => 2 });
        return ([.. path.Stations.Skip(1).Select(s => s.Id)], _wait + path.Meters / _metersPerMinute + path.Stations.Count * 0.7, path.Cost, chips > 0 ? gained : 0);
    }

    private double Worth(int site, Player me)
    {
        var card = _settings.CardOf(_settings.Challenges[site]);
        var (own, rival) = _board.PayoutOf(site, me.Team, card.Kind == ChallengeKind.CallYourShot ? (int)Math.Ceiling(card.MaxLevel!.Value * 0.45) : 0);
        return Chance(card) * (own - rival * 0.8);
    }

    private static double Chance(ChallengeCard card) => card.Kind switch
    {
        ChallengeKind.Fixed => 0.7,
        ChallengeKind.CallYourShot => 0.65,
        ChallengeKind.Multiplier => 0.6,
        _ => 0.55,
    };

    private void Make(Move move)
    {
        _moves.Add(move);
        _board = new Board(_settings, Start, _moves.OrderBy(m => m.At).ThenBy(m => m.Id));
    }

    private DateTimeOffset Now(Player me) => Start.AddMinutes(me.At);

    private double Meters(string a, string b) => _settings.Stations.First(s => s.Id == a).Location.DistanceTo(_settings.Stations.First(s => s.Id == b).Location);

    private static List<Station> Largest(NetworkFile network, NetworkGraph graph)
    {
        var left = network.Stations.Where(s => graph.Degree(s.Id) > 0).Select(s => s.Id).ToHashSet();
        var best = new HashSet<string>();
        while (left.Count > best.Count)
        {
            var piece = new HashSet<string> { left.First() };
            var queue = new Queue<string>(piece);
            while (queue.TryDequeue(out var id))
            {
                foreach (var next in network.Stations.Where(s => left.Contains(s.Id) && !piece.Contains(s.Id) && (graph.Neighbours(id).Any(n => n.Id == s.Id) || s.Location.DistanceTo(network.Stations.First(x => x.Id == id).Location) <= NetworkGraph.WalkMeters)).ToList())
                {
                    piece.Add(next.Id);
                    queue.Enqueue(next.Id);
                }
            }

            left.ExceptWith(piece);
            best = piece.Count > best.Count ? piece : best;
        }

        return [.. network.Stations.Where(s => best.Contains(s.Id))];
    }

    private GameStats Stats()
    {
        var (a, b) = (_board.Score(Teams.First), _board.Score(Teams.Second));
        var half = Start + (_board.EndsAt - Start) / 2;
        var signs = _board.History.Select(h => (h.At, Sign: Math.Sign(h.FirstStations - h.SecondStations))).Where(h => h.Sign != 0).ToList();
        var winner = _board.Leader;
        var halfSign = signs.LastOrDefault(s => s.At <= half).Sign;
        var results = _board.Log.Where(o => o.IsApplied && o.Move is ResultMove { Success: true }).Select(o => (Outcome: o, _settings.CardOf(_settings.Challenges[((ResultMove)o.Move).Site]).Kind)).ToList();
        int Count(ChallengeKind kind, string? team = null) => results.Count(r => r.Kind == kind && (team is null || r.Outcome.Move.Team == team));
        int Chips(ChallengeKind kind) => results.Where(r => r.Kind == kind).Sum(r => r.Outcome.Chips);
        var broke = _board.History.Zip(_board.History.Skip(1)).Sum(p => ((p.First.FirstChips <= 0 ? 1 : 0) + (p.First.SecondChips <= 0 ? 1 : 0)) * (p.Second.At - p.First.At).TotalMinutes / 2);
        var edge = winner is null ? 0 : Count(ChallengeKind.Steal, winner) - Count(ChallengeKind.Steal, Teams.Rival(winner));
        return new GameStats
        {
            StationCount = _settings.Stations.Count,
            StartingChips = _settings.EffectiveStartingChips,
            RewardPercent = _settings.EffectiveRewardPercent,
            Free = _settings.Stations.Count - _board.Holds.Count,
            Margin = Math.Abs(a.Stations - b.Stations),
            LeadChanges = signs.Zip(signs.Skip(1)).Count(p => p.First.Sign != p.Second.Sign),
            HalfLeaderWins = winner is null || halfSign == 0 ? 0.5 : (halfSign > 0) == (winner == Teams.First) ? 1 : 0,
            Done = a.ChallengesDone + b.ChallengesDone,
            Failed = a.ChallengesFailed + b.ChallengesFailed,
            Sites = _settings.Challenges.Count,
            SitesUsed = Enumerable.Range(0, _settings.Challenges.Count).Count(i => _board.StateOf(i) != SiteState.Hidden),
            Multipliers = Count(ChallengeKind.Multiplier),
            MultiplierChips = Chips(ChallengeKind.Multiplier),
            Steals = Count(ChallengeKind.Steal),
            StealChips = Chips(ChallengeKind.Steal),
            Fixed = Count(ChallengeKind.Fixed),
            FixedChips = Chips(ChallengeKind.Fixed),
            StealEdge = edge,
            Taken = a.Taken + b.Taken,
            Tolls = _board.Log.Count(o => o.IsApplied && o.Move is TollMove),
            ChipsLeft = a.Chips + b.Chips,
            BrokeShare = broke / (_board.EndsAt - Start).TotalMinutes,
            Idle = _players.Values.Sum(p => p.Idle / p.At) / 2,
            Waiting = _players.Values.Sum(p => p.Waiting / p.At) / 2,
            Riding = _players.Values.Sum(p => p.Riding / p.At) / 2,
            SpreaderWins = winner is null ? null : _players[winner].IsSpreader ? 1 : 0,
        };
    }

    private sealed record Player(string Team, string Hub, bool IsSpreader)
    {
        public string Station { get; set; } = Hub;

        public double At { get; set; }

        public Queue<string> Route { get; set; } = new();

        public double Idle, Waiting, Riding;
    }
}
