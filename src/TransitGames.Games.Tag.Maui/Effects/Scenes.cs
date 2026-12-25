namespace TransitGames.Games.Tag.Maui.Effects;

/// <summary>Colours of the effects: a transit signage look of our own, the same in both themes.</summary>
internal static class EffectColors
{
    public static readonly Color Backdrop = Color.FromArgb("#F0123B3A");
    public static readonly Color Paper = Color.FromArgb("#FFFDF6E3");
    public static readonly Color Ink = Color.FromArgb("#FF20302F");
    public static readonly Color Challenge = Color.FromArgb("#FF00897B");
    public static readonly Color Disruption = Color.FromArgb("#FFEF6C00");
    public static readonly Color Coral = Color.FromArgb("#FFFF7A59");
    public static readonly Color Mint = Color.FromArgb("#FF7FE0C3");
    public static readonly Color Night = Color.FromArgb("#FF16243A");
}

/// <summary>A drawing that plays from 0 to 1 behind the text of an effect.</summary>
internal abstract class Scene : IDrawable
{
    public float Progress { get; set; }

    public abstract void Draw(ICanvas canvas, RectF area);

    /// <summary>The part of the animation between two moments, as its own 0–1.</summary>
    protected float Part(float from, float to) => Math.Clamp((Progress - from) / (to - from), 0, 1);

    protected static float Smooth(float t) => t * t * (3 - 2 * t);
}

/// <summary>A card is done or taken: a conductor's punch closes on the ticket, leaves a hole and the chad falls out.</summary>
internal sealed class PunchScene(Color accent) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var width = Math.Min(area.Width * 0.7f, 280);
        var ticket = new RectF(area.Center.X - width / 2, area.Center.Y - width * 0.75f, width, width * 0.5f);
        var shake = Part(0.35f, 0.5f) is > 0 and < 1 and var s ? MathF.Sin(s * 18) * 4 : 0;
        ticket = ticket.Offset(shake, 0);

        canvas.FillColor = EffectColors.Paper;
        canvas.FillRoundedRectangle(ticket, 10);
        canvas.FillColor = accent;
        canvas.FillRoundedRectangle(ticket.X, ticket.Y, ticket.Width, ticket.Height * 0.24f, 10, 10, 0, 0);
        canvas.StrokeColor = EffectColors.Ink.WithAlpha(0.35f);
        canvas.StrokeSize = 3;
        for (var line = 0; line < 3; line++)
        {
            var y = ticket.Y + ticket.Height * (0.42f + line * 0.18f);
            canvas.DrawLine(ticket.X + 18, y, ticket.X + ticket.Width * (0.62f - line * 0.1f), y);
        }

        var hole = new PointF(ticket.Right - ticket.Width * 0.18f, ticket.Y + ticket.Height * 0.62f);
        var radius = ticket.Height * 0.16f;
        var closing = Smooth(Part(0, 0.35f));
        if (closing < 1)
        {
            canvas.StrokeColor = accent;
            canvas.StrokeSize = 6;
            canvas.DrawCircle(hole, radius + (1 - closing) * area.Width * 0.4f);
            return;
        }

        canvas.FillColor = EffectColors.Backdrop.WithAlpha(1);
        canvas.FillCircle(hole, radius);
        var fall = Part(0.35f, 1);
        canvas.FillColor = EffectColors.Paper.WithAlpha(1 - fall);
        canvas.FillCircle(hole.X - fall * 30, hole.Y + fall * fall * area.Height * 0.4f, radius);
    }
}

/// <summary>A veto: the arm of a level crossing comes down and its lights blink.</summary>
internal sealed class BarrierScene : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var length = Math.Min(area.Width * 0.8f, 330);
        var pivot = new PointF(area.Center.X - length / 2, area.Center.Y - 40);
        var down = Part(0, 0.55f);
        var bounce = Part(0.55f, 0.8f);
        var angle = -80 * (1 - Smooth(down)) - MathF.Sin(bounce * MathF.PI) * 6;

        canvas.FillColor = Colors.LightGray;
        canvas.FillRoundedRectangle(pivot.X - 9, pivot.Y - 14, 18, 120, 5);

        canvas.SaveState();
        canvas.Translate(pivot.X, pivot.Y);
        canvas.Rotate(angle);
        const int stripes = 8;
        for (var i = 0; i < stripes; i++)
        {
            canvas.FillColor = i % 2 == 0 ? EffectColors.Coral : Colors.White;
            canvas.FillRectangle(i * length / stripes, -9, length / stripes + 0.5f, 18);
        }

        canvas.RestoreState();

        var left = (int)(Progress * 10) % 2 == 0;
        for (var side = 0; side < 2; side++)
        {
            canvas.FillColor = left == (side == 0) ? EffectColors.Coral : EffectColors.Coral.WithAlpha(0.25f);
            canvas.FillCircle(pivot.X + side * 34 - 17, pivot.Y - 40, 13);
        }
    }
}

