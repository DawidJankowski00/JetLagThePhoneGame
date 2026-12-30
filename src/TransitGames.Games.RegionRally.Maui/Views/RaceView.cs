using TransitGames.Core.Games;
using TransitGames.UI.Effects;

namespace TransitGames.Games.RegionRally.Maui.Views;

/// <summary>Both teams on their way to the finish: a line for each with its regions, open ones filled.</summary>
public sealed class RaceView : GraphicsView
{
    private readonly Race _race = new();

    public RaceView()
    {
        Drawable = _race;
        InputTransparent = true;
    }

    /// <param name="total">Regions on the shortest way.</param>
    /// <param name="first">Regions the first team has left.</param>
    public void Show(int total, int first, int second)
    {
        (_race.Total, _race.First, _race.Second) = (Math.Max(1, total), first, second);
        Invalidate();
    }

    private sealed class Race : IDrawable
    {
        public int Total { get; set; } = 1;

        public int First { get; set; }

        public int Second { get; set; }

        public void Draw(ICanvas canvas, RectF area)
        {
            Line(canvas, area, 0.3f, TeamColors.Of(Teams.First), Total - First);
            Line(canvas, area, 0.7f, TeamColors.Of(Teams.Second), Total - Second);

            // The flag at the end.
            var (x, y) = (area.Right - 16, area.Y + area.Height * 0.12f);
            var size = area.Height * 0.76f / 8;
            for (var row = 0; row < 8; row++)
            {
                for (var column = 0; column < 2; column++)
                {
                    canvas.FillColor = (row + column) % 2 == 0 ? Colors.White : Colors.Black;
                    canvas.FillRectangle(x + column * size, y + row * size, size, size);
                }
            }
        }

        private void Line(ICanvas canvas, RectF area, float height, Color color, int done)
        {
            var y = area.Y + area.Height * height;
            var (from, to) = (area.X + 14, area.Right - 30);
            var step = (to - from) / Total;
            var reached = Math.Clamp(done, 0, Total);
            canvas.StrokeSize = 4;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.StrokeColor = Colors.White.WithAlpha(0.22f);
            canvas.DrawLine(from, y, to, y);
            canvas.StrokeColor = color;
            canvas.DrawLine(from, y, from + step * reached, y);
            for (var i = 0; i <= Total; i++)
            {
                canvas.FillColor = i <= reached ? color : Color.FromArgb("#FF35504F");
                canvas.FillCircle(from + step * i, y, i == reached ? 9 : 4.5f);
            }
        }
    }
}
