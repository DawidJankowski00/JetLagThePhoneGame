using TransitGames.UI.Effects;
using Font = Microsoft.Maui.Graphics.Font;
using IImage = Microsoft.Maui.Graphics.IImage;

namespace TransitGames.Games.HideAndSeek.Maui.Effects;

/// <summary>An answer: the flaps of a departure board turn until the words stand.</summary>
public sealed class FlapBoardScene : Scene
{
    private const int Columns = 14;
    private const int MaxRows = 3;
    private const string Letters = "ABCDEFGHIJKLMNOPRSTUWYZ0123456789";
    private static readonly Color Flap = Color.FromArgb("#FF1B2524");
    private readonly IReadOnlyList<string> _rows;

    public FlapBoardScene(string text) => _rows = Wrap(text.ToUpperInvariant());

    public override void Draw(ICanvas canvas, RectF area)
    {
        var width = Math.Min(28, area.Width * 0.9f / Columns);
        var height = width * 1.45f;
        var top = area.Height * 0.27f - _rows.Count * height / 2;
        var left = area.Center.X - Columns * width / 2;
        canvas.FillColor = EffectColors.Ink;
        canvas.FillRoundedRectangle(left - 10, top - 10, Columns * width + 20, _rows.Count * height + 20, 8);
        canvas.Font = Font.DefaultBold;
        canvas.FontSize = width * 0.95f;
        for (var row = 0; row < _rows.Count; row++)
        {
            for (var column = 0; column < Columns; column++)
            {
                var cell = new RectF(left + column * width + 1, top + row * height + 1, width - 2, height - 2);
                DrawCell(canvas, cell, _rows[row][column], row * Columns + column);
            }
        }
    }

    private void DrawCell(ICanvas canvas, RectF cell, char letter, int index)
    {
        var stands = 0.2f + 0.6f * ((index * 7 + 3) % (_rows.Count * Columns)) / (_rows.Count * Columns);
        var turn = Progress * 45 + index * 0.37f;
        var isTurning = Progress < stands;
        canvas.FillColor = Flap;
        canvas.FillRoundedRectangle(cell, 3);
        canvas.FontColor = isTurning ? EffectColors.Paper.WithAlpha(0.55f) : EffectColors.Paper;
        var shown = isTurning ? Letters[(int)turn % Letters.Length] : letter;
        canvas.DrawString(shown.ToString(), cell, HorizontalAlignment.Center, VerticalAlignment.Center);
        if (isTurning)
        {
            // The falling half covers the upper part of the letter, then the lower one.
            var fall = turn % 1;
            canvas.FillColor = Flap.AddLuminosity(0.08f);
            canvas.FillRectangle(cell.X, cell.Y + cell.Height * fall * 0.5f, cell.Width, cell.Height * 0.5f * Math.Abs(1 - 2 * fall));
        }

        canvas.StrokeColor = Colors.Black.WithAlpha(0.6f);
        canvas.StrokeSize = 1;
        canvas.DrawLine(cell.X, cell.Center.Y, cell.Right, cell.Center.Y);
    }

    /// <summary>Whole words in centred rows; what does not fit is in the text below the board anyway.</summary>
    private static List<string> Wrap(string text)
    {
        var rows = new List<string>();
        var row = string.Empty;
        foreach (var word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var part = word.Length > Columns ? word[..(Columns - 1)] + "…" : word;
            if (row.Length > 0 && row.Length + 1 + part.Length > Columns)
            {
                rows.Add(row);
                row = string.Empty;
            }

            row = row.Length == 0 ? part : $"{row} {part}";
        }

        rows.Add(row);
        if (rows.Count > MaxRows)
        {
            rows = rows[..MaxRows];
            rows[^1] = (rows[^1].Length >= Columns ? rows[^1][..(Columns - 1)] : rows[^1]) + "…";
        }

        return [.. rows.Select(r => r.PadLeft((Columns + r.Length) / 2).PadRight(Columns))];
    }
}

/// <summary>A photo comes out of a luggage locker.</summary>
public sealed class LockerScene(IImage photo) : Scene
{
    private const int Columns = 4;
    private const int Rows = 3;
    private const int Opened = 5;

