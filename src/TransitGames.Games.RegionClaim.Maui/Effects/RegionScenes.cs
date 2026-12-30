using TransitGames.Core.Games;
using TransitGames.UI.Effects;
using Font = Microsoft.Maui.Graphics.Font;

namespace TransitGames.Games.RegionClaim.Maui.Effects;

/// <summary>A region claimed: the conductor's stamp comes down on the map and leaves name, time and the team's colour.</summary>
public sealed class StampScene(Color color, string name, string time) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var center = new PointF(area.Center.X, area.Height * 0.28f);
        var fall = Part(0, 0.35f);
        var lift = Smooth(Part(0.45f, 0.75f));
        var pressed = Part(0.35f, 0.4f) > 0;

        // Folded map paper.
        var width = Math.Min(area.Width * 0.84f, 340);
        var paper = new RectF(center.X - width / 2, center.Y - 90, width, 180);
        canvas.FillColor = EffectColors.Paper;
        canvas.FillRoundedRectangle(paper, 6);
        canvas.StrokeColor = EffectColors.Ink.WithAlpha(0.12f);
        canvas.StrokeSize = 2;
        for (var i = 1; i < 4; i++)
        {
            canvas.DrawLine(paper.X + width * i / 4, paper.Y, paper.X + width * i / 4, paper.Bottom);
        }

        if (pressed)
        {
            canvas.SaveState();
            canvas.Translate(center.X, center.Y);
            canvas.Rotate(-9);
            canvas.StrokeColor = canvas.FontColor = color.WithLuminosity(0.35f);
            canvas.StrokeSize = 5;
            canvas.DrawRoundedRectangle(-130, -48, 260, 96, 12);
            canvas.StrokeSize = 2;
            canvas.DrawRoundedRectangle(-122, -40, 244, 80, 8);
            canvas.Font = Font.DefaultBold;
            canvas.FontSize = name.Length > 16 ? 18 : 26;
            canvas.DrawString(name.ToUpperInvariant(), -118, -36, 236, 44, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.FontSize = 17;
            canvas.DrawString(time, -118, 8, 236, 26, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.RestoreState();
        }

        var y = center.Y - (1 - fall * fall) * 320 - lift * 380;
        if (y > -260)
        {
            canvas.FillColor = Color.FromArgb("#FF6D4C41");
            canvas.FillRoundedRectangle(center.X - 17, y - 190, 34, 120, 14);
            canvas.FillCircle(center.X, y - 190, 27);
            canvas.FillColor = Color.FromArgb("#FF3E2723");
            canvas.FillRoundedRectangle(center.X - 118, y - 76, 236, 34, 8);
        }
    }
}

/// <summary>The sealed challenge: the string of a waybill is torn off and the paper rolls open.</summary>
public sealed class WaybillScene : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var center = new PointF(area.Center.X, area.Height * 0.29f);
        var width = Math.Min(area.Width * 0.7f, 280);
        var open = Smooth(Part(0.45f, 1));
        var height = 56 + open * 170;
        var paper = new RectF(center.X - width / 2, center.Y - height / 2, width, height);
        canvas.FillColor = EffectColors.Paper;
        canvas.FillRectangle(paper);
        canvas.StrokeColor = EffectColors.Ink.WithAlpha(0.3f);
        canvas.StrokeSize = 3;
        for (var line = 0; line < 6; line++)
        {
            var y = paper.Y + 30 + line * 28;
            if (y < paper.Bottom - 16)
            {
                canvas.DrawLine(paper.X + 24, y, paper.Right - 24 - line % 3 * 34, y);
            }
        }

        // The rolls at both ends get thinner while the paper opens.
        var roll = 28 - open * 14;
        canvas.FillColor = Color.FromArgb("#FFE6D8B0");
        canvas.FillRoundedRectangle(paper.X - 8, paper.Y - roll / 2, width + 16, roll, roll / 2);
        canvas.FillRoundedRectangle(paper.X - 8, paper.Bottom - roll / 2, width + 16, roll, roll / 2);

        var tear = Part(0.1f, 0.45f);
        if (tear < 1)
        {
            canvas.StrokeColor = EffectColors.Coral.WithAlpha(1 - tear * 0.6f);
            canvas.StrokeSize = 6;
            var gap = tear * area.Width * 0.6f;
            canvas.DrawLine(center.X - gap, center.Y - 44 - gap * 0.3f, center.X - gap, center.Y + 44 + gap * 0.2f);
            canvas.DrawLine(center.X - width / 2 - 12 - gap, center.Y, center.X - 4 - gap, center.Y - gap * 0.2f);
            canvas.DrawLine(center.X + 4 + gap, center.Y - gap * 0.2f, center.X + width / 2 + 12 + gap, center.Y);
            canvas.FillColor = EffectColors.Coral;
            canvas.FillCircle(center.X - gap, center.Y, 10);
        }
    }
}

