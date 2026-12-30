using TransitGames.Core.Games;
using System.Globalization;
using TransitGames.Core.Geography;
using TransitGames.Games.StationControl.Challenges;
using TransitGames.Games.StationControl.Maui.Services;
using TransitGames.Games.StationControl.Resources;
using TransitGames.Games.StationControl.Tools;
using TransitGames.UI.Effects;
using TransitGames.UI.Services;

namespace TransitGames.Games.StationControl.Maui.Pages;

/// <summary>
/// The parts of challenges played in the app. Where the app can judge, it reports the result by itself; leaving the page
/// decides nothing.
/// </summary>
public sealed class ToolPage : ContentPage, IQueryAttributable
{
    /// <summary>"Hot seat": playing time.</summary>
    private const int QuizSeconds = 60;

    /// <summary>"Twelve steps": time to memorize.</summary>
    private const int StepsSeconds = 120;

    private static readonly Color[] TicketColors = [Color.FromArgb("#E53935"), Color.FromArgb("#FDD835"), Color.FromArgb("#43A047"), Color.FromArgb("#1E88E5"), Color.FromArgb("#8E24AA"), Color.FromArgb("#6D4C41")];

    private readonly StationControlController _game;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly SoundBox _sounds;
    private readonly VerticalStackLayout _body = new() { Padding = 20, Spacing = 14 };
    private IDispatcherTimer? _timer;
    private EventHandler<GeoPoint>? _moved;
    private Attempt? _attempt;
    private string? _progress;
    private bool _isBuilt;
    private bool _isReported;

    public ToolPage(StationControlController game, IDialogService dialogs, INavigationService navigation, SoundBox sounds)
    {
        (_game, _dialogs, _navigation, _sounds) = (game, dialogs, navigation, sounds);
        Content = new ScrollView { Content = _body };
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (_isBuilt || query["site"] is not int site || _game.Session is not { } session || session.Board.AttemptOf(site, session.LocalTeam) is not { } attempt)
        {
            return;
        }

        _isBuilt = true;
        _attempt = attempt;
        _progress = session.ToolProgress(site);
        var card = session.CardOf(site);
        Title = card.LocalizedTitle;
        _body.Add(Text(card.LocalizedText, 15));
        var random = ToolSeed.For(session.Id, site, session.LocalTeam);
        switch (card.Tool)
        {
            case ChallengeTool.Steps:
                BuildSteps(random, attempt);
                break;
            case ChallengeTool.ThreeStops:
                BuildThreeStops(random);
                break;
            case ChallengeTool.HotCold:
                BuildHotCold(session.SiteOf(site).Target ?? session.SiteOf(site).Location);
                break;
            case ChallengeTool.Code:
                BuildCode(random);
                break;
            case ChallengeTool.Measure:
                BuildMeasure();
                break;
            case ChallengeTool.Quiz:
                BuildQuiz(new StationQuiz(session.Settings.Stations, random), attempt.Level);
                break;
            case ChallengeTool.HeadClock:
                BuildHeadClock(attempt);
                break;
            case ChallengeTool.Words:
                BuildWords(WordList.Create(session.Settings.Stations, random));
                break;
        }
    }

    protected override void OnDisappearing()
    {
        _timer?.Stop();
        if (_moved is not null)
        {
            _game.Moved -= _moved;
        }

        base.OnDisappearing();
    }

    // ---- Tools -----------------------------------------------------------------------------------------------

