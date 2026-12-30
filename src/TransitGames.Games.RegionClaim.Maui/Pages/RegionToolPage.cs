using System.Globalization;
using TransitGames.Core.Games;
using TransitGames.Core.Geography;
using TransitGames.Games.RegionClaim.Challenges;
using TransitGames.Games.RegionClaim.Maui.Services;
using TransitGames.Games.RegionClaim.Resources;
using TransitGames.Games.RegionClaim.Tools;
using TransitGames.UI.Effects;
using TransitGames.UI.Services;

namespace TransitGames.Games.RegionClaim.Maui.Pages;

/// <summary>
/// The parts of challenges done in the app. Where the app can judge, it reports the result by itself; leaving the page
/// decides nothing.
/// </summary>
public sealed class RegionToolPage : ContentPage, IQueryAttributable
{
    private readonly RegionClaimController _game;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly SoundBox _sounds;
    private readonly VerticalStackLayout _body = new() { Padding = 20, Spacing = 14 };
    private EventHandler<GeoPoint>? _moved;
    private string? _regionId;
    private bool _isReported;

    public RegionToolPage(RegionClaimController game, IDialogService dialogs, INavigationService navigation, SoundBox sounds)
    {
        (_game, _dialogs, _navigation, _sounds) = (game, dialogs, navigation, sounds);
        Content = new ScrollView { Content = _body };
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (_regionId is not null || query["region"] is not string id || _game.Session is not { } session || session.Board.AttemptOf(id, session.LocalTeam) is not { } attempt)
        {
            return;
        }

        _regionId = id;
        var card = session.CardOf(id);
        Title = card.LocalizedTitle;
        _body.Add(Text(card.LocalizedBody, 15));
        var random = ToolSeed.For(session.Id, RegionToolRules.SeedOf(session.Settings, id), session.LocalTeam);
        switch (card.Tool)
        {
            case RegionTool.Draw:
                BuildDraw(card, random);
                break;
            case RegionTool.Hundred:
                BuildHundred(random, session.ToolProgress(id));
                break;
            case RegionTool.NoClock:
                BuildNoClock();
                break;
            case RegionTool.Points:
                BuildPoints(session, id);
                break;
            case RegionTool.Border:
                BuildBorder(session, id);
                break;
        }
    }

    protected override void OnDisappearing()
    {
        if (_moved is not null)
        {
            _game.Moved -= _moved;
        }

        base.OnDisappearing();
    }

    private void BuildDraw(RegionChallenge card, Random random)
    {
        foreach (var (name, entries) in RegionToolRules.Draw(card, random))
        {
            _body.Add(new Border
            {
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
                BackgroundColor = EffectColors.Paper,
                Padding = new Thickness(16, 10),
                Content = new VerticalStackLayout
                {
                    Children =
                    {
                        new Label { Text = name, FontSize = 13, TextColor = EffectColors.Challenge, FontAttributes = FontAttributes.Bold },
                        new Label { Text = string.Join("\n", entries), FontSize = 20, TextColor = EffectColors.Ink, FontAttributes = FontAttributes.Bold },
                    },
                },
            });
        }

        _body.Add(Text(RegionClaimStrings.DrawHint, 13));
    }

    private void BuildHundred(Random random, string? saved)
    {
        var hundred = new HundredGame(random);
        if (saved is not null)
        {
            hundred.Load(saved);
        }

        var total = Text(string.Empty, 34, bold: true);
        var parts = Text(string.Empty, 14);
        var sum = Text(string.Empty, 28, bold: true);
        var answer = new Entry { Keyboard = Keyboard.Numeric, FontSize = 22, Placeholder = "=", HorizontalTextAlignment = TextAlignment.Center };
        var squats = new Grid { ColumnSpacing = 8, ColumnDefinitions = [new(), new(), new()] };
        squats.Add(Secondary("🏋️ +1", () => Add(1)));
        squats.Add(Secondary("+5", () => Add(5)), 1);
        squats.Add(Secondary("+10", () => Add(10)), 2);
        Put(total, parts, squats,
            Secondary(string.Format(RegionClaimStrings.HundredTwisterFormat, HundredGame.TwisterPoints), () =>
            {
                hundred.AddTwister();
                Show();
            }),
            sum, answer, Primary(RegionClaimStrings.HundredCheck, () =>
            {
                if (int.TryParse(answer.Text, NumberStyles.AllowLeadingSign, CultureInfo.CurrentCulture, out var result))
                {
                    _sounds.Play(hundred.Answer(result) ? GameSound.Tick : GameSound.Failure);
                    answer.Text = string.Empty;
                    Show();
                }
            }));
        Show();

        void Add(int count)
        {
            hundred.AddSquats(count);
            Show();
        }

        void Show()
        {
            total.Text = $"{hundred.Total} / {HundredGame.Goal}";
            parts.Text = string.Format(RegionClaimStrings.HundredPartsFormat, hundred.Squats, hundred.Sums, hundred.Twisters, HundredGame.LeastOfEach);
            sum.Text = hundred.Sum.Text;
            Save(hundred.Save());
            if (hundred.IsDone)
            {
                _ = ReportAsync(true, RegionClaimStrings.HundredDone);
            }
        }
    }

