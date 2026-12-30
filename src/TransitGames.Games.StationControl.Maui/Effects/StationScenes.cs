using System.Globalization;
using TransitGames.UI.Effects;
using Font = Microsoft.Maui.Graphics.Font;

namespace TransitGames.Games.StationControl.Maui.Effects;

/// <summary>Colours of the teams in the effects; lighter than on the map, because the background is dark.</summary>
public static class TeamColors
{
    public static readonly Color First = Color.FromArgb("#FFFFB74D");
    public static readonly Color Second = Color.FromArgb("#FF4DD0C0");
    public static readonly Color Dark = Color.FromArgb("#FF0B2A2A");

    public static Color Of(string team) => team == Teams.First ? First : Second;
}

/// <summary>A row of signal lamps: how many chips more than the rival a team has at a station.</summary>
public sealed class LampsDrawable : IDrawable
{
    public int Count { get; set; }

    public int Lit { get; set; }

    public Color Color { get; set; } = Colors.White;

    public void Draw(ICanvas canvas, RectF area) => DrawLamps(canvas, area, Count, Lit, Color);

    public static void DrawLamps(ICanvas canvas, RectF area, int count, float lit, Color color)
    {
        if (count == 0)
        {
            return;
        }

        var step = Math.Min(area.Width / count, area.Height * 1.3f);
        var radius = step * 0.36f;
        var x = area.Center.X - step * (count - 1) / 2;
        for (var i = 0; i < count; i++, x += step)
        {
            var glow = Math.Clamp(lit - i, 0, 1);
            canvas.FillColor = TeamColors.Dark;
            canvas.FillCircle(x, area.Center.Y, radius + 2);
            canvas.FillColor = glow > 0 ? color.WithAlpha(0.25f + 0.75f * glow) : Colors.White.WithAlpha(0.12f);
            canvas.FillCircle(x, area.Center.Y, radius * (glow > 0 ? 0.75f + 0.25f * glow : 0.75f));
        }
    }
}

/// <summary>A station claimed: the chip drops into the validator, the lamps go on one after another and the line lights up.</summary>
public sealed class ClaimScene(Color color, int lead, int lamps) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var y = area.Height * 0.3f;
        var glow = Smooth(Part(0.45f, 1));
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeSize = 10;
        canvas.StrokeColor = Colors.White.WithAlpha(0.15f);
        canvas.DrawLine(0, y, area.Width, y);
        canvas.StrokeColor = color;
        if (glow > 0)
        {
            canvas.DrawLine(area.Center.X - area.Width / 2 * glow, y, area.Center.X + area.Width / 2 * glow, y);
        }

        var box = new RectF(area.Center.X - 58, y - 74, 116, 148);
        canvas.FillColor = Color.FromArgb("#FF2F4F4F");
        canvas.FillRoundedRectangle(box, 14);
        canvas.FillColor = TeamColors.Dark;
        canvas.FillRoundedRectangle(box.Center.X - 34, box.Y + 16, 68, 9, 4);
        LampsDrawable.DrawLamps(canvas, new RectF(box.X + 8, box.Y + 78, box.Width - 16, 40), lamps, Part(0.4f, 0.9f) * lead, color);

        var fall = Part(0, 0.4f);
        if (fall < 1)
        {
            canvas.SaveState();
            canvas.ClipRectangle(0, 0, area.Width, box.Y + 20);
            var chip = new PointF(box.Center.X, box.Y - 130 + fall * fall * 185);
            canvas.FillColor = color;
            canvas.FillCircle(chip, 27);
            canvas.StrokeColor = TeamColors.Dark;
            canvas.StrokeSize = 4;
            canvas.DrawCircle(chip, 18);
            canvas.RestoreState();
        }
    }
}