    /// <summary>The time to memorize runs from the start of the attempt.</summary>
    private void BuildSteps(Random random, Attempt attempt)
    {
        var path = StepsPath.Create(random);
        var drawing = new StepsDrawable(path);
        var view = new GraphicsView { Drawable = drawing, HeightRequest = 400 };
        var status = Text(string.Empty, 18, bold: true);
        var isHidden = _progress is not null;
        var hide = Primary(StationControlStrings.StepsHide, () => isHidden = true);
        var check = Secondary(StationControlStrings.StepsCheck, () =>
        {
            drawing.IsShown = !drawing.IsShown;
            view.Invalidate();
        });
        var judge = Judge();
        (check.IsVisible, judge.IsVisible) = (false, false);
        Add(status, view, hide, check, judge);
        drawing.IsShown = Tick();
        view.Invalidate();
        if (drawing.IsShown)
        {
            Every(TimeSpan.FromSeconds(1), Tick);
        }

        bool Tick()
        {
            var left = isHidden ? 0 : (int)(attempt.BeganAt!.Value.AddSeconds(StepsSeconds) - _game.Now).TotalSeconds;
            status.Text = left > 0 ? string.Format(StationControlStrings.StepsLeftFormat, StationControlTexts.Duration(TimeSpan.FromSeconds(left))) : StationControlStrings.StepsGo;
            if (left > 0)
            {
                return true;
            }

            Save("hidden");
            drawing.IsShown = false;
            view.Invalidate();
            (hide.IsVisible, check.IsVisible, judge.IsVisible) = (false, true, true);
            return false;
        }
    }

    private void BuildThreeStops(Random random)
    {
        var stops = new ThreeStopsGame(random);
        var status = Text(StationControlStrings.StopsChoose, 18, bold: true);
        var row = new Grid { ColumnSpacing = 10, ColumnDefinitions = [new(), new(), new()] };
        var buttons = Enumerable.Range(0, ThreeStopsGame.Stops).Select(i => Secondary("🚏\n" + (char)('A' + i), () => { })).ToList();
        for (var i = 0; i < buttons.Count; i++)
        {
            var stop = i;
            buttons[i].HeightRequest = 110;
            buttons[i].FontSize = 26;
            buttons[i].LineBreakMode = LineBreakMode.WordWrap;
            buttons[i].Clicked += async (_, _) => await ChooseAsync(stop);
            row.Add(buttons[i], i);
        }

        Add(status, row);
        if (int.TryParse(_progress, out var before))
        {
            Uncover(before);
        }

        void Uncover(int stop)
        {
            stops.Choose(stop);
            buttons[stops.Empty!.Value].Text = "✗\n" + (char)('A' + stops.Empty.Value);
            buttons[stops.Empty.Value].IsEnabled = false;
            buttons[stop].BackgroundColor = EffectColors.Mint;
            buttons[stop].TextColor = EffectColors.Ink;
            status.Text = string.Format(StationControlStrings.StopsChangeFormat, (char)('A' + stops.Empty.Value), (char)('A' + stop));
        }

        async Task ChooseAsync(int stop)
        {
            if (stops.Chosen is null)
            {
                Save(stop.ToString(CultureInfo.InvariantCulture));
                Uncover(stop);
                _sounds.Play(GameSound.Tick);
                return;
            }

            await ReportAsync(stops.Decide(stop), stops.Decide(stop) ? StationControlStrings.StopsWon : StationControlStrings.StopsLost);
        }
    }

    private void BuildHotCold(GeoPoint target)
    {
        var search = new HotColdGame(target);
        var status = Text(StationControlStrings.WarmStart, 30, bold: true);
        Add(status, Text(StationControlStrings.WarmHint, 14), Secondary(StationControlStrings.GiveUp, () => _ = GiveUpAsync()));
        _moved = (_, point) => MainThread.BeginInvokeOnMainThread(async () =>
        {
            switch (search.Move(point))
            {
                case Warmth.Found:
                    await ReportAsync(true, StationControlStrings.WarmFound);
                    break;
                case Warmth.Warmer:
                    (status.Text, status.TextColor) = (StationControlStrings.Warmer, Color.FromArgb("#E53935"));
                    _sounds.Play(GameSound.Tick);
                    break;
                case Warmth.Colder:
                    (status.Text, status.TextColor) = (StationControlStrings.Colder, Color.FromArgb("#1E88E5"));
                    _sounds.Play(GameSound.Tick);
                    break;
            }
        });
        _game.Moved += _moved;
        if (_game.LastLocation is { } here)
        {
            _moved(this, here);
        }
    }

