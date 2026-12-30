using System.Globalization;
using System.Text.Json;
using TransitGames.Core.Games;
using TransitGames.Games.RegionClaim;
using TransitGames.Games.RegionClaim.Challenges;
using TransitGames.Geo.Regions;

// Balance of "Dibs" on real regions with the game's own rules: does it pay more to claim and move on, or to seal everything?
// A model, not people: read it as "what changes when I change a number".
//   <regions.json> <City|Expedition> [games] [name=value ...]    names: Minutes (average challenge), Chance, Hours, Delay, Regions
// regions.json is a list of Region as the app stores it (OpenStreetMap data, not in the repository).

var all = JsonSerializer.Deserialize<List<Region>>(File.ReadAllText(args[0]), GameJson.Options)!;
var preset = Enum.Parse<RegionClaimPreset>(args[1]);
var games = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 200;
var options = args.Skip(3).Select(a => a.Split('=')).ToDictionary(a => a[0], a => double.Parse(a[1], CultureInfo.InvariantCulture));
double Option(string name, double usual) => options.GetValueOrDefault(name, usual);

var expedition = preset == RegionClaimPreset.Expedition;
var minutes = Option("Minutes", expedition ? 45 : 14);
var chance = Option("Chance", 0.65);
Console.WriteLine($"{Path.GetFileNameWithoutExtension(args[0])} {preset}: {all.Count} regions, challenge {minutes:0} min, chance {chance:P0}, {games} games per pair {string.Join(' ', args.Skip(3))}");
foreach (var (a, b) in new[] { (Style.Dash, Style.Seal), (Style.Dash, Style.Mixed), (Style.Seal, Style.Mixed), (Style.Mixed, Style.Mixed) })
{
    var results = new (int Winner, Board Board)[games];
    Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i => results[i] = Play(i, i % 2 == 0 ? (a, b) : (b, a), i % 2 == 0));
    double Mean(Func<Board, double> f) => results.Average(r => f(r.Board));
    Console.WriteLine($"  {a,-5} – {b,-5}: {a} wins {results.Average(r => r.Winner == 0 ? 1.0 : 0):P0}, held {Mean(x => x.Score(Teams.First).Regions + x.Score(Teams.Second).Regions) / all.Count:P0}, margin {Mean(x => Math.Abs(x.Score(Teams.First).Regions - x.Score(Teams.Second).Regions)):0.0}, "
        + $"seals {Mean(x => x.Score(Teams.First).Seals + x.Score(Teams.Second).Seals):0.0}, steals {Mean(x => x.Score(Teams.First).Stolen + x.Score(Teams.Second).Stolen):0.0}, lead changes {Mean(x => x.Log.Count(o => o.LeadChanged)):0.0}");
}

(int, Board) Play(int seed, (Style First, Style Second) styles, bool firstIsA)
{
    var random = new Random(seed);
    var settings = new RegionClaimSettings { TimeZoneId = "UTC" };
    settings.ApplyPreset(preset);
    settings.Regions = [.. all.OrderBy(_ => random.Next()).Take((int)Option("Regions", all.Count))];
    settings.GameDuration = TimeSpan.FromHours(Option("Hours", settings.EffectiveDuration.TotalHours));
    settings.Challenges = RegionAssigner.Assign(settings.Regions, RegionDeck.BuiltIn, null, random);
    var start = new DateTimeOffset(2027, 5, 3, 8, 0, 0, TimeSpan.Zero);
    var moves = new List<Move>();
    var board = new Board(settings, start, moves);
    var hub = settings.Regions.MinBy(r => settings.Regions.Sum(o => o.Center.DistanceTo(r.Center)))!;
    var players = new[] { new Player(Teams.First, styles.First, hub), new Player(Teams.Second, styles.Second, hub) };
    var speed = expedition ? 55_000 / 60.0 : 20_000 / 60.0; // metres a minute with stops
    var wait = expedition ? 25.0 : 8;
    var delay = Option("Delay", settings.ClaimDelay.TotalMinutes);
    foreach (var p in players)
    {
        Enter(p);
    }

    while (players.MinBy(p => p.At)! is { } me && start.AddMinutes(me.At) < board.EndsAt && moves.Count < 3000)
    {
        if (settings.Clock.At(start.AddMinutes(me.At)) is { } night)
        {
            me.At = (night.End - start).TotalMinutes;
            continue;
        }

        var left = (board.EndsAt - start.AddMinutes(me.At)).TotalMinutes;
        var status = board.StatusOf(me.Here.Id);
        var canTry = status.State == RegionState.Claimed && board.AttemptOf(me.Here.Id, me.Team) is null && left > minutes * 0.8;
        var isSteal = status.Holder != me.Team;
        if (canTry && me.Style switch
            {
                Style.Seal => true,
                Style.Dash => isSteal ? !settings.Regions.Any(r => board.StatusOf(r.Id).State == RegionState.Free) : left < minutes * 1.5 || !settings.Regions.Any(r => board.StatusOf(r.Id).State == RegionState.Free),
                _ => isSteal || random.NextDouble() < 0.45,
            })
        {
            Make(new OpenMove(me.Here.Id) { Id = Guid.NewGuid(), Team = me.Team, At = Now(me) });
            me.At += minutes * (0.6 + 0.8 * random.NextDouble());
            Make(new ResultMove(me.Here.Id, random.NextDouble() < chance) { Id = Guid.NewGuid(), Team = me.Team, At = Now(me) });
            continue;
        }

        // Where to: a free region counts one, a steal two times its chance; by time to get there.
        var target = settings.Regions.Where(r => r != me.Here).Select(r =>
        {
            var s = board.StatusOf(r.Id);
            var travel = wait + r.Center.DistanceTo(me.Here.Center) * 1.25 / speed;
            var worth = s.State == RegionState.Free ? (1.0, travel + delay)
                : s.State == RegionState.Claimed && s.Holder != me.Team && board.AttemptOf(r.Id, me.Team) is null ? (2 * chance, travel + minutes)
                : s.State == RegionState.Claimed && s.Holder == me.Team && board.AttemptOf(r.Id, me.Team) is null ? (0.5 * chance, travel + minutes)
                : (0, 1);
            return (Region: r, Travel: travel, Score: travel + 2 < left ? worth.Item1 / worth.Item2 * (0.85 + 0.3 * random.NextDouble()) : 0);
        }).MaxBy(x => x.Score);
        if (target.Score <= 0)
        {
            me.At += 20;
            continue;
        }

        me.At += target.Travel;
        me.Here = target.Region;
        Enter(me);
    }

    var winner = board.Leader is null ? random.Next(2) : board.Leader == Teams.First ? 0 : 1;
    return (firstIsA ? winner : 1 - winner, board);

    void Enter(Player p)
    {
        if (board.StatusOf(p.Here.Id).State == RegionState.Free)
        {
            p.At += delay;
            Make(new EnterMove(p.Here.Id) { Id = Guid.NewGuid(), Team = p.Team, At = Now(p) });
        }
    }

    void Make(Move move)
    {
        moves.Add(move);
        board = new Board(settings, start, moves.OrderBy(m => m.At).ThenBy(m => m.Id));
    }

    DateTimeOffset Now(Player p) => start.AddMinutes(p.At);
}

internal enum Style
{
    /// <summary>Claims and moves on; challenges only when nothing is free.</summary>
    Dash,

    /// <summary>Tries every challenge at once.</summary>
    Seal,
    Mixed,
}

internal sealed class Player(string team, Style style, Region here)
{
    public string Team { get; } = team;

    public Style Style { get; } = style;

    public Region Here { get; set; } = here;

    public double At { get; set; }
}
