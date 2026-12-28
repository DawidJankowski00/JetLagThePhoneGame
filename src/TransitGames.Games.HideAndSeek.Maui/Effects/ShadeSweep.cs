using NetTopologySuite.Geometries;

namespace TransitGames.Games.HideAndSeek.Maui.Effects;

/// <summary>Frames of a shadow that moves across the part of the map an answer has ruled out.</summary>
public static class ShadeSweep
{
    private const int Frames = 12;

    /// <summary>Beyond this the frames take longer to compute than the animation lasts.</summary>
    private const int MaxPoints = 8000;

    /// <summary>From <paramref name="before"/> to <paramref name="after"/>, west to east; only the end when it is too detailed.</summary>
    public static IReadOnlyList<Geometry> Between(Geometry before, Geometry after)
    {
        if (before.NumPoints + after.NumPoints > MaxPoints)
        {
            return [after];
        }

        try
        {
            var added = after.Difference(before);
            if (added.IsEmpty)
            {
                return [after];
            }

            var box = added.EnvelopeInternal;
            return
            [
                .. Enumerable.Range(1, Frames - 1).Select(i =>
                {
                    var swept = new Envelope(box.MinX, box.MinX + box.Width * i / Frames, box.MinY, box.MaxY);
                    return before.Union(added.Intersection(after.Factory.ToGeometry(swept)));
                }),
                after,
            ];
        }
        catch (TopologyException)
        {
            return [after]; // the animation is not worth more
        }
    }
}
