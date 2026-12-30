namespace TransitGames.UI.Effects;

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