    public override void Draw(ICanvas canvas, RectF area)
    {
        var size = Math.Min(area.Width * 0.2f, 84);
        var wall = new RectF(area.Center.X - Columns * size / 2, area.Height * 0.27f - Rows * size / 2, Columns * size, Rows * size);
        var open = Smooth(Part(0.05f, 0.4f));
        var grow = Smooth(Part(0.4f, 0.95f));
        RectF locker = default;
        for (var i = 0; i < Columns * Rows; i++)
        {
            var door = new RectF(wall.X + i % Columns * size + 3, wall.Y + i / Columns * size + 3, size - 6, size - 6);
            if (i == Opened)
            {
                locker = door;
                canvas.FillColor = Colors.Black.WithAlpha(0.7f * (1 - grow));
                canvas.FillRectangle(door);
                door.Width *= 1 - open * 0.85f;
            }

            canvas.FillColor = (i == Opened ? EffectColors.Mint : EffectColors.Challenge.WithLuminosity(0.3f)).WithAlpha(1 - grow * 0.85f);
            canvas.FillRoundedRectangle(door, 4);
            canvas.FillColor = EffectColors.Ink.WithAlpha(1 - grow);
            canvas.FillCircle(door.Right - Math.Min(12, door.Width / 2), door.Center.Y, 4);
        }

        if (open < 1)
        {
            return;
        }

        var scale = Math.Min(area.Width * 0.84f / photo.Width, area.Height * 0.4f / photo.Height);
        var target = new SizeF(photo.Width * scale, photo.Height * scale);
        var (width, height) = (locker.Width + (target.Width - locker.Width) * grow, locker.Height + (target.Height - locker.Height) * grow);
        var center = new PointF(locker.Center.X + (area.Center.X - locker.Center.X) * grow, locker.Center.Y + (area.Height * 0.27f - locker.Center.Y) * grow);
        var frame = new RectF(center.X - width / 2, center.Y - height / 2, width, height);
        canvas.FillColor = EffectColors.Paper;
        canvas.FillRoundedRectangle(frame.Inflate(6, 6), 6);
        canvas.DrawImage(photo, frame.X, frame.Y, frame.Width, frame.Height);
    }
}

/// <summary>The dice roll along a platform; their sum moves a marker along the scale of disruptions.</summary>
public sealed class DiceScene(IReadOnlyList<int> dice, int scaleEnd) : Scene
{
    private static readonly (float X, float Y)[][] Pips =
    [
        [(0, 0)],
        [(-1, -1), (1, 1)],
        [(-1, -1), (0, 0), (1, 1)],
        [(-1, -1), (1, -1), (-1, 1), (1, 1)],
        [(-1, -1), (1, -1), (0, 0), (-1, 1), (1, 1)],
        [(-1, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (1, 1)],
    ];

    public override void Draw(ICanvas canvas, RectF area)
    {
        const int PerRow = 5;
        var size = Math.Min(54, area.Width * 0.85f / Math.Min(PerRow, Math.Max(3, dice.Count)) - 10);
        var rows = (dice.Count + PerRow - 1) / PerRow;
        var platform = area.Height * 0.27f;
        canvas.FillColor = Colors.White.WithAlpha(0.25f);
        canvas.FillRectangle(0, platform + 4, area.Width, 5);
        canvas.FillColor = Color.FromArgb("#FFFFC857");
        for (var x = 6f; x < area.Width; x += 22)
        {
            canvas.FillRectangle(x, platform + 12, 14, 4);
        }

        for (var i = 0; i < dice.Count; i++)
        {
            var row = i / PerRow;
            var inRow = Math.Min(PerRow, dice.Count - row * PerRow);
            var target = area.Center.X + (i % PerRow - (inRow - 1) / 2f) * (size + 10);
            var delay = 0.28f * i / dice.Count;
            var t = Part(delay, delay + 0.4f);
            var roll = 1 - (1 - t) * (1 - t);
            var bounce = MathF.Abs(MathF.Sin(t * MathF.PI * 3)) * (1 - t) * 46;
            var center = new PointF(-size + (target + size) * roll, platform - size / 2 - (rows - 1 - row) * (size + 6) - bounce);
            var value = t < 1 ? (dice[i] + (int)((1 - t) * 14)) % 6 + 1 : dice[i];
            DrawDie(canvas, center, size, (roll - 1) * 540, value);
        }

        DrawScale(canvas, new RectF(area.Width * 0.08f, platform + 42, area.Width * 0.84f, 14));
    }

    private static void DrawDie(ICanvas canvas, PointF center, float size, float angle, int value)
    {
        canvas.SaveState();
        canvas.Translate(center.X, center.Y);
        canvas.Rotate(angle);
        canvas.FillColor = EffectColors.Paper;
        canvas.FillRoundedRectangle(-size / 2, -size / 2, size, size, size * 0.18f);
        canvas.FillColor = EffectColors.Ink;
        foreach (var (x, y) in Pips[value - 1])
        {
            canvas.FillCircle(x * size * 0.26f, y * size * 0.26f, size * 0.09f);
        }

        canvas.RestoreState();
    }

    private void DrawScale(ICanvas canvas, RectF scale)
    {
        var sum = Math.Min(scaleEnd, dice.Sum());
        var step = scale.Width / scaleEnd;
        var reached = sum * Smooth(Part(0.7f, 1));
        for (var i = 0; i < scaleEnd; i++)
        {
            var color = i + 1 >= scaleEnd - 4 ? EffectColors.Coral : EffectColors.Mint;
            canvas.FillColor = i < reached ? color : color.WithAlpha(0.22f);
            canvas.FillRectangle(scale.X + i * step + 1, scale.Y, step - 2, scale.Height);
        }

        canvas.FontColor = Colors.White;
        canvas.FontSize = 12;
        canvas.DrawString("1", scale.X, scale.Bottom + 4, 30, 18, HorizontalAlignment.Left, VerticalAlignment.Top);
        canvas.DrawString($"{scaleEnd}+", scale.Right - 40, scale.Bottom + 4, 40, 18, HorizontalAlignment.Right, VerticalAlignment.Top);
    }
}

/// <summary>The end game: the lamps of the platform go out from both ends, a torch stays.</summary>
public sealed class LightsOutScene : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        canvas.FillColor = EffectColors.Night.WithAlpha(0.4f + 0.6f * Part(0, 0.7f));
        canvas.FillRectangle(area);
        const int Lamps = 7;
        var ground = area.Height * 0.38f;
        for (var i = 0; i < Lamps; i++)
        {
            var x = area.Width * (i + 0.5f) / Lamps;
            var order = Math.Min(i, Lamps - 1 - i) / (Lamps / 2f);
            var isOn = Progress < 0.15f + order * 0.45f;
            canvas.StrokeColor = Colors.White.WithAlpha(0.3f);
            canvas.StrokeSize = 3;
            canvas.DrawLine(x, ground, x, ground - 110);
            canvas.FillColor = isOn ? Color.FromArgb("#FFFFE9A8") : Color.FromArgb("#FF3B4A60");
            canvas.FillCircle(x, ground - 114, 8);
            if (isOn)
            {
                canvas.FillColor = Color.FromArgb("#33FFE9A8");
                var cone = new PathF(x, ground - 110);
                cone.LineTo(x - 32, ground);
                cone.LineTo(x + 32, ground);
                cone.Close();
                canvas.FillPath(cone);
            }
        }