    private void BuildCode(Random random)
    {
        var code = new CodeGame(random);
        var chosen = new List<int>();
        var history = new VerticalStackLayout { Spacing = 6 };
        var current = new HorizontalStackLayout { Spacing = 8, HeightRequest = 44, HorizontalOptions = LayoutOptions.Center };
        var left = Text(string.Format(StationControlStrings.CodeLeftFormat, CodeGame.MaxGuesses), 14);
        var palette = new Grid { ColumnSpacing = 6 };
        Button check = null!;
        for (var i = 0; i < CodeGame.Colors; i++)
        {
            var color = i;
            palette.ColumnDefinitions.Add(new());
            var button = new Button { Text = Letter(i), BackgroundColor = TicketColors[i], TextColor = i == 1 ? Colors.Black : Colors.White, FontAttributes = FontAttributes.Bold, FontSize = 18, CornerRadius = 8, Padding = 0, HeightRequest = 52 };
            button.Clicked += (_, _) =>
            {
                if (chosen.Count < CodeGame.Length)
                {
                    chosen.Add(color);
                    ShowCurrent();
                }
            };
            palette.Add(button, i);
        }

        check = Primary(StationControlStrings.CodeCheck, () => _ = CheckAsync());
        var back = Secondary(StationControlStrings.CodeBack, () =>
        {
            if (chosen.Count > 0)
            {
                chosen.RemoveAt(chosen.Count - 1);
                ShowCurrent();
            }
        });
        Add(Text(StationControlStrings.CodeHint, 13), history, current, palette, back, check, left);
        foreach (var earlier in _progress?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [])
        {
            ShowGuess(code.Guess([.. earlier.Select(c => c - '0')]));
        }

        ShowCurrent();

        void ShowCurrent()
        {
            current.Clear();
            for (var i = 0; i < CodeGame.Length; i++)
            {
                current.Add(Ticket(i < chosen.Count ? chosen[i] : null));
            }

            check.IsEnabled = code.IsOver || chosen.Count == CodeGame.Length;
        }

        void ShowGuess(CodeGuess guess)
        {
            var row = new HorizontalStackLayout { Spacing = 8, HorizontalOptions = LayoutOptions.Center };
            foreach (var color in guess.Colors)
            {
                row.Add(Ticket(color));
            }

            row.Add(Text($"● {guess.Exact}   ○ {guess.Misplaced}", 18, bold: true));
            history.Add(row);
            left.Text = string.Format(StationControlStrings.CodeLeftFormat, CodeGame.MaxGuesses - code.Guesses.Count);
        }

        async Task CheckAsync()
        {
            if (!code.IsOver) // over already: the app was closed before the result was reported
            {
                ShowGuess(code.Guess(chosen));
                chosen.Clear();
                ShowCurrent();
                Save(string.Join(' ', code.Guesses.Select(g => string.Concat(g.Colors))));
            }

            if (code.IsOver)
            {
                check.IsEnabled = false;
                await ReportAsync(code.IsSolved, code.IsSolved ? StationControlStrings.CodeSolved : string.Format(StationControlStrings.CodeFailedFormat, string.Join(' ', code.Code.Select(Letter))));
            }
        }

        static string Letter(int color) => ((char)('A' + color)).ToString();

        static View Ticket(int? color) => new Border
        {
            WidthRequest = 46,
            HeightRequest = 38,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 },
            BackgroundColor = color is { } c ? TicketColors[c] : Colors.Transparent,
            Content = color is { } known ? new Label { Text = Letter(known), TextColor = known == 1 ? Colors.Black : Colors.White, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center } : null,
        };
    }

    private void BuildMeasure()
    {
        GeoPoint? first = null, second = null;
        var status = Text(StationControlStrings.MeasureStart, 16, bold: true);
        var guess = new Entry { Keyboard = Keyboard.Numeric, Placeholder = StationControlStrings.MeasurePlaceholder, FontSize = 20 };
        var check = Primary(StationControlStrings.MeasureCheck, () => _ = CheckAsync());
        check.IsEnabled = false;
        Add(status, Secondary(StationControlStrings.MeasureFirst, () => _ = MarkAsync(true)), Secondary(StationControlStrings.MeasureSecond, () => _ = MarkAsync(false)), guess, check);

        async Task MarkAsync(bool isFirst)
        {
            if (await _game.CurrentLocationAsync() is not { } here)
            {
                await _dialogs.AlertAsync(Title, StationControlStrings.NoSignal);
                return;
            }

            first = isFirst ? here : first;
            second = isFirst ? second : here;
            var isFar = first is { } a && second is { } b && a.DistanceTo(b) >= Estimates.MinMeasureMeters;
            status.Text = first is null || second is null ? string.Format(StationControlStrings.MeasureMarkedFormat, isFirst ? "A" : "B")
                : isFar ? StationControlStrings.MeasureReady : string.Format(StationControlStrings.MeasureTooCloseFormat, Estimates.MinMeasureMeters);
            check.IsEnabled = isFar;
        }

        async Task CheckAsync()
        {
            if (first is { } a && second is { } b && double.TryParse(guess.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var meters)
                && await _dialogs.ConfirmAsync(Title, string.Format(StationControlStrings.MeasureConfirmFormat, meters)))
            {
                var real = a.DistanceTo(b);
                await ReportAsync(Estimates.IsMeasureRight(meters, real), string.Format(StationControlStrings.MeasureResultFormat, Math.Round(real)));
            }
        }
    }

    private void BuildQuiz(StationQuiz quiz, int level)
    {
        var (right, wrong, left) = (0, 0, QuizSeconds);
        QuizQuestion? question = null;
        var status = Text(string.Format(StationControlStrings.QuizGoalFormat, level), 18, bold: true);
        var asked = Text(string.Empty, 20, bold: true);
        var answers = new[] { Secondary(string.Empty, () => { }), Secondary(string.Empty, () => { }) };
        var start = Primary(StationControlStrings.QuizStart, () => { });
        for (var i = 0; i < answers.Length; i++)
        {
            var answer = i;
            answers[i].IsVisible = false;
            answers[i].HeightRequest = 70;
            answers[i].Clicked += (_, _) =>
            {
                if (question is null || left <= 0)
                {
                    return;
                }

                (right, wrong) = answer == question.Correct ? (right + 1, wrong) : (right, wrong + 1);
                Next();
            };
        }

        start.Clicked += async (_, _) =>
        {
            if (_progress is not null)
            {
                await ReportAsync(false, StationControlStrings.QuizInterrupted);
                return;
            }

            Save("started");
            start.IsVisible = false;
            answers[0].IsVisible = answers[1].IsVisible = true;
            Next();
            Every(TimeSpan.FromSeconds(1), () =>
            {
                left--;
                ShowStatus();
                if (left > 0)
                {
                    return true;
                }

                var score = right - wrong;
                _ = ReportAsync(score >= level, string.Format(StationControlStrings.QuizResultFormat, right, wrong, score, level));
                return false;
            });
        };
        Add(status, start, asked, answers[0], answers[1]);

        void Next()
        {
            question = quiz.Next();
            asked.Text = question.Text;
            (answers[0].Text, answers[1].Text) = (question.Answers[0], question.Answers[1]);
            ShowStatus();
        }

        void ShowStatus() => status.Text = string.Format(StationControlStrings.QuizStatusFormat, left, right - wrong, level);
    }

    /// <summary>The time runs from the start of the attempt, so locking the phone or restarting the app changes nothing.</summary>
    private void BuildHeadClock(Attempt attempt)
    {
        Add(Text(string.Format(StationControlStrings.HeadClockFormat, StationControlTexts.Minutes(attempt.Level)), 24, bold: true),
            Text(StationControlStrings.HeadClockHint, 14),
            Primary(StationControlStrings.HeadClockStop, () => _ = StopAsync()));

        async Task StopAsync()
        {
            var measured = _game.Now - attempt.BeganAt!.Value;
            if (measured >= TimeSpan.FromSeconds(15)) // not a slip of the finger right after the start
            {
                await ReportAsync(Estimates.IsClockRight(attempt.Level, measured), string.Format(StationControlStrings.HeadClockResultFormat, StationControlTexts.Duration(measured)));
            }
        }
    }

    private void BuildWords(IReadOnlyList<string> names)
    {
        var before = _progress?.Split(' ').Select(int.Parse).ToArray() ?? [0, 0];
        var (index, right) = (Math.Min(before[0], names.Count - 1), before[1]);
        var needed = Math.Min(WordList.Needed, names.Count);
        var status = Text(string.Empty, 14);
        var name = Text(string.Empty, 30, bold: true);
        Add(Text(StationControlStrings.WordsHint, 14), name, Primary(StationControlStrings.WordsRight, () => _ = NextAsync(true)), Secondary(StationControlStrings.WordsWrong, () => _ = NextAsync(false)), status);
        Show();

        async Task NextAsync(bool isRight)
        {
            if (index >= names.Count)
            {
                return;
            }

            right += isRight ? 1 : 0;
            index++;
            Save($"{index} {right}");
            _sounds.Play(isRight ? GameSound.Tick : GameSound.Failure);
            if (right >= needed || right + names.Count - index < needed)
            {
                index = names.Count;
                await ReportAsync(right >= needed, string.Format(StationControlStrings.WordsResultFormat, right));
                return;
            }

            Show();
        }

        void Show()
        {
            name.Text = names[index];
            status.Text = string.Format(StationControlStrings.WordsStatusFormat, index + 1, names.Count, right, needed);
        }
    }

    // ---- Shared ----------------------------------------------------------------------------------------------

    private void Save(string progress)
    {
        if (_attempt is { } attempt)
        {
            _game.Session?.SaveToolProgress(attempt.Site, progress);
        }
    }

    private Grid Judge()
    {
        var row = new Grid { ColumnSpacing = 10, ColumnDefinitions = [new(), new()] };
        row.Add(Secondary(StationControlStrings.CardFailed, () => _ = GiveUpAsync()));
        row.Add(Primary(StationControlStrings.CardDone, () => _ = ReportAsync(true, null)), 1);
        return row;
    }

    private async Task GiveUpAsync()
    {
        if (await _dialogs.ConfirmAsync(Title, StationControlStrings.FailedQuestion))
        {
            await ReportAsync(false, null);
        }
    }

    /// <summary>Tells the result, goes back and only then makes the move, so the map shows its effect.</summary>
    private async Task ReportAsync(bool success, string? message)
    {
        if (_isReported || _attempt is not { } attempt)
        {
            return;
        }

        _isReported = true;
        _timer?.Stop();
        if (message is not null)
        {
            await _dialogs.AlertAsync(Title, message);
        }

        await _navigation.GoBackAsync();
        if (await _game.MakeAsync(s => s.CreateResult(attempt.Site, success, _game.Now)) is not MoveProblem.None and var problem)
        {
            await _dialogs.AlertAsync(StationControlStrings.CannotTitle, StationControlTexts.Problem(problem));
        }
    }

    /// <summary>Calls <paramref name="tick"/> until it returns false or the page closes.</summary>
    private void Every(TimeSpan interval, Func<bool> tick)
    {
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = interval;
        _timer.Tick += (sender, _) =>
        {
            if (!tick())
            {
                ((IDispatcherTimer)sender!).Stop();
            }
        };
        _timer.Start();
    }

    private void Add(params View[] views)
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

    private sealed class StepsDrawable(IReadOnlyList<(int Column, int Row)> path) : IDrawable
    {
        public bool IsShown { get; set; }

        public void Draw(ICanvas canvas, RectF area)
        {
            var size = Math.Min(area.Width / StepsPath.Columns, area.Height / StepsPath.Rows) - 4;
            var left = area.Center.X - (size + 4) * StepsPath.Columns / 2;
            canvas.FontSize = size * 0.4f;
            canvas.FontColor = Colors.White;
            for (var row = 0; row < StepsPath.Rows; row++)
            {
                for (var column = 0; column < StepsPath.Columns; column++)
                {
                    var tile = new RectF(left + column * (size + 4), area.Bottom - (row + 1) * (size + 4), size, size);
                    var step = path.Select((t, i) => (t, i)).Where(x => x.t == (column, row)).Select(x => x.i + 1).FirstOrDefault();
                    canvas.FillColor = IsShown && step > 0 ? EffectColors.Challenge : Colors.Gray.WithAlpha(0.35f);
                    canvas.FillRoundedRectangle(tile, 5);
                    if (IsShown && step > 0)
                    {
                        canvas.DrawString(step.ToString(CultureInfo.CurrentCulture), tile, HorizontalAlignment.Center, VerticalAlignment.Center);
                    }
                }
            }
        }
    }
}
