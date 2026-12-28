using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using TransitGames.Core.Games;
using TransitGames.Core.Persistence;
using TransitGames.Core.Sessions;
using TransitGames.Games.HideAndSeek.Resources;

namespace TransitGames.Games.HideAndSeek.Legacy;

/// <summary>
/// Games of the first version (one round with fixed teams, cards and time bonuses) cannot go on under the present
/// rules. This keeps them in the history, read-only: the hiding time is computed once the old way and stored;
/// unfinished ones are closed at their last save.
/// </summary>
public sealed class CardRoundMigration : IGameSessionMigration
{
    public string Id => "hide-and-seek.v2-rules";

    public string GameId => HideAndSeekModule.GameId;

    public GameSessionSnapshot? Migrate(GameSessionSnapshot snapshot)
    {
        if (JsonNode.Parse(snapshot.SettingsJson) is not JsonObject settings || settings.ContainsKey("rulesVersion"))
        {
            return null;
        }

        var finishedAt = snapshot.FinishedAt ?? snapshot.UpdatedAt;
        var result = Describe(settings, JsonNode.Parse(snapshot.StateJson) as JsonObject ?? [], snapshot.CreatedAt, finishedAt);
        return snapshot with
        {
            Status = SessionStatus.Finished,
            FinishedAt = finishedAt,
            SettingsJson = new JsonObject
            {
                ["rulesVersion"] = HideAndSeekSettings.CurrentRulesVersion,
                ["isLegacy"] = true,
                ["area"] = settings["area"]?.DeepClone(),
                ["stations"] = settings["stations"]?.DeepClone() ?? new JsonArray(),
                ["startedAt"] = settings["startedAt"]?.DeepClone(),
            }.ToJsonString(GameJson.Options),
            StateJson = JsonSerializer.Serialize(new HideAndSeekState { LegacyResult = result }, GameJson.Options),
        };
    }

    private static GameResult Describe(JsonObject settings, JsonObject state, DateTimeOffset createdAt, DateTimeOffset finishedAt)
    {
        var hiding = TimeSpan.TryParse((string?)settings["hidingTime"], CultureInfo.InvariantCulture, out var span) ? span : TimeSpan.FromMinutes(45);
        var found = DateTimeOffset.TryParse((string?)state["foundAt"], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : (DateTimeOffset?)null;
        var bonus = Items(state, "cardsPlayed").Where(c => string.Equals((string?)c["kind"], "TimeBonus", StringComparison.OrdinalIgnoreCase)).Sum(c => (int?)c["minutes"] ?? 0);
        var seeking = (found ?? finishedAt) - (createdAt + hiding);
        var hidden = (seeking > TimeSpan.Zero ? seeking : TimeSpan.Zero) + TimeSpan.FromMinutes(bonus);
        var station = Items(settings, "stations").FirstOrDefault(s => (string?)s["id"] is { } id && id == (string?)state["hiderStationId"]);

        var lines = new List<GameResultLine>
        {
            new(HideAndSeekStrings.LegacyHidingTime, HideAndSeekTexts.Minutes(hiding)),
            new(HideAndSeekStrings.ResultQuestions, Items(state, "questions").Count().ToString(CultureInfo.CurrentCulture)),
        };
        if (bonus > 0)
        {
            lines.Add(new(HideAndSeekStrings.LegacyBonus, HideAndSeekTexts.Minutes(TimeSpan.FromMinutes(bonus))));
        }

        if (station is not null)
        {
            lines.Add(new(HideAndSeekStrings.LegacyStation, (string?)station["name"] ?? string.Empty));
        }

        lines.Add(new(HideAndSeekStrings.LegacyNoteTitle, HideAndSeekStrings.LegacyNote));
        return new GameResult(
            string.Format(found is null ? HideAndSeekStrings.LegacyNotFoundFormat : HideAndSeekStrings.LegacyFoundFormat, HideAndSeekTexts.Duration(hidden)), lines);
    }

    private static IEnumerable<JsonObject> Items(JsonObject parent, string name) => (parent[name] as JsonArray ?? []).OfType<JsonObject>();
}
