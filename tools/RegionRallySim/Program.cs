using System.Globalization;
using System.Text.Json;
using TransitGames.Core.Games;
using TransitGames.Core.Stations;
using TransitGames.Games.RegionRally;
using TransitGames.Games.RegionRally.Challenges;
using TransitGames.Geo.Regions;

// Balance of "Region Rally" on real regions with the game's own rules: is the race open until late, how much do passes and
// single cards decide? A model, not people: read it as "what changes when I change a number".
//   <regions.json> <City|Expedition> [games] [name=value ...]    names: Time (share of the usual challenge time), Chance
// regions.json is a list of Region as the app stores it (OpenStreetMap data, not in the repository).

var regions = JsonSerializer.Deserialize<List<Region>>(File.ReadAllText(args[0]), GameJson.Options)!;
var preset = Enum.Parse<RallyPreset>(args[1]);
var games = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 200;
var options = args.Skip(3).Select(a => a.Split('=')).ToDictionary(a => a[0], a => double.Parse(a[1], CultureInfo.InvariantCulture));
double Option(string name, double usual) => options.GetValueOrDefault(name, usual);

var expedition = preset == RallyPreset.Expedition;
var map = new RegionSet(regions);
var clock = System.Diagnostics.Stopwatch.StartNew();
foreach (var region in regions)
{
    map.Adjacent(region.Id);
}

var adjacency = clock.ElapsedMilliseconds;
var (from, to) = RallyRoute.FarthestPair(map, regions)!.Value;
var way = RallyRoute.Between(map, from.Id, to.Id);
var traits = RallyRoute.TraitsOf(map, regions, [], TransitModes.Rail).Select((t, i) => t with { HasFastRail = new Random(i).Next(10) < 6 }).ToList();
var steps = RallyRoute.StepsFrom(map, to.Id);
double[] usual = expedition ? [35, 50, 70, 90, 110, 150] : [14, 20, 28, 36, 45, 90];
Console.WriteLine($"{Path.GetFileNameWithoutExtension(args[0])} {preset}: {regions.Count} regions, {from.Name} – {to.Name}, {way.Count} on the way, borders in {adjacency} ms, {games} games per pair {string.Join(' ', args.Skip(3))}");

foreach (var (a, b) in new[] { (Style.Easy, Style.Easy), (Style.Easy, Style.Cards), (Style.Cards, Style.Cards) })
{
    var results = new Result[games];
    Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i => results[i] = Play(i, i % 2 == 0 ? [a, b] : [b, a], i % 2 == 0));
    var finished = results.Where(r => r.Finished).ToList();
    Console.WriteLine($"  {a,-5} – {b,-5}: {a} wins {results.Average(r => r.FirstStyleWon ? 1.0 : 0):P0}, at the finish {finished.Count / (double)games:P0} after {(finished.Count > 0 ? finished.Average(r => r.Hours) : 0):0.0} h of play, "
        + $"leader at half way wins {results.Where(r => r.HalfLeaderWon is not null).Average(r => r.HalfLeaderWon == true ? 1.0 : 0):P0}, lead changes {results.Average(r => r.LeadChanges):0.0}, "
        + $"regions with a pass {results.Average(r => r.PassShare):P0}, cards played {results.Average(r => r.Played.Count / 2.0):0.0} a team, margin {results.Average(r => r.Margin):0.0} regions");
    if (a == b)
    {
        // Who played a card of a kind more often than the rival, and how often that team won.
        var kinds = Enum.GetValues<CardKind>().Select(kind =>
        {
            var games = results.Select(r => (Diff: r.Played.Count(p => p.Kind == kind && p.ByWinner) - r.Played.Count(p => p.Kind == kind && !p.ByWinner), r)).Where(x => x.Diff != 0).ToList();
            return (kind, games.Count, Wins: games.Count == 0 ? 0 : games.Average(x => x.Diff > 0 ? 1.0 : 0));
        });
        Console.WriteLine("      wins of the team that played more: " + string.Join(", ", kinds.Where(k => k.Count >= 25).OrderByDescending(k => k.Wins).Select(k => $"{k.kind} {k.Wins:P0} ({k.Count})")));
    }
}