        canvas.FillColor = Colors.White.WithAlpha(0.25f);
        canvas.FillRectangle(0, ground, area.Width, 4);
        var torch = Part(0.65f, 1);
        if (torch > 0)
        {
            var x = area.Center.X + MathF.Sin(torch * MathF.PI * 2) * area.Width * 0.28f * (1 - torch);
            canvas.FillColor = Color.FromArgb("#FFFFE9A8").WithAlpha(0.18f * torch);
            canvas.FillCircle(x, ground - 50, 74);
            canvas.FillColor = Color.FromArgb("#FFFFE9A8").WithAlpha(0.35f * torch);
            canvas.FillCircle(x, ground - 50, 48);
        }
    }
}

/// <summary>A new round: a turntable swaps the engine of the last hider for the one of the next.</summary>
public sealed class TurntableScene : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var radius = Math.Min(area.Width * 0.28f, 120);
        var center = new PointF(area.Center.X, area.Height * 0.27f);
        canvas.StrokeColor = Colors.White.WithAlpha(0.35f);
        canvas.StrokeSize = 4;
        for (var i = 0; i < 6; i++)
        {
            var angle = MathF.PI / 6 + i * MathF.PI / 3 - MathF.PI / 6;
            var (dx, dy) = (MathF.Cos(angle), MathF.Sin(angle));
            foreach (var side in new[] { -5, 5 })
            {
                canvas.DrawLine(
                    center.X + dx * (radius + 6) - dy * side, center.Y + dy * (radius + 6) + dx * side,
                    center.X + dx * radius * 1.7f - dy * side, center.Y + dy * radius * 1.7f + dx * side);
            }
        }

        canvas.FillColor = EffectColors.Ink;
        canvas.FillCircle(center, radius);
        canvas.DrawCircle(center, radius);

        canvas.SaveState();
        canvas.Translate(center.X, center.Y);
        canvas.Rotate(180 * Smooth(Part(0.25f, 0.8f)));
        canvas.FillColor = Colors.White.WithAlpha(0.2f);
        canvas.FillRectangle(-radius, -14, radius * 2, 28);
        var arrive = (1 - Smooth(Part(0, 0.22f))) * area.Width * 0.6f;
        Engine(canvas, -radius * 0.5f - arrive, radius * 0.42f, EffectColors.Coral);
        Engine(canvas, radius * 0.5f + arrive, radius * 0.42f, EffectColors.Mint);
        canvas.RestoreState();
    }

    private static void Engine(ICanvas canvas, float x, float length, Color color)
    {
        canvas.FillColor = color;
        canvas.FillRoundedRectangle(x - length, -12, length * 2, 24, 7);
        canvas.FillColor = EffectColors.Ink.WithAlpha(0.7f);
        canvas.FillRoundedRectangle(x - length + 6, -7, 11, 14, 3);
        canvas.FillRoundedRectangle(x + length - 17, -7, 11, 14, 3);
        canvas.FillCircle(x, 0, 5);
    }
}

