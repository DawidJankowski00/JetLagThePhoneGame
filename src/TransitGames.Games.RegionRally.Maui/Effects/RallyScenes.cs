using TransitGames.UI.Effects;
using Font = Microsoft.Maui.Graphics.Font;

namespace TransitGames.Games.RegionRally.Maui.Effects;

/// <summary>A region opens: the arm of the barrier goes up and the road behind it takes the colour of the team.</summary>
public sealed class GateScene(Color color) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var length = Math.Min(area.Width * 0.72f, 300);
        var pivot = new PointF(area.Center.X - length / 2, area.Height * 0.34f);
        var up = Smooth(Part(0.1f, 0.6f));

        // The track runs into the distance; it is painted once the barrier is up.
        var road = new PathF(area.Center.X - 90, area.Height * 0.44f);
        road.LineTo(area.Center.X + 90, area.Height * 0.44f);
        road.LineTo(area.Center.X + 16, area.Height * 0.16f);
        road.LineTo(area.Center.X - 16, area.Height * 0.16f);
        road.Close();
        canvas.FillColor = Colors.White.WithAlpha(0.12f);
        canvas.FillPath(road);
        var paint = Smooth(Part(0.45f, 1));
        if (paint > 0)
        {
            canvas.SaveState();
            canvas.ClipRectangle(0, area.Height * (0.44f - 0.28f * paint), area.Width, area.Height * 0.28f * paint);
            canvas.FillColor = color;
            canvas.FillPath(road);
            canvas.RestoreState();
        }

        canvas.FillColor = Colors.LightGray;
        canvas.FillRoundedRectangle(pivot.X - 9, pivot.Y - 14, 18, 104, 5);
        canvas.SaveState();
        canvas.Translate(pivot.X, pivot.Y);
        canvas.Rotate(-78 * up);
        const int stripes = 8;
        for (var i = 0; i < stripes; i++)
        {
            canvas.FillColor = i % 2 == 0 ? EffectColors.Mint : Colors.White;
            canvas.FillRectangle(i * length / stripes, -9, length / stripes + 0.5f, 18);
        }

        canvas.RestoreState();
        canvas.FillColor = up > 0.9f ? EffectColors.Mint : EffectColors.Coral;
        canvas.FillCircle(pivot.X, pivot.Y - 38, 13);
    }
}

/// <summary>Out of a closed region: the bell of a level crossing swings between its two red lights.</summary>
public sealed class CrossingBellScene : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var center = new PointF(area.Center.X, area.Height * 0.26f);
        var left = (int)(Progress * 12) % 2 == 0;
        for (var side = -1; side <= 1; side += 2)
        {
            var lit = left == (side < 0);
            canvas.FillColor = EffectColors.Ink;
            canvas.FillCircle(center.X + side * 92, center.Y, 40);
            canvas.FillColor = lit ? EffectColors.Coral : EffectColors.Coral.WithAlpha(0.2f);
            canvas.FillCircle(center.X + side * 92, center.Y, 30);
            if (lit)
            {
                canvas.StrokeColor = EffectColors.Coral.WithAlpha(0.4f);
                canvas.StrokeSize = 6;
                canvas.DrawCircle(center.X + side * 92, center.Y, 48);
            }
        }

        canvas.SaveState();
        canvas.Translate(center.X, center.Y - 44);
        canvas.Rotate(MathF.Sin(Progress * 38) * 22 * (1 - Progress * 0.6f));
        var bell = new PathF(-10, 0);
        bell.CurveTo(-34, 20, -26, 58, -40, 72);
        bell.LineTo(40, 72);
        bell.CurveTo(26, 58, 34, 20, 10, 0);
        bell.Close();
        canvas.FillColor = Color.FromArgb("#FFFFC857");
        canvas.FillPath(bell);
        canvas.FillCircle(0, 80, 9);
        canvas.RestoreState();
    }
}

