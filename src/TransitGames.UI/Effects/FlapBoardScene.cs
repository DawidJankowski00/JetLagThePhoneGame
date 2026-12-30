using Font = Microsoft.Maui.Graphics.Font;

namespace TransitGames.UI.Effects;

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
