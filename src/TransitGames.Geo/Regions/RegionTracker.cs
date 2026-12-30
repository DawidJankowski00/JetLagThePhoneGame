using TransitGames.Core.Geography;

namespace TransitGames.Geo.Regions;

/// <summary>
/// Follows a phone from region to region. A region counts as entered after two fixes in a row, both farther from its
/// border than the GPS may be wrong, and after the time a game asks for.
/// </summary>
public sealed class RegionTracker(RegionSet regions, TimeSpan stay)
{
    /// <summary>Without a known accuracy, and the most that is asked for: small regions must stay enterable.</summary>
    private const double UsualAccuracy = 20;
    private const double MaxMargin = 60;

    private string? _candidate;
    private DateTimeOffset _since;
    private int _fixes;

    /// <summary>Region the phone is in for sure; stays while the position is uncertain.</summary>
    public string? Current { get; private set; }

    /// <summary>The region being entered, and when it will count.</summary>
    public (string RegionId, DateTimeOffset At)? Pending => _candidate is { } id && id != Current ? (id, _since + stay) : null;

    /// <returns>The region entered with this fix, once; otherwise null.</returns>
    public string? Update(GeoPoint point, double? accuracyMeters, DateTimeOffset at)
    {
        if (regions.Find(point, Math.Min(accuracyMeters ?? UsualAccuracy, MaxMargin))?.Id is not { } here)
        {
            // At a border or outside. Only being surely elsewhere ends the stay, a jump of the GPS does not.
            if (regions.Find(point) is null)
            {
                (_candidate, _fixes, Current) = (null, 0, null);
            }

            return null;
        }

        if (here != _candidate)
        {
            (_candidate, _since, _fixes) = (here, at, 1);
            return null;
        }

        _fixes++;
        if (here == Current || _fixes < 2 || at - _since < stay)
        {
            return null;
        }

        Current = here;
        return here;
    }
}