/// <summary>An express: streaks of light and a front that rushes past.</summary>
public sealed class ExpressScene(Color color) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var random = new Random(5);
        for (var i = 0; i < 26; i++)
        {
            var (y, speed, length) = (area.Height * (0.08f + 0.36f * random.NextSingle()), 1.2f + random.NextSingle() * 2.2f, 40 + random.NextSingle() * 150);
            var x = area.Width + 60 - (Progress * speed * 1.6f + random.NextSingle()) % 1.6f * (area.Width + 260);
            canvas.StrokeColor = (i % 4 == 0 ? color : Colors.White).WithAlpha(0.15f + 0.4f * random.NextSingle());
            canvas.StrokeSize = 2 + random.NextSingle() * 3;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.DrawLine(x, y, x + length, y);
        }

        var go = Smooth(Part(0.05f, 0.85f));
        var nose = -140 + go * (area.Width + 620);
        var top = area.Height * 0.24f;
        var train = new PathF(nose, top + 58);
        train.CurveTo(nose - 26, top + 18, nose - 78, top, nose - 130, top);
        train.LineTo(nose - 620, top);
        train.LineTo(nose - 620, top + 66);
        train.LineTo(nose - 6, top + 66);
        train.Close();
        canvas.FillColor = EffectColors.Paper;
        canvas.FillPath(train);
        canvas.FillColor = color;
        canvas.FillRectangle(nose - 620, top + 46, 600, 10);
        canvas.FillColor = EffectColors.Ink;
        for (var i = 0; i < 9; i++)
        {
            canvas.FillRoundedRectangle(nose - 180 - i * 48, top + 15, 34, 18, 5);
        }

        canvas.FillRoundedRectangle(nose - 108, top + 14, 52, 20, 9);
    }
}

/// <summary>Returned to the sender: the parcel comes along the belt, gets an arrow and goes back.</summary>
public sealed class ParcelBackScene : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var y = area.Height * 0.36f;
        canvas.FillColor = Colors.Black.WithAlpha(0.45f);
        canvas.FillRoundedRectangle(-10, y, area.Width + 20, 18, 9);
        var x = Progress < 0.5f
            ? -90 + (area.Center.X + 90) * Smooth(Part(0, 0.4f))
            : area.Center.X - (area.Center.X + 110) * Smooth(Part(0.6f, 1));
        var box = new RectF(x - 52, y - 84, 104, 82);
        canvas.FillColor = Color.FromArgb("#FFC79A63");
        canvas.FillRoundedRectangle(box, 6);
        canvas.FillColor = Color.FromArgb("#FFA87B45");
        canvas.FillRectangle(box.Center.X - 9, box.Y, 18, box.Height);
        var stamp = Part(0.42f, 0.55f);
        if (stamp > 0)
        {
            canvas.FontColor = EffectColors.Coral.WithAlpha(stamp);
            canvas.Font = Font.DefaultBold;
            canvas.FontSize = 64 + (1 - stamp) * 50;
            canvas.DrawString("↩", box.X - 40, box.Y - 16, box.Width + 80, box.Height + 24, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }
}

/// <summary>Cards change hands: two suitcases that look alike pass each other and swap places.</summary>
public sealed class SwappedBagsScene(Color left, Color right) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var center = new PointF(area.Center.X, area.Height * 0.27f);
        var turn = Smooth(Part(0.15f, 0.8f)) * MathF.PI;
        for (var i = 0; i < 2; i++)
        {
            var angle = turn + i * MathF.PI;
            var at = new PointF(center.X - MathF.Cos(angle) * 88, center.Y - MathF.Sin(angle) * 34);
            Bag(canvas, at, i == 0 ? left : right, 1 + MathF.Sin(angle) * 0.12f);
        }
    }

    private static void Bag(ICanvas canvas, PointF at, Color band, float scale)
    {
        var (width, height) = (96 * scale, 72 * scale);
        var box = new RectF(at.X - width / 2, at.Y - height / 2, width, height);
        canvas.StrokeColor = EffectColors.Paper;
        canvas.StrokeSize = 6;
        canvas.DrawRoundedRectangle(at.X - 17, box.Y - 15, 34, 24, 8);
        canvas.FillColor = Color.FromArgb("#FF6D4C41");
        canvas.FillRoundedRectangle(box, 10);
        canvas.FillColor = band;
        canvas.FillRectangle(box.X, at.Y - 6, width, 13);
    }
}