    /// <summary>The page covers the header with its clock; the status bar is up to the players.</summary>
    private void BuildNoClock()
    {
        var guess = new TimePicker { Format = "HH:mm", FontSize = 30, Time = new TimeSpan(12, 0, 0), HorizontalOptions = LayoutOptions.Center };
        Put(Text(RegionClaimStrings.NoClockHint, 14), guess, Primary(RegionClaimStrings.NoClockCheck, () => _ = CheckAsync()));

        async Task CheckAsync()
        {
            if (guess.Time is { } time && await _dialogs.ConfirmAsync(Title, string.Format(RegionClaimStrings.NoClockConfirmFormat, time.ToString(@"hh\:mm", CultureInfo.InvariantCulture))))
            {
                var real = _game.Now.ToLocalTime();
                await ReportAsync(RegionToolRules.IsTimeRight(time, real.TimeOfDay), string.Format(RegionClaimStrings.NoClockResultFormat, real.ToString("HH:mm", CultureInfo.InvariantCulture)));
            }
        }
    }

    private void BuildPoints(RegionClaimSession session, string id)
    {
        var points = session.Settings.AssignmentOf(id).Points ?? [];
        var reached = (session.ToolProgress(id) ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToHashSet();
        var labels = points.Select(_ => Text(string.Empty, 18, bold: true)).ToList();
        _body.Add(Text(string.Format(RegionClaimStrings.PointsHintFormat, RegionToolRules.PointMeters), 13));
        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            _body.Add(labels[i]);
            _body.Add(Secondary(string.Format(RegionClaimStrings.PointsMapFormat, point.Name), () => _ = ShowOnMapAsync(point)));
        }

        Follow(here =>
        {
            for (var i = 0; i < points.Count; i++)
            {
                var meters = here?.DistanceTo(points[i].Location);
                if (meters <= RegionToolRules.PointMeters && reached.Add(i))
                {
                    _sounds.Play(GameSound.Tick);
                    Save(string.Join(' ', reached));
                }

                labels[i].Text = (reached.Contains(i) ? "✓ " : "📍 ") + points[i].Name + (meters is { } m ? " · " + RegionClaimTexts.Distance(m) : string.Empty);
            }

            if (points.Count > 0 && reached.Count == points.Count)
            {
                _ = ReportAsync(true, RegionClaimStrings.PointsDone);
            }
        });

        // Opens the maps app of the phone; the point is part of the game, not the player's position.
        async Task ShowOnMapAsync(NamedPoint point)
        {
            try
            {
                await Microsoft.Maui.ApplicationModel.Map.Default.OpenAsync(point.Location.Latitude, point.Location.Longitude, new MapLaunchOptions { Name = point.Name });
            }
            catch (Exception ex) when (ex is FeatureNotSupportedException or InvalidOperationException)
            {
                await _dialogs.AlertAsync(point.Name, point.Location.ToString());
            }
        }
    }

    private void BuildBorder(RegionClaimSession session, string id)
    {
        var status = Text(string.Empty, 20, bold: true);
        Geo.Regions.Region? across = null;
        var stand = Primary(RegionClaimStrings.BorderStand, () =>
        {
            if (across is { } other)
            {
                _ = ReportAsync(true, string.Format(RegionClaimStrings.BorderDoneFormat, session.NameOf(id), other.Name));
            }
        });
        stand.IsEnabled = false;
        Put(status, stand, Text(RegionClaimStrings.BorderHint, 13));
        Follow(here =>
        {
            across = here is { } point ? RegionToolRules.AcrossBorder(session.Settings.Map, id, point) : null;
            stand.IsEnabled = across is not null;
            status.Text = here is not { } at ? RegionClaimStrings.NoSignal
                : across is not null ? string.Format(RegionClaimStrings.BorderHereFormat, across.Name)
                : string.Format(RegionClaimStrings.BorderFarFormat, RegionClaimTexts.Distance(session.Settings.Map.DistanceToBorder(id, at)));
        });
    }

    // ---- Shared ----------------------------------------------------------------------------------------------

    private void Follow(Action<GeoPoint?> show)
    {
        _moved = (_, point) => MainThread.BeginInvokeOnMainThread(() => show(point));
        _game.Moved += _moved;
        show(_game.LastLocation);
    }

    private void Save(string progress)
    {
        if (_regionId is { } id && _game.Session is { } session && session.ToolProgress(id) != progress)
        {
            session.SaveToolProgress(id, progress);
        }
    }

    /// <summary>Tells the result, goes back and only then makes the move, so the map shows its effect.</summary>
    private async Task ReportAsync(bool success, string message)
    {
        if (_isReported || _regionId is not { } id)
        {
            return;
        }

        _isReported = true;
        await _dialogs.AlertAsync(Title, message);
        await _navigation.GoBackAsync();
        if (await _game.MakeAsync(s => s.CreateResult(id, success, _game.Now)) is not MoveProblem.None and var problem)
        {
            await _dialogs.AlertAsync(RegionClaimStrings.CannotTitle, RegionClaimTexts.Problem(problem));
        }
    }

    private void Put(params View[] views)
    {
        foreach (var view in views)
        {
            _body.Add(view);
        }
    }

    private static Label Text(string text, double size, bool bold = false) => new()
    {
        Text = text,
        FontSize = size,
        FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
        HorizontalTextAlignment = bold ? TextAlignment.Center : TextAlignment.Start,
    };

    private static Button Primary(string text, Action run) => Styled("BigButton", text, run);

    private static Button Secondary(string text, Action run) => Styled("BigSecondaryButton", text, run);

    private static Button Styled(string style, string text, Action run)
    {
        var button = new Button { Text = text, Style = (Style)Application.Current!.Resources[style] };
        button.Clicked += (_, _) => run();
        return button;
    }
}