/// <summary>A challenge done: pliers close on a lead seal and the region behind fills with the colour of the team.</summary>
public sealed class SealScene(Color color) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var center = new PointF(area.Center.X, area.Height * 0.28f);
        var close = Smooth(Part(0, 0.4f));
        var filled = Smooth(Part(0.4f, 0.85f));
        canvas.FillColor = color.WithAlpha(0.35f);
        canvas.FillCircle(center, filled * area.Width * 0.55f);

        // Wire and seal.
        canvas.StrokeColor = Colors.LightGray;
        canvas.StrokeSize = 4;
        canvas.DrawEllipse(center.X - 34, center.Y + 10, 68, 74);
        canvas.FillColor = Color.FromArgb("#FF90A4AE");
        canvas.FillCircle(center, 34 - close * 4);
        canvas.StrokeColor = Color.FromArgb("#FF546E7A");
        canvas.StrokeSize = 3;
        canvas.DrawCircle(center, 34 - close * 4);
        if (close >= 1)
        {
            canvas.FillColor = color;
            canvas.FillCircle(center, 17);
        }

        var away = Smooth(Part(0.5f, 0.8f)) * 260;
        for (var side = -1; side <= 1; side += 2)
        {
            canvas.SaveState();
            canvas.Translate(center.X + side * (34 + (1 - close) * 46 + away), center.Y - away * 0.4f);
            canvas.Rotate(side * (10 + (1 - close) * 16));
            canvas.FillColor = Color.FromArgb("#FF455A64");
            canvas.FillRoundedRectangle(side < 0 ? -26 : 0, -22, 26, 44, 5);
            canvas.FillColor = EffectColors.Coral;
            canvas.FillRoundedRectangle(side < 0 ? -44 : 26, -150, 18, 170, 9);
            canvas.RestoreState();
        }
    }
}

/// <summary>A challenge failed: the letter comes back with a stamp across it.</summary>
public sealed class ReturnedScene(string stamp) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var center = new PointF(area.Center.X, area.Height * 0.28f);
        var slide = (1 - Smooth(Part(0, 0.35f))) * area.Width;
        var width = Math.Min(area.Width * 0.76f, 300);
        var letter = new RectF(center.X - width / 2 + slide, center.Y - width * 0.3f, width, width * 0.6f);
        canvas.FillColor = EffectColors.Paper;
        canvas.FillRoundedRectangle(letter, 8);
        canvas.StrokeColor = EffectColors.Ink.WithAlpha(0.3f);
        canvas.StrokeSize = 3;
        canvas.DrawLine(letter.X, letter.Y, letter.Center.X, letter.Center.Y);
        canvas.DrawLine(letter.Right, letter.Y, letter.Center.X, letter.Center.Y);

        var hit = Part(0.45f, 0.6f);
        if (hit > 0)
        {
            var scale = 1 + (1 - Smooth(hit)) * 1.4f;
            canvas.SaveState();
            canvas.Translate(center.X, center.Y);
            canvas.Rotate(-14);
            canvas.Scale(scale, scale);
            canvas.StrokeColor = canvas.FontColor = Color.FromArgb("#FFC62828").WithAlpha(Smooth(hit));
            canvas.StrokeSize = 5;
            canvas.DrawRoundedRectangle(-125, -27, 250, 54, 8);
            canvas.Font = Font.DefaultBold;
            canvas.FontSize = stamp.Length > 14 ? 21 : 27;
            canvas.DrawString(stamp.ToUpperInvariant(), -125, -27, 250, 54, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.RestoreState();
        }
    }
}

