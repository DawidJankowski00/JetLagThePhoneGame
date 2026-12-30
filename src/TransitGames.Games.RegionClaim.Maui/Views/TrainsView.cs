using TransitGames.Games.RegionClaim.Maui.Effects;

namespace TransitGames.Games.RegionClaim.Maui.Views;

/// <summary>Both trains; wagons roll on one after another when the score changes.</summary>
public sealed class TrainsView : GraphicsView
{
    private readonly TrainsDrawable _trains = new();

    public TrainsView()
    {
        Drawable = _trains;
        InputTransparent = true;
    }

    public void Show((int First, int FirstSeals, int Second, int SecondSeals) score, bool animate = true)
    {
        (_trains.FirstWagons, _trains.FirstSeals, _trains.SecondWagons, _trains.SecondSeals) = score;
        this.AbortAnimation("trains");
        var (first, second) = (_trains.FirstShown, _trains.SecondShown);
        if (!animate)
        {
            (_trains.FirstShown, _trains.SecondShown) = (score.First, score.Second);
            Invalidate();
            return;
        }

        new Animation(t =>
        {
            _trains.FirstShown = first + (score.First - first) * (float)t;
            _trains.SecondShown = second + (score.Second - second) * (float)t;
            Invalidate();
        }).Commit(this, "trains", rate: 16, length: 700, easing: Easing.CubicInOut);
    }
}
