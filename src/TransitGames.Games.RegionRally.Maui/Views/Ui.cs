using TransitGames.UI.Effects;

namespace TransitGames.Games.RegionRally.Maui.Views;

/// <summary>Building blocks of the pages made in code.</summary>
internal static class Ui
{
    public static readonly Color Board = Color.FromArgb("#FF1B2524");

    public static Label Text(string text, double size, bool bold = false, Color? color = null)
    {
        var label = new Label { Text = text, FontSize = size, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None };
        if (color is not null)
        {
            label.TextColor = color;
        }

        return label;
    }

    public static Button Primary(string text, Func<Task> run, bool enabled = true) => Button("BigButton", text, run, enabled);

    public static Button Secondary(string text, Func<Task> run, bool enabled = true) => Button("BigSecondaryButton", text, run, enabled);

    public static Border Card(View content, Color? background = null)
    {
        var card = new Border { Style = Resource("Card"), Padding = new Thickness(14, 10), Content = content };
        if (background is not null)
        {
            card.BackgroundColor = background;
        }

        return card;
    }

    /// <summary>Two buttons side by side.</summary>
    public static Grid Pair(View left, View right)
    {
        var grid = new Grid { ColumnDefinitions = [new(), new()], ColumnSpacing = 8 };
        grid.Add(left);
        grid.Add(right, 1);
        return grid;
    }

    /// <summary>A card of the game as a luggage tag: coloured band with the name, then what it does.</summary>
    public static Border Tag(RallyCard? card, RegionRallySettings settings, string unknown, params View[] buttons)
    {
        var color = ColorOf(card);
        var body = new VerticalStackLayout { Padding = new Thickness(14, 8, 14, 12), Spacing = 8 };
        if (card is not null)
        {
            body.Add(Text(RallyTexts.CardText(card, settings), 14, color: EffectColors.Ink));
        }

        foreach (var button in buttons)
        {
            body.Add(button);
        }

        return new Border
        {
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
            BackgroundColor = EffectColors.Paper,
            Content = new VerticalStackLayout
            {
                new Grid
                {
                    BackgroundColor = color,
                    Padding = new Thickness(14, 8),
                    Children = { Text(card is null ? unknown : $"{RallyTexts.CardIcon(card)} {RallyTexts.CardName(card, settings)}", 17, bold: true, color: Colors.White) },
                },
                body,
            },
        };
    }

    public static Color ColorOf(RallyCard? card) => card switch
    {
        null => Colors.Gray,
        { IsDisruption: true } => EffectColors.Disruption,
        { Kind: CardKind.Express or CardKind.ExpressFrom } => Color.FromArgb("#FF3F6FB5"),
        { Kind: CardKind.Pass } => EffectColors.Challenge,
        _ => Color.FromArgb("#FF7A5AA6"),
    };

    private static Button Button(string style, string text, Func<Task> run, bool enabled)
    {
        var button = new Button { Text = text, Style = Resource(style), FontSize = 15, MinimumHeightRequest = 44, IsEnabled = enabled };
        button.Clicked += async (_, _) =>
        {
            // A second tap while the first is still working would do it twice.
            button.IsEnabled = false;
            try
            {
                await run();
            }
            finally
            {
                button.IsEnabled = enabled;
            }
        };
        return button;
    }

    private static Style Resource(string key) => (Style)Application.Current!.Resources[key];
}