/// <summary>A station taken over: its name plate turns round to the colour of the other team.</summary>
public sealed class PlateScene(Color from, Color to, string name) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var turn = Smooth(Part(0.1f, 0.75f));
        var width = Math.Min(area.Width * 0.82f, 340);
        var height = 84 * Math.Max(0.03f, MathF.Abs(MathF.Cos(turn * MathF.PI)));
        var center = new PointF(area.Center.X, area.Height * 0.3f);
        canvas.FillColor = Colors.Gray;
        canvas.FillRectangle(center.X - width * 0.36f, center.Y - 80, 7, 160);
        canvas.FillRectangle(center.X + width * 0.36f - 7, center.Y - 80, 7, 160);
        var plate = new RectF(center.X - width / 2, center.Y - height / 2, width, height);
        canvas.FillColor = turn < 0.5f ? from : to;
        canvas.FillRoundedRectangle(plate, Math.Min(10, height / 2));
        if (height > 45)
        {
            canvas.FontColor = TeamColors.Dark;
            canvas.Font = Font.DefaultBold;
            canvas.FontSize = name.Length > 18 ? 17 : 24;
            canvas.DrawString(name, plate, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }
}

/// <summary>New challenges: semaphores rise beside the line, their arms go up and the signs show what kind they are.</summary>
public sealed class SemaphoreScene(IReadOnlyList<string> signs) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var ground = area.Height * 0.4f;
        canvas.StrokeSize = 6;
        canvas.StrokeColor = Colors.White.WithAlpha(0.3f);
        canvas.DrawLine(0, ground, area.Width, ground);
        for (var i = 0; i < signs.Count; i++)
        {
            var start = i * 0.18f;
            var rise = Smooth(Part(start, start + 0.35f));
            if (rise <= 0)
            {
                continue;
            }

            var x = area.Width * (i + 1) / (signs.Count + 1);
            var top = ground - 150 * rise;
            canvas.StrokeSize = 7;
            canvas.StrokeColor = Colors.LightGray;
            canvas.DrawLine(x, ground, x, top);
            canvas.SaveState();
            canvas.Translate(x, top + 8);
            canvas.Rotate(-45 * Smooth(Part(start + 0.35f, start + 0.6f)));
            canvas.FillColor = EffectColors.Coral;
            canvas.FillRoundedRectangle(0, -7, 54, 14, 3);
            canvas.FillColor = Colors.White;
            canvas.FillRectangle(38, -7, 6, 14);
            canvas.RestoreState();

            canvas.FillColor = EffectColors.Paper;
            canvas.FillCircle(x, top + 62, 25 * rise);
            canvas.FontColor = EffectColors.Ink;
            canvas.Font = Font.DefaultBold;
            canvas.FontSize = 22;
            canvas.DrawString(signs[i], x - 40, top + 37, 80, 50, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }
}

/// <summary>The multiplier: the drums of a counter spin and stop at the new number, the last one first.</summary>
public sealed class DrumsScene(int from, int to) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var digits = Math.Max(2, Math.Max(from, to).ToString(CultureInfo.InvariantCulture).Length);
        const float width = 66, height = 96;
        var left = area.Center.X - digits * (width + 8) / 2 + 4;
        var top = area.Height * 0.3f - height / 2;
        for (var i = 0; i < digits; i++)
        {
            var power = (int)Math.Pow(10, digits - 1 - i);
            var (start, end) = (from / power % 10, to / power % 10);
            var turns = (digits - i) + 1;
            var position = start + (end - start + 10 * turns) * Smooth(Part(0, 0.55f + 0.4f * (digits - 1 - i) / digits));
            var box = new RectF(left + i * (width + 8), top, width, height);
            canvas.FillColor = EffectColors.Paper;
            canvas.FillRoundedRectangle(box, 10);
            canvas.SaveState();
            canvas.ClipRectangle(box);
            canvas.FontColor = EffectColors.Ink;
            canvas.Font = Font.DefaultBold;
            canvas.FontSize = 58;
            var shift = position - MathF.Floor(position);
            for (var row = 0; row < 2; row++)
            {
                var digit = ((int)MathF.Floor(position) + row) % 10;
                canvas.DrawString(digit.ToString(CultureInfo.InvariantCulture), box.X, box.Y + (row - shift) * height, width, height, HorizontalAlignment.Center, VerticalAlignment.Center);
            }

            canvas.RestoreState();
            canvas.FillColor = EffectColors.Ink.WithAlpha(0.2f);
            canvas.FillRectangle(box.X, box.Center.Y - 1, width, 2);
        }
    }
}