/// <summary>A catch on a line map: the chasers' lines reach the runner's and meet at an interchange.</summary>
internal sealed class InterchangeScene(int chasers) : Scene
{
    private static readonly Color[] LineColors =
        [EffectColors.Coral, Color.FromArgb("#FFFFC857"), Color.FromArgb("#FF9AA5F5"), Color.FromArgb("#FFE58BC4")];

    public override void Draw(ICanvas canvas, RectF area)
    {
        var node = new PointF(area.Center.X + area.Width * 0.12f, area.Height * 0.27f);
        canvas.StrokeSize = 10;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeLineJoin = LineJoin.Round;

        var run = Smooth(Part(0, 0.45f));
        Line(canvas, EffectColors.Mint, new PointF(0, node.Y), node, node, run);
        var lines = Math.Clamp(chasers, 1, LineColors.Length);
        for (var i = 0; i < lines; i++)
        {
            var start = new PointF(area.Width * (0.1f + 0.8f * i / Math.Max(1, lines - 1)), 0);
            Line(canvas, LineColors[i], start, new PointF(start.X, node.Y - Math.Abs(node.X - start.X)), node, Smooth(Part(0.1f, 0.55f)));
        }

        var meet = Part(0.55f, 1);
        if (meet <= 0)
        {
            return;
        }

        canvas.StrokeColor = Colors.White.WithAlpha(1 - meet);
        canvas.StrokeSize = 5;
        canvas.DrawCircle(node, 18 + meet * area.Width * 0.35f);
        canvas.FillColor = Colors.White;
        canvas.FillCircle(node, 20);
        canvas.StrokeColor = EffectColors.Ink;
        canvas.StrokeSize = 6;
        canvas.DrawCircle(node, 16);
    }

    /// <summary>A bent line drawn up to <paramref name="part"/> of its length.</summary>
    private static void Line(ICanvas canvas, Color color, PointF from, PointF bend, PointF to, float part)
    {
        if (part <= 0)
        {
            return;
        }

        var (first, second) = (from.Distance(bend), bend.Distance(to));
        var length = part * (first + second);
        var path = new PathF(from);
        if (first > 0)
        {
            path.LineTo(Along(from, bend, Math.Min(1, length / first)));
        }

        if (length > first && second > 0)
        {
            path.LineTo(Along(bend, to, (length - first) / second));
        }

        canvas.StrokeColor = color;
        canvas.DrawPath(path);
    }

    private static PointF Along(PointF a, PointF b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
}

/// <summary>The night break: the moon rises over a parked tram whose windows go dark one by one.</summary>
internal sealed class NightScene : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        canvas.FillColor = EffectColors.Night;
        canvas.FillRectangle(area);
        var random = new Random(7); // the same sky in every frame
        for (var i = 0; i < 40; i++)
        {
            var (x, y, glow) = (random.NextSingle() * area.Width, random.NextSingle() * area.Height * 0.4f, random.NextSingle());
            canvas.FillColor = Colors.White.WithAlpha(Part(glow * 0.5f, glow * 0.5f + 0.3f) * (0.4f + glow * 0.6f));
            canvas.FillCircle(x, y, 1 + glow * 1.5f);
        }

        var rise = Smooth(Part(0, 0.7f));
        var moon = new PointF(area.Width * 0.75f, area.Height * (0.45f - 0.3f * rise));
        canvas.FillColor = EffectColors.Paper;
        canvas.FillCircle(moon, 28);
        canvas.FillColor = EffectColors.Night;
        canvas.FillCircle(moon.X - 12, moon.Y - 6, 25);

        var width = Math.Min(area.Width * 0.72f, 300);
        var tram = new RectF(area.Center.X - width / 2, area.Height * 0.32f, width, width * 0.26f);
        canvas.FillColor = EffectColors.Challenge.WithLuminosity(0.22f);
        canvas.FillRoundedRectangle(tram, 14);
        const int windows = 6;
        for (var i = 0; i < windows; i++)
        {
            var lit = 1 - Part(0.3f + i * 0.1f, 0.38f + i * 0.1f);
            canvas.FillColor = Color.FromArgb("#FF2A3B55").AddLuminosity(lit * 0.45f);
            canvas.FillRoundedRectangle(tram.X + 12 + i * (width - 24) / windows, tram.Y + 12, (width - 24) / windows - 6, tram.Height * 0.42f, 4);
        }

