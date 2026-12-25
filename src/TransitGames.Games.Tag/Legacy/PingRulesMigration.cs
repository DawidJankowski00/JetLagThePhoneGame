using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Core.Persistence;
using TransitGames.Core.Sessions;
using TransitGames.Games.Tag.Resources;

namespace TransitGames.Games.Tag.Legacy;

/// <summary>
/// Games of the second Tag version (pings, fares per km, turn bonus) cannot go on under the present rules either.
/// Like <see cref="LegacyTagMigration"/>, this keeps them in the history, read-only: winner, ranking, turns and
/// balances are computed once from the stored state. Unfinished games are closed at their last save.
/// </summary>
public sealed class PingRulesMigration : IGameSessionMigration
{
    private const int PingRulesVersion = 2;

    public string Id => "tag.v3-rules";

    public string GameId => TagModule.GameId;

    public GameSessionSnapshot? Migrate(GameSessionSnapshot snapshot)
    {
        if (JsonNode.Parse(snapshot.SettingsJson) is not JsonObject settings
            || (int?)settings["rulesVersion"] != PingRulesVersion || (bool?)settings["isLegacy"] == true)
        {
            return null;
        }

        var finishedAt = snapshot.FinishedAt ?? snapshot.UpdatedAt;
        var result = Describe(JsonNode.Parse(snapshot.StateJson) as JsonObject ?? [], finishedAt);
        settings["rulesVersion"] = TagSettings.CurrentRulesVersion;
        settings["isLegacy"] = true;
        settings.Remove("cardsJson"); // the old deck is not needed for the result
        return snapshot with
        {
            Status = SessionStatus.Finished,
            FinishedAt = finishedAt,
            SettingsJson = settings.ToJsonString(GameJson.Options),
            StateJson = JsonSerializer.Serialize(new TagState { LegacyResult = result }, GameJson.Options),
        };
    }

    private static GameResult Describe(JsonObject state, DateTimeOffset finishedAt)
    {
        var note = new GameResultLine(TagStrings.LegacyNoteTitle, TagStrings.LegacyPingNote);
        var players = Items(state, "players").Select(ReadPlayer).ToList();
        if (players.Count == 0)
        {
            return new GameResult(TagStrings.ResultNotStarted, [note]);
        }

        string Name(JsonNode? id) => players.FirstOrDefault(p => p.Id == ReadId(id))?.Name ?? TagStrings.UnknownPlayer;

        var end = state["end"] as JsonObject;
        var arrived = string.Equals((string?)end?["reason"], nameof(GameEndReason.ReachedDestination), StringComparison.OrdinalIgnoreCase);
        var ranking = ReadPoint(end?["runnerPoint"]) is { } point
            ? TagScoring.Rank(players, point)
            : [.. players.Select(p => new DestinationRank(p, null, false))];
        IReadOnlyList<string> winners = end is null ? []
            : arrived ? [Name(end["runnerId"])]
            : [.. ranking.Where(r => r.IsWinner).Select(r => r.Player.Name)];
        var headline = winners.Count switch
        {
            0 => TagStrings.ResultNoWinner,
            1 => string.Format(arrived ? TagStrings.ResultArrivedFormat : TagStrings.ResultNearestFormat, winners[0]),
            _ => string.Format(TagStrings.ResultDrawFormat, string.Join(", ", winners)),
        };

        var lines = new List<GameResultLine>();
        lines.AddRange(ranking.Select((r, i) => new GameResultLine(
            string.Format(TagStrings.RankRowFormat, i + 1, r.Player.Name),
            r.DistanceMeters is { } distance
                ? string.Format(TagStrings.RankDistanceFormat, r.Player.Destination?.Name, TagTexts.Distance(distance))
                : r.Player.Destination?.Name ?? string.Empty)));
        lines.AddRange(Items(state, "turns").Select((turn, i) =>
        {
            var started = ReadTime(turn["startedAt"]) ?? finishedAt;
            var ended = ReadTime(turn["endedAt"]) ?? finishedAt;
            return new GameResultLine(string.Format(TagStrings.TurnRowTitleFormat, i + 1, Name(turn["runnerId"])), TagTexts.Duration(ended - started));
        }));
        var coins = Items(state, "transactions").ToLookup(t => ReadId(t["playerId"]), t => (int?)t["amount"] ?? 0);
        lines.AddRange(players.Select(p => new GameResultLine(p.Name, TagTexts.Coins(coins[p.Id].Sum()))));
        lines.Add(note);
        return new GameResult(headline, lines);
    }

    private static TagPlayer ReadPlayer(JsonObject player) => new()
    {
        Id = ReadId(player["id"]),
        Name = (string?)player["name"] ?? string.Empty,
        Destination = player["destination"] is JsonObject destination && ReadPoint(destination["location"]) is { } location
            ? new TagDestination(location, (string?)destination["name"] ?? string.Empty)
            : null,
    };

    private static IEnumerable<JsonObject> Items(JsonObject state, string name) => (state[name] as JsonArray ?? []).OfType<JsonObject>();

    private static Guid ReadId(JsonNode? node) => Guid.TryParse((string?)node, out var id) ? id : Guid.Empty;

    private static GeoPoint? ReadPoint(JsonNode? node) => node is JsonObject ? node.Deserialize<GeoPoint>(GameJson.Options) : null;

    private static DateTimeOffset? ReadTime(JsonNode? node) =>
        DateTimeOffset.TryParse((string?)node, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) ? time : null;
}
