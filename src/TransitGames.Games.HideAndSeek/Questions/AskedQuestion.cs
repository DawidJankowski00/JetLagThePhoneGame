using System.Text.Json.Serialization;
using TransitGames.Core.Geography;
using TransitGames.Core.Sync;
using TransitGames.Geo.Places;
using TransitGames.Geo.Weather;

namespace TransitGames.Games.HideAndSeek.Questions;

/// <summary>
/// A question as sent between devices. It carries everything its answer is computed from (the seekers' position and
/// the places it refers to), so all phones rule out exactly the same part of the map, also after a restart.
/// </summary>
/// <param name="QuestionId">Id in the <see cref="QuestionMenu"/>.</param>
/// <param name="Seekers">Where the seekers asked it; null when they had no position (the map then learns nothing).</param>
/// <param name="AltitudeMeters">The seekers' altitude, for <see cref="QuestionKind.Altitude"/>.</param>
/// <param name="RadiusMeters">For <see cref="QuestionKind.Radar"/>.</param>
/// <param name="Places">
/// The places to compare; for <see cref="QuestionKind.SameRegion"/> only the region the seekers are in. Null when they
/// could not be downloaded: the hider then answers without a hint.
/// </param>
/// <param name="StationName">Name of the seekers' nearest station, for the questions about names.</param>
/// <param name="From">Where the seekers started a thermometer; <paramref name="Seekers"/> is where they ended it.</param>
/// <param name="Weather">The value over the whole game area, for <see cref="QuestionKind.MoreWeather"/>.</param>
public sealed record QuestionSpec(
    string QuestionId,
    GeoPoint? Seekers = null,
    double? AltitudeMeters = null,
    double? RadiusMeters = null,
    IReadOnlyList<Place>? Places = null,
    string? StationName = null,
    GeoPoint? From = null,
    WeatherGrid? Weather = null);

/// <summary>The hider's answer; which part is filled in depends on <see cref="MenuQuestion.Input"/>.</summary>
/// <param name="Option">Index of the chosen option; 0 is "yes".</param>
/// <param name="Trace">A walk as x/y pairs in meters from its start: a shape without its place.</param>
/// <param name="Refused">Expert mode: the hider played a card instead of answering. The question can be asked again.</param>
/// <param name="Replaced">Expert mode: another question of the category took its place. This one can be asked again.</param>
/// <param name="Impossible">The hider cannot do it (not in the zone, or the seekers are already there).</param>
public sealed record HiderAnswer(
    int? Option = null,
    string? Text = null,
    MediaRef? Media = null,
    IReadOnlyList<double>? Trace = null,
    bool Impossible = false,
    bool Refused = false,
    bool Replaced = false)
{
    public static HiderAnswer Yes { get; } = new(Option: 0);

    public static HiderAnswer No { get; } = new(Option: 1);

    public static HiderAnswer CannotDo { get; } = new(Impossible: true);

    /// <summary>A card took the question away: it counts as not asked.</summary>
    [JsonIgnore]
    public bool IsWithdrawn => Refused || Replaced;

    [JsonIgnore]
    public bool? IsYes => Impossible || Option is null ? null : Option == 0;
}

/// <summary>A question in the history of the game.</summary>
public sealed record AskedQuestion
{
    public required Guid Id { get; init; }
    public required int Round { get; init; }
    public required QuestionSpec Spec { get; init; }
    public required DateTimeOffset AskedAt { get; init; }
    public HiderAnswer? Answer { get; init; }
    public DateTimeOffset? AnsweredAt { get; init; }

    [JsonIgnore]
    public bool IsAnswered => Answer is not null;
}