/// <summary>The standings as platforms: every train has come as far as its best run; the running one is still moving.</summary>
public sealed class PlatformsScene(IReadOnlyList<PlatformsScene.Platform> platforms) : Scene
{
    public const double RowHeight = 62;
    private const int WindowsPerTrain = 4;

    /// <param name="Share">Its time as a part of the longest one.</param>
    public sealed record Platform(string Name, string Time, float Share, string ColorKey, bool IsRunning);

    public override void Draw(ICanvas canvas, RectF area)
    {
        for (var i = 0; i < platforms.Count; i++)
        {
            var platform = platforms[i];
            var top = i * (float)RowHeight;
            canvas.FillColor = i == 0 ? EffectColors.Coral : EffectColors.Challenge;
            canvas.FillRoundedRectangle(0, top + 6, 36, 36, 6);
            canvas.Font = Font.DefaultBold;
            canvas.FontColor = Colors.White;
            canvas.FontSize = 20;
            canvas.DrawString($"{i + 1}", 0, top + 6, 36, 36, HorizontalAlignment.Center, VerticalAlignment.Center);

            var text = Application.Current?.RequestedTheme == AppTheme.Dark ? Colors.White : EffectColors.Ink;
            canvas.FontColor = text;
            canvas.FontSize = 15;
            canvas.DrawString(platform.Name, 46, top + 2, area.Width - 150, 20, HorizontalAlignment.Left, VerticalAlignment.Center);
            canvas.DrawString(platform.Time, area.Width - 104, top + 2, 104, 20, HorizontalAlignment.Right, VerticalAlignment.Center);

            var track = new RectF(46, top + 44, area.Width - 46, 3);
            canvas.FillColor = text.WithAlpha(0.3f);
            canvas.FillRectangle(track);
            if (platform.Share <= 0)
            {
                continue;
            }

            const float Train = 58;
            var x = track.X + (track.Width - Train) * platform.Share * Smooth(Part(0, 0.9f));
            canvas.FillColor = ColorOf(platform.ColorKey);
            canvas.FillRoundedRectangle(x, top + 24, Train, 18, 5);
            canvas.FillColor = platform.IsRunning ? Color.FromArgb("#FFFFE9A8") : Colors.White.WithAlpha(0.55f);
            for (var window = 0; window < WindowsPerTrain; window++)
            {
                canvas.FillRectangle(x + 6 + window * 12, top + 28, 8, 6);
            }
        }
    }

    private static Color ColorOf(string key) => Application.Current?.Resources.TryGetValue(key, out var value) == true && value is Color color ? color : Colors.Gray;
}

/// <summary>The shape of a walk, without a map: start as a dot, end as a ring.</summary>
public sealed class TraceDrawing(IReadOnlyList<double> shape) : IDrawable
{
    public void Draw(ICanvas canvas, RectF area)
    {
        if (shape.Count < 4)
        {
            return;
        }

        var points = shape.Chunk(2).Select(p => (X: (float)p[0], Y: (float)p[1])).ToList();
        var (left, right) = (points.Min(p => p.X), points.Max(p => p.X));
        var (bottom, top) = (points.Min(p => p.Y), points.Max(p => p.Y));
        var inner = area.Inflate(-14, -14);
        var scale = Math.Min(inner.Width / Math.Max(1, right - left), inner.Height / Math.Max(1, top - bottom));
        PointF At((float X, float Y) p) => new(
            inner.Center.X + (p.X - (left + right) / 2) * scale,
            inner.Center.Y - (p.Y - (bottom + top) / 2) * scale);

        canvas.FillColor = EffectColors.Paper;
        canvas.FillRoundedRectangle(area, 10);
        var path = new PathF(At(points[0]));
        foreach (var point in points.Skip(1))
        {
            path.LineTo(At(point));
        }

        canvas.StrokeColor = EffectColors.Disruption;
        canvas.StrokeSize = 4;
        canvas.StrokeLineJoin = LineJoin.Round;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.DrawPath(path);
        canvas.FillColor = EffectColors.Ink;
        canvas.FillCircle(At(points[0]), 6);
        canvas.StrokeColor = EffectColors.Ink;
        canvas.StrokeSize = 3;
        canvas.DrawCircle(At(points[^1]), 7);
    }
}
