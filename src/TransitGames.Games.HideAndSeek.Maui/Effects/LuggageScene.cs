using TransitGames.UI.Effects;
using Font = Microsoft.Maui.Graphics.Font;

namespace TransitGames.Games.HideAndSeek.Maui.Effects;

/// <summary>New cards: luggage tags come along a baggage belt and turn over one by one.</summary>
public sealed class LuggageScene(IReadOnlyList<(string Label, Color Color)> tags) : Scene
{
    private const int PerRow = 4;

    public override void Draw(ICanvas canvas, RectF area)
    {
        if (tags.Count == 0)
        {
            return;
        }

        var inRow = Math.Min(PerRow, tags.Count);
        var rows = (tags.Count + PerRow - 1) / PerRow;
        var width = Math.Min(76, area.Width * 0.86f / inRow - 10);
        var height = width * 1.35f;
        for (var row = 0; row < rows; row++)
        {
            var belt = area.Height * 0.3f - (rows - 1 - row) * (height + 34);
            DrawBelt(canvas, area.Width, belt);
            var count = Math.Min(PerRow, tags.Count - row * PerRow);
            for (var i = 0; i < count; i++)
            {
                var index = row * PerRow + i;
                var target = area.Center.X + (i - (count - 1) / 2f) * (width + 10);
                var arrive = Smooth(Part(0.05f * i, 0.5f + 0.05f * i));
                var x = -width + (target + width) * arrive;
                var turn = Part(0.58f + 0.3f * index / tags.Count, 0.7f + 0.3f * index / tags.Count);
                DrawTag(canvas, new PointF(x, belt - height / 2 - 6), width, height, tags[index], turn);
            }
        }
    }

    private void DrawBelt(ICanvas canvas, float width, float y)
    {
        canvas.FillColor = Colors.Black.WithAlpha(0.45f);
        canvas.FillRoundedRectangle(-10, y, width + 20, 18, 9);
        canvas.StrokeColor = Colors.White.WithAlpha(0.35f);
        canvas.StrokeSize = 2;
        var shift = Math.Min(Progress, 0.6f) * 420 % 28; // it stops when everything has arrived
        for (var x = shift - 28; x < width; x += 28)
        {
            canvas.DrawLine(x, y + 3, x + 8, y + 15);
        }
    }

    private static void DrawTag(ICanvas canvas, PointF center, float width, float height, (string Label, Color Color) tag, float turn)
    {
        var isFront = turn > 0.5f;
        var shown = Math.Max(0.04f, Math.Abs(1 - 2 * turn)) * width;
        var box = new RectF(center.X - shown / 2, center.Y - height / 2, shown, height);
        canvas.FillColor = isFront ? EffectColors.Paper : EffectColors.Challenge;
        canvas.FillRoundedRectangle(box, 9);
        if (isFront)
        {
            canvas.FillColor = tag.Color;
            canvas.FillRoundedRectangle(box.X, box.Bottom - height * 0.3f, box.Width, height * 0.3f, 0, 0, 9, 9);
        }

        // The hole for the strap.
        canvas.FillColor = EffectColors.Backdrop.WithAlpha(1);
        canvas.FillEllipse(center.X - shown * 0.1f, box.Y + height * 0.09f, shown * 0.2f, width * 0.2f);
        if (isFront && turn > 0.8f)
        {
            canvas.Font = Font.DefaultBold;
            canvas.FontColor = EffectColors.Ink;
            canvas.FontSize = width * 0.34f;
            canvas.DrawString(tag.Label, box.X, box.Y + height * 0.24f, box.Width, height * 0.45f, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
        else if (!isFront)
        {
            canvas.StrokeColor = EffectColors.Mint.WithAlpha(0.7f);
            canvas.StrokeSize = 3;
            for (var line = 0; line < 3; line++)
            {
                var y = box.Y + height * (0.5f + line * 0.13f);
                canvas.DrawLine(box.X + shown * 0.2f, y, box.Right - shown * 0.2f, y);
            }
        }
    }
}