        canvas.StrokeColor = Colors.White.WithAlpha(0.35f);
        canvas.StrokeSize = 3;
        canvas.DrawLine(0, tram.Bottom + 9, area.Width, tram.Bottom + 9);
    }
}

/// <summary>The end: a line runs through its stops to the terminus while small tickets rain down.</summary>
internal sealed class TerminusScene : Scene
{
    private static readonly Color[] Paper = [EffectColors.Mint, EffectColors.Coral, EffectColors.Paper, Color.FromArgb("#FFFFC857")];

    public override void Draw(ICanvas canvas, RectF area)
    {
        var y = area.Height * 0.27f;
        var (from, to) = (area.Width * 0.1f, area.Width * 0.86f);
        var reached = from + (to - from) * Smooth(Part(0, 0.4f));
        canvas.StrokeSize = 10;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeColor = Colors.White.WithAlpha(0.2f);
        canvas.DrawLine(from, y, to, y);
        canvas.StrokeColor = EffectColors.Mint;
        canvas.DrawLine(from, y, reached, y);
        for (var i = 0; i < 5; i++)
        {
            var x = from + (to - from) * i / 4;
            canvas.FillColor = x <= reached ? Colors.White : Colors.White.WithAlpha(0.3f);
            canvas.FillCircle(x, y, i == 4 ? 15 + 6 * MathF.Sin(Part(0.4f, 0.7f) * MathF.PI) : 8);
        }

        var random = new Random(11);
        for (var i = 0; i < 46; i++)
        {
            var (x, delay, speed, spin) = (random.NextSingle(), random.NextSingle() * 0.4f, 0.7f + random.NextSingle() * 0.6f, random.NextSingle());
            var t = Part(0.35f + delay * 0.5f, 1);
            if (t <= 0)
            {
                continue;
            }

            canvas.SaveState();
            canvas.Translate(x * area.Width + MathF.Sin(t * 6 + i) * 14, -20 + t * speed * area.Height * 1.1f);
            canvas.Rotate(spin * 360 + t * 300);
            canvas.FillColor = Paper[i % Paper.Length];
            canvas.FillRoundedRectangle(-8, -4, 16, 8, 2);
            canvas.RestoreState();
        }
    }
}

/// <summary>A paper ticket: coloured head, a torn-off stub line with notches; disruptions carry warning stripes.</summary>
internal sealed class TicketShape(Color accent, bool striped, bool doubled) : IDrawable
{
    public const float HeadHeight = 54;
    public const float StubHeight = 92;

    public void Draw(ICanvas canvas, RectF area)
    {
        var paper = area.Inflate(-8, -8);
        if (doubled)
        {
            canvas.SaveState();
            canvas.Rotate(3, area.Center.X, area.Center.Y);
            canvas.FillColor = accent.WithAlpha(0.55f);
            canvas.FillRoundedRectangle(paper, 14);
            canvas.RestoreState();
        }

        canvas.FillColor = EffectColors.Paper;
        canvas.FillRoundedRectangle(paper, 14);
        canvas.SaveState();
        canvas.ClipRectangle(paper.X, paper.Y, paper.Width, HeadHeight);
        canvas.FillColor = accent;
        canvas.FillRoundedRectangle(paper.X, paper.Y, paper.Width, HeadHeight + 14, 14);
        if (striped)
        {
            canvas.FillColor = EffectColors.Ink.WithAlpha(0.28f);
            for (var x = paper.X - HeadHeight; x < paper.Right; x += 34)
            {
                var stripe = new PathF(x, paper.Y + HeadHeight);
                stripe.LineTo(x + 14, paper.Y + HeadHeight);
                stripe.LineTo(x + 14 + HeadHeight, paper.Y);
                stripe.LineTo(x + HeadHeight, paper.Y);
                stripe.Close();
                canvas.FillPath(stripe);
            }
        }

        canvas.RestoreState();

        var tear = paper.Bottom - StubHeight;
        canvas.StrokeColor = EffectColors.Ink.WithAlpha(0.4f);
        canvas.StrokeSize = 2;
        canvas.StrokeDashPattern = [4, 4];
        canvas.DrawLine(paper.X + 16, tear, paper.Right - 16, tear);
        canvas.StrokeDashPattern = null;
        canvas.FillColor = EffectColors.Backdrop.WithAlpha(1);
        canvas.FillCircle(paper.X, tear, 9);
        canvas.FillCircle(paper.Right, tear, 9);
    }
}