/// <summary>
/// The score as two trains on two tracks: every region is a wagon, a sealed one carries a seal. The longer train is ahead.
/// </summary>
public sealed class TrainsDrawable : IDrawable
{
    public int FirstWagons { get; set; }

    public int FirstSeals { get; set; }

    public int SecondWagons { get; set; }

    public int SecondSeals { get; set; }

    /// <summary>Wagons shown now; runs after the real number when it changes.</summary>
    public float FirstShown { get; set; }

    public float SecondShown { get; set; }

    public void Draw(ICanvas canvas, RectF area)
    {
        canvas.FillColor = TeamColors.Dark;
        canvas.FillRectangle(area);
        var most = Math.Max(6, Math.Max(FirstWagons, SecondWagons));
        var wagon = Math.Min(34, (area.Width - 62) / most);
        Train(canvas, area, area.Height * 0.44f, TeamColors.First, FirstShown, FirstSeals, wagon);
        Train(canvas, area, area.Height * 0.92f, TeamColors.Second, SecondShown, SecondSeals, wagon);
    }

    private static void Train(ICanvas canvas, RectF area, float rail, Color color, float shown, int seals, float wagon)
    {
        canvas.StrokeColor = Colors.White.WithAlpha(0.3f);
        canvas.StrokeSize = 2;
        canvas.DrawLine(area.X, rail, area.Right, rail);
        var height = area.Height * 0.27f;
        var front = 8 + shown * wagon;
        for (var i = 0; i < (int)Math.Ceiling(shown); i++)
        {
            // The engine is on the right, so wagons are coupled on at the left end.
            var x = front - (i + 1) * wagon;
            canvas.FillColor = color;
            canvas.FillRoundedRectangle(x + 1, rail - height - 3, wagon - 2, height, 3);
            if (i < seals)
            {
                canvas.FillColor = Colors.White;
                canvas.FillCircle(x + wagon / 2, rail - height / 2 - 3, Math.Min(wagon, height) * 0.28f);
            }
        }

        canvas.FillColor = color;
        canvas.FillRoundedRectangle(front + 1, rail - height * 1.15f - 3, 34, height * 1.15f, 3, 14, 3, 3);
        canvas.FillColor = TeamColors.Dark;
        canvas.FillRoundedRectangle(front + 19, rail - height - 2, 9, height * 0.45f, 2);
    }
}

/// <summary>The lead changes: the longer train passes the other one on the next track.</summary>
public sealed class OvertakeScene(string leader) : Scene
{
    public override void Draw(ICanvas canvas, RectF area)
    {
        var go = Smooth(Part(0, 0.9f));
        Train(area.Height * 0.2f, TeamColors.Of(Teams.Rival(leader)), 0.62f + 0.1f * go, 4);
        Train(area.Height * 0.36f, TeamColors.Of(leader), 0.42f + 0.52f * go, 6);

        void Train(float rail, Color color, float front, int wagons)
        {
            canvas.StrokeColor = Colors.White.WithAlpha(0.35f);
            canvas.StrokeSize = 4;
            canvas.DrawLine(0, rail, area.Width, rail);
            var x = area.Width * front;
            canvas.FillColor = color;
            canvas.FillRoundedRectangle(x - 64, rail - 50, 64, 44, 5, 24, 5, 5);
            for (var i = 0; i < wagons; i++)
            {
                canvas.FillRoundedRectangle(x - 64 - (i + 1) * 58, rail - 46, 54, 40, 5);
            }

            canvas.FillColor = TeamColors.Dark;
            canvas.FillRoundedRectangle(x - 28, rail - 42, 16, 16, 3);
        }
    }
}