/// <summary>A steal: the points change and the wagon with the chips rolls over to the other team's track.</summary>
public sealed class PointsScene(Color victim, Color thief) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var (upper, lower) = (area.Height * 0.2f, area.Height * 0.36f);
        var (split, join) = (area.Width * 0.35f, area.Width * 0.65f);
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeSize = 9;
        canvas.StrokeColor = victim;
        canvas.DrawLine(0, upper, area.Width, upper);
        canvas.StrokeColor = thief;
        canvas.DrawLine(0, lower, area.Width, lower);
        var set = Smooth(Part(0, 0.25f));
        canvas.StrokeColor = Colors.White.WithAlpha(0.35f + 0.65f * set);
        canvas.DrawLine(split, upper, split + (join - split) * set, upper + (lower - upper) * set);

        var x = -40 + (area.Width + 80) * Smooth(Part(0.2f, 1));
        var cross = Math.Clamp((x - split) / (join - split), 0, 1);
        canvas.SaveState();
        canvas.Translate(x, upper + (lower - upper) * cross);
        canvas.Rotate(cross is > 0 and < 1 ? MathF.Atan2(lower - upper, join - split) * 180 / MathF.PI : 0);
        canvas.FillColor = Color.FromArgb("#FF455A64");
        canvas.FillRoundedRectangle(-36, -32, 72, 24, 4);
        canvas.FillColor = Colors.Black;
        canvas.FillCircle(-20, -6, 7);
        canvas.FillCircle(20, -6, 7);
        for (var i = 0; i < 5; i++)
        {
            canvas.FillColor = Color.FromArgb("#FFFFC857");
            canvas.FillCircle(-24 + i * 12, -37 - (i % 2) * 7, 8);
        }

        canvas.RestoreState();
    }
}

/// <summary>Riding on credit: the own lamps go out and chips drop over to the rival's track.</summary>
public sealed class CreditScene(Color own, Color rival, int chips) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var (upper, lower) = (area.Height * 0.18f, area.Height * 0.38f);
        canvas.StrokeSize = 9;
        canvas.StrokeColor = own.WithAlpha(1 - 0.75f * Part(0, 0.4f));
        canvas.DrawLine(0, upper, area.Width, upper);
        canvas.StrokeColor = rival;
        canvas.DrawLine(0, lower, area.Width, lower);
        LampsDrawable.DrawLamps(canvas, new RectF(0, upper - 54, area.Width, 34), 5, 5 * (1 - Part(0, 0.4f)), own);
        for (var i = 0; i < Math.Min(chips, 8); i++)
        {
            var t = Part(0.25f + i * 0.07f, 0.6f + i * 0.05f);
            if (t <= 0)
            {
                continue;
            }

            canvas.FillColor = Color.FromArgb("#FFFFC857");
            canvas.FillCircle(area.Center.X + (i - Math.Min(chips, 8) / 2f + 0.5f) * 26, upper + (lower - 14 - upper) * t * t, 11);
        }
    }
}

/// <summary>A stack of chips beside the lever: what a called level would pay.</summary>
public sealed class StackDrawable : IDrawable
{
    public int Chips { get; set; }

    public int Most { get; set; } = 1;

    public Color Color { get; set; } = TeamColors.First;

    public void Draw(ICanvas canvas, RectF area)
    {
        var shown = Most <= 40 ? Chips : (int)Math.Ceiling(40.0 * Chips / Most);
        var each = Math.Min(9, (area.Height - 10) / Math.Max(1, Math.Min(Most, 40)));
        for (var i = 0; i < shown; i++)
        {
            var y = area.Bottom - 6 - (i + 1) * each;
            canvas.FillColor = i % 2 == 0 ? Color : Color.WithLuminosity(0.75f);
            canvas.FillRoundedRectangle(area.Center.X - 30 + MathF.Sin(i * 1.7f) * 3, y, 60, Math.Max(2, each - 1), 3);
        }
    }
}

/// <summary>A station clock whose face empties as the time runs out; the last minute is red.</summary>
public sealed class ClockDrawable : IDrawable
{
    /// <summary>Time left as a share of the whole.</summary>
    public double Left { get; set; } = 1;

    public bool IsLastMinute { get; set; }