Result Play(int seed, Style[] styles, bool firstIsA)
{
    var random = new Random(seed);
    var settings = new RegionRallySettings { TimeZoneId = "UTC", Map = map };
    settings.ApplyPreset(preset);
    settings.Regions = regions;
    settings.Start = new RallyPoint(from.Id, from.Name, from.Center);
    settings.Finish = new RallyPoint(to.Id, to.Name, to.Center);

    // Fast trains stop in six of ten regions.
    settings.Traits = traits;
    settings.NameLetter = RallyRoute.LetterFor(regions);
    settings.ChallengeOrder = [.. RallyChallenges.BuiltIn.OrderBy(_ => random.Next()).Select(c => c.Id)];
    var start = new DateTimeOffset(2027, 5, 3, 8, 0, 0, TimeSpan.Zero);
    var moves = new List<Move>();
    var secrets = Teams.All.ToDictionary(t => t, _ => Guid.NewGuid());
    foreach (var t in Teams.All)
    {
        var bytes = new byte[16];
        random.NextBytes(bytes);
        secrets[t] = new Guid(bytes);
    }

    var board = new Board(settings, start, moves, start);
    var players = Teams.All.Select((t, i) => new Player(t, styles[i])).ToArray();
    var speed = expedition ? 45_000 / 60.0 : 18_000 / 60.0; // metres a minute, slow transport with stops
    var fast = expedition ? 2.2 : 1.6;
    var wait = expedition ? 25.0 : 8;
    string? leader = null, half = null;
    var changes = 0;
    var played = new List<(string Team, CardKind Kind)>();
    while (players.MinBy(p => p.At)! is { } me && Now(me) < board.EndsAt && moves.Count < 2000)
    {
        See(me);
        if (settings.Clock.At(Now(me)) is { } night)
        {
            me.At = (night.End - start).TotalMinutes;
            continue;
        }

        var status = board.Of(me.Team);
        if (board.PendingDraw(me.Team) is { } draw)
        {
            var cards = RallyDeck.Draw(secrets[me.Team], draw.Id, draw.Taken, draw.Count).Select(id => RallyDeck.Find(id)!).ToList();
            var best = Enumerable.Range(0, cards.Count).MaxBy(i => Worth(cards[i]) + random.NextDouble() * 0.5);
            if (status.Hand.Count >= RallyDeck.HandLimit)
            {
                Make(me, new DiscardMove(status.Hand.MinBy(k => Worth(CardOf(k)))!) { Id = NewId(), Team = me.Team, At = Now(me) });
            }

            Make(me, new PickMove(draw.Id, draw.Taken, best) { Id = NewId(), Team = me.Team, At = Now(me) });
            continue;
        }

        if (board.PendingChoice(me.Team) is { } choice)
        {
            Make(me, new ChooseMove(choice.PlayId, board.OptionsOf(choice)[random.Next(board.OptionsOf(choice).Count)]) { Id = NewId(), Team = me.Team, At = Now(me) });
            continue;
        }

        if (PlayCard(me, status))
        {
            continue;
        }

        if (!status.IsHereOpen)
        {
            var options = board.Slots.Concat(status.Repeats).Distinct().Select(id => settings.ChallengeOf(id)!)
                .Where(c => (!status.Waits.TryGetValue(c.Id, out var until) || until <= Now(me)) && (c.Anywhere || new Random(HashCode.Combine(StableHash(status.RegionId), StableHash(c.Id))).Next(100) < 45)
                    && !board.Against(me.Team).Any(e => e.Card.Kind == CardKind.ClosedTrack && e.ChallengeId == c.Id))
                .Select(c => (Challenge: c, Minutes: usual[c.Cards - 1] * Option("Time", 1))).ToList();
            if (options.Count == 0)
            {
                me.At += 10;
                continue;
            }

            // The more cards, the better the best of them; "Easy" does not look at that.
            var (challenge, minutes) = options.MinBy(o => o.Minutes * (0.8 + 0.4 * random.NextDouble()) - (me.Style == Style.Cards ? (expedition ? 45 : 14) * (1 - Math.Pow(0.6, o.Challenge.Cards)) : 0));
            me.At += minutes * (0.6 + 0.8 * random.NextDouble());
            Make(me, new ResultMove(challenge.Id, status.RegionId, random.NextDouble() < Option("Chance", 0.7)) { Id = NewId(), Team = me.Team, At = Now(me) });
            continue;
        }

        if (status.RegionId == to.Id)
        {
            me.At += expedition ? 20 : 8;
            Make(me, new FinishMove { Id = NewId(), Team = me.Team, At = Now(me) });
            continue;
        }

        if (board.IsHeldByCompanion(me.Team))
        {
            me.At += 15;
            continue;
        }

        var next = map.Adjacent(status.RegionId).Where(n => steps[n.Id] == steps[status.RegionId] - 1).MinBy(n => (status.Opened.ContainsKey(n.Id) ? 0 : 1) + random.NextDouble() * 0.2)!;
        var travel = map.Get(status.RegionId)!.Center.DistanceTo(next.Center) * 1.3 / speed;
        me.At += wait + travel / (status.IsOnExpress(Now(me)) ? fast : 1);
        Make(me, new EnterMove(next.Id) { Id = NewId(), Team = me.Team, At = Now(me) });
    }

    board = new Board(settings, start, moves.OrderBy(m => m.At).ThenBy(m => m.Id), start.AddYears(1));
    var winner = board.Leader ?? Teams.All[random.Next(2)];
    var opened = Teams.All.Sum(t => board.Of(t).Opened.Count);
    return new Result((winner == Teams.First) == firstIsA, board.Winner is not null, settings.Clock.Between(start, board.EndsAt).TotalHours, half is null ? null : half == winner, changes,
        opened == 0 ? 0 : Teams.All.Sum(t => board.Of(t).Passes) / (double)opened, Math.Abs(board.RegionsLeft(Teams.First) - board.RegionsLeft(Teams.Second)), [.. played.Select(p => (p.Kind, p.Team == winner))]);

    DateTimeOffset Now(Player p) => start.AddMinutes(p.At);

    Guid NewId()
    {
        var bytes = new byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }

    RallyCard CardOf(string key)
    {
        var parsed = CardKey.Parse(key)!.Value;
        return RallyDeck.Find(RallyDeck.Draw(secrets[parsed.DrawnBy], parsed.DrawId, parsed.Round, board.DrawOf(parsed.DrawId)!.Count)[parsed.Index])!;
    }

    double Worth(RallyCard card) => card.Kind switch
    {
        CardKind.Pass => card.Condition is RegionCondition.Any or RegionCondition.RivalOpened ? 5 : 3.5,
        CardKind.TicketCheck => 3,
        CardKind.Multiplier or CardKind.SharedCoach or CardKind.Trainee => 3,
        CardKind.Express or CardKind.ExpressFrom => 2.5 + card.Length * 0.3,
        CardKind.ChosenBag or CardKind.SwappedBag or CardKind.DivertedCargo => 2.8,
        CardKind.Return => 2.2,
        _ => 1.8,
    };

    bool PlayCard(Player me, TeamStatus status)
    {
        foreach (var key in status.Hand.OrderByDescending(k => Worth(CardOf(k))))
        {
            var card = CardOf(key);
            var rival = board.Of(Teams.Rival(me.Team));
            var ahead = map.Adjacent(rival.RegionId).FirstOrDefault(n => steps[n.Id] == steps[rival.RegionId] - 1)?.Id;
            var wanted = card.Kind switch
            {
                CardKind.Pass => !status.IsHereOpen,
                CardKind.Express or CardKind.ExpressFrom => status.IsHereOpen && status.RegionId != to.Id,
                CardKind.Multiplier => !status.IsHereOpen,
                CardKind.Timetable => random.NextDouble() < 0.2,
                CardKind.Reservation => random.NextDouble() < 0.1,
                CardKind.TicketCheck => rival.RegionId == status.RegionId && random.NextDouble() < 0.3,
                CardKind.Companion => rival.RegionId == status.RegionId && !rival.IsHereOpen,
                CardKind.SwappedBag or CardKind.ChosenBag or CardKind.LostBag => rival.Hand.Count > 1,
                _ => true,
            };
            var move = new PlayMove(key, card.Id, card.Kind == CardKind.Companion ? status.RegionId : ahead, Until: Now(me).AddMinutes(20)) { Id = NewId(), Team = me.Team, At = Now(me) };
            if (wanted && board.Check(move) == MoveProblem.None)
            {
                Make(me, move);
                played.Add((me.Team, card.Kind));
                if (card.Kind == CardKind.Reservation)
                {
                    me.At += 15; // waits at the station; the rival takes the next train
                    players.First(p => p != me).At += expedition ? 40 : 10;
                }

                return true;
            }
        }

        return false;
    }

    // The other one may already have acted later than now.
    void See(Player me) => board = new Board(settings, start, moves.Where(m => m.At <= Now(me)).OrderBy(m => m.At).ThenBy(m => m.Id), Now(me));

    void Make(Player me, Move move)
    {
        me.At += 0.001; // an answer never at the very moment of what it answers
        moves.Add(move);
        See(me);
        if (board.Leader is { } now && now != leader && board.RegionsLeft(now) < board.RegionsLeft(Teams.Rival(now)))
        {
            changes += leader is null ? 0 : 1;
            leader = now;
        }

        if (half is null && Teams.All.Any(t => board.RegionsLeft(t) <= way.Count / 2))
        {
            half = board.Leader;
        }
    }
}

static int StableHash(string text) => text.Aggregate(17, (h, c) => unchecked(h * 31 + c));

internal enum Style
{
    /// <summary>The quickest challenge that opens the region.</summary>
    Easy,

    /// <summary>Weighs the time against the cards.</summary>
    Cards,
}

internal sealed class Player(string team, Style style)
{
    public string Team { get; } = team;

    public Style Style { get; } = style;

    public double At { get; set; }
}

internal sealed record Result(
    bool FirstStyleWon, bool Finished, double Hours, bool? HalfLeaderWon, int LeadChanges, double PassShare, int Margin, IReadOnlyList<(CardKind Kind, bool ByWinner)> Played);