    public void Draw(ICanvas canvas, RectF area)
    {
        var radius = Math.Min(area.Width, area.Height) / 2 - 3;
        var center = area.Center;
        var color = IsLastMinute ? Color.FromArgb("#FFD32F2F") : EffectColors.Challenge;
        canvas.FillColor = EffectColors.Paper;
        canvas.FillCircle(center, radius);
        if (Left > 0)
        {
            var path = new PathF(center);
            for (var i = 0; i <= 40; i++)
            {
                var angle = -Math.PI / 2 + 2 * Math.PI * Left * i / 40;
                path.LineTo(center.X + (float)Math.Cos(angle) * radius * 0.8f, center.Y + (float)Math.Sin(angle) * radius * 0.8f);
            }

            path.Close();
            canvas.FillColor = color.WithAlpha(0.35f);
            canvas.FillPath(path);
        }

        canvas.StrokeColor = EffectColors.Ink;
        canvas.StrokeSize = 1.5f;
        for (var i = 0; i < 12; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.PI / 6);
            canvas.DrawLine(center.X + cos * radius * 0.82f, center.Y + sin * radius * 0.82f, center.X + cos * radius * 0.95f, center.Y + sin * radius * 0.95f);
        }

        var hand = -MathF.PI / 2 + 2 * MathF.PI * (float)Left;
        canvas.StrokeSize = 3;
        canvas.StrokeColor = color;
        canvas.DrawLine(center.X, center.Y, center.X + MathF.Cos(hand) * radius * 0.75f, center.Y + MathF.Sin(hand) * radius * 0.75f);
        canvas.DrawCircle(center, radius);
    }
}

/// <summary>
/// The whole game like a graphic timetable: time runs to the right, stations up, one line per team, a dot for every
/// challenge done.
/// </summary>
public sealed class TrafficChart : IDrawable
{
    public IReadOnlyList<ScorePoint> Points { get; set; } = [];

    public DateTimeOffset End { get; set; }

    public float Progress { get; set; } = 1;

    public Color Ink { get; set; } = Colors.Gray;

    public Color FirstColor { get; set; } = TeamColors.First;

    public Color SecondColor { get; set; } = TeamColors.Second;

    public void Draw(ICanvas canvas, RectF area)
    {
        if (Points.Count == 0)
        {
            return;
        }

        var plot = new RectF(area.X + 30, area.Y + 10, area.Width - 42, area.Height - 36);
        var start = Points[0].At;
        var whole = Math.Max(1, (End - start).TotalSeconds);
        var most = Math.Max(4, Points.Max(p => Math.Max(p.FirstStations, p.SecondStations)));
        canvas.FontSize = 10;
        canvas.FontColor = Ink;
        canvas.StrokeSize = 1;
        for (var i = 0; i <= 4; i++)
        {
            var y = plot.Bottom - plot.Height * i / 4;
            canvas.StrokeColor = Ink.WithAlpha(0.25f);
            canvas.DrawLine(plot.X, y, plot.Right, y);
            canvas.DrawString(Math.Round(most * i / 4.0).ToString(CultureInfo.CurrentCulture), area.X, y - 7, 24, 14, HorizontalAlignment.Right, VerticalAlignment.Center);
            var x = plot.X + plot.Width * i / 4;
            canvas.DrawLine(x, plot.Y, x, plot.Bottom);
            canvas.DrawString(StationControlTexts.LocalTime(start.AddSeconds(whole * i / 4)), x - 34, plot.Bottom + 6, 68, 14, HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        Line(p => p.FirstStations, FirstColor, Teams.First);
        Line(p => p.SecondStations, SecondColor, Teams.Second);

        void Line(Func<ScorePoint, int> value, Color color, string team)
        {
            PointF At(DateTimeOffset at, int stations) =>
                new(plot.X + (float)(Math.Clamp((at - start).TotalSeconds / whole, 0, 1) * plot.Width), plot.Bottom - (float)stations / most * plot.Height);

            var until = start.AddSeconds(whole * Progress);
            var path = new PathF(At(start, value(Points[0])));
            var last = value(Points[0]);
            foreach (var point in Points.TakeWhile(p => p.At <= until))
            {
                path.LineTo(At(point.At, last));
                path.LineTo(At(point.At, value(point)));
                last = value(point);
            }

            path.LineTo(At(until, last));
            canvas.StrokeColor = color;
            canvas.StrokeSize = 3;
            canvas.StrokeLineJoin = LineJoin.Round;
            canvas.DrawPath(path);
            canvas.FillColor = color;
            foreach (var point in Points.TakeWhile(p => p.At <= until).Where(p => p.ChallengeBy == team))
            {
                canvas.FillCircle(At(point.At, value(point)), 5);
            }
        }
    }
}
