using System.Globalization;
using TransitGames.Core.Geography;
using TransitGames.Core.Sync;
using TransitGames.Games.RegionRally.Challenges;
using TransitGames.Games.RegionRally.Maui.Services;
using TransitGames.Games.RegionRally.Maui.Views;
using TransitGames.Games.RegionRally.Resources;
using TransitGames.Games.RegionRally.Tools;
using TransitGames.Sync;
using TransitGames.UI.Effects;
using TransitGames.UI.Media;
using TransitGames.UI.Services;

namespace TransitGames.Games.RegionRally.Maui.Pages;

/// <summary>
/// The parts of challenges done in the app. Where the app can judge, it reports the result by itself. Everything drawn and
/// every clock belongs to the try, so leaving the page and coming back changes nothing.
/// </summary>
public sealed class RallyToolPage : ContentPage, IQueryAttributable
{
    private readonly RegionRallyController _game;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly SoundBox _sounds;
    private readonly PhotoTaker _photos;
    private readonly GameMedia _media;
    private readonly VerticalStackLayout _body = new() { Padding = 20, Spacing = 14 };
    private readonly List<Action> _everySecond = [];
    private IDispatcherTimer? _timer;
    private RallyChallenge? _challenge;
    private string _key = string.Empty;
    private bool _isReported;

    public RallyToolPage(RegionRallyController game, IDialogService dialogs, INavigationService navigation, SoundBox sounds, PhotoTaker photos, GameMedia media)
    {
        (_game, _dialogs, _navigation, _sounds, _photos, _media) = (game, dialogs, navigation, sounds, photos, media);
        Style = (Style)Application.Current!.Resources["PageBackground"];
        Content = new ScrollView { Content = _body };
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (_challenge is not null || query["challenge"] is not string id || _game.Session is not { } session || session.ChallengeOf(id) is not { } challenge)
        {
            return;
        }

        _challenge = challenge;
        var attempt = session.Board.AttemptOf(session.LocalTeam, id);
        _key = $"{id}#{attempt}";
        Title = challenge.LocalizedTitle;
        _body.Add(Ui.Text(challenge.LocalizedBody, 15));
        if (challenge.LocalizedSafety is { Length: > 0 } safety)
        {
            _body.Add(Ui.Text("⚠️ " + safety, 13, color: EffectColors.Disruption));
        }

        var random = RallyTools.SeedOf(session.Id, session.LocalTeam, id, attempt);
        if (challenge.Tool == RallyTool.SecretPoint && session.ToolProgress(_key) is not null)
        {
            random = Random.Shared; // given up once; the first point must not come again
        }

        switch (challenge.Tool)
        {
            case RallyTool.Checklist:
                BuildChecklist(challenge, random);
                break;
            case RallyTool.Riddle:
                BuildRiddle(random);
                break;
            case RallyTool.Clue:
                BuildClue(random);
                break;
            case RallyTool.SecretNumber:
                BuildNumber(challenge, random);
                break;
            case RallyTool.SecretPoint:
                BuildPoint(challenge, random);
                break;
            case RallyTool.Draw:
                BuildDraw(challenge, random);
                break;
            case RallyTool.AskRivals:
                BuildQuestion(challenge);
                break;
            case RallyTool.Timer:
                BuildTimer(TimeSpan.FromMinutes(challenge.Minutes ?? 10));
                break;
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _timer ??= Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick -= OnTick;
        _timer.Tick += OnTick;
        _timer.Start();
        DeviceDisplay.Current.KeepScreenOn = true;
    }

    protected override void OnDisappearing()
    {
        _timer?.Stop();
        DeviceDisplay.Current.KeepScreenOn = false;
        base.OnDisappearing();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _ = _game.SettleAsync();
        foreach (var run in _everySecond.ToList())
        {
            run();
        }
    }

    // ---- Tools -----------------------------------------------------------------------------------------------

    private void BuildChecklist(RallyChallenge challenge, Random random)
    {
        var (name, entries) = RallyTools.DrawLists(challenge, random).Single();
        var time = TimeSpan.FromMinutes(challenge.Minutes ?? 60);
        var left = Ui.Text(string.Empty, 30, bold: true);
        left.HorizontalTextAlignment = TextAlignment.Center;
        var list = new VerticalStackLayout { Spacing = 2 };
        Button start = null!; // used by the local function below
        start = Ui.Primary(string.Format(RallyStrings.ToolStartFormat, RallyTexts.Length(time)), () =>
        {
            Save($"{_game.Now.ToUnixTimeSeconds()}");
            Show();
            return Task.CompletedTask;
        });
        _body.Add(left);
        _body.Add(start);
        _body.Add(list);
        Show();
        _everySecond.Add(UpdateTime);

        void Show()
        {
            // The list only appears when the time runs.
            var parts = Load();
            start.IsVisible = parts.Length == 0;
            list.Clear();
            if (parts.Length == 0)
            {
                return;
            }

            var done = parts.Skip(1).Select(int.Parse).ToHashSet();
            list.Add(Ui.Text($"{name}: {done.Count} / {challenge.Needed}", 16, bold: true));
            for (var i = 0; i < entries.Count; i++)
            {
                var index = i;
                var box = new CheckBox { IsChecked = done.Contains(i) };
                box.CheckedChanged += (_, e) =>
                {
                    _ = e.Value ? done.Add(index) : done.Remove(index);
                    Save(string.Join(' ', [parts[0], .. done.Select(d => d.ToString(CultureInfo.InvariantCulture))]));
                    Show();
                };
                var row = new Grid { ColumnDefinitions = [new(GridLength.Auto), new()] };
                row.Add(box);
                var label = Ui.Text(entries[i], 16);
                label.VerticalOptions = LayoutOptions.Center;
                row.Add(label, 1);
                list.Add(row);
            }

            if (done.Count >= challenge.Needed)
            {
                list.Add(Ui.Primary(RallyStrings.ActionDone, () => ReportAsync(true, null)));
            }

            UpdateTime();
        }

        void UpdateTime()
        {
            if (Load() is [var from, ..])
            {
                var rest = DateTimeOffset.FromUnixTimeSeconds(long.Parse(from, CultureInfo.InvariantCulture)) + time - _game.Now;
                left.Text = RallyTexts.Duration(rest);
                if (rest <= TimeSpan.Zero)
                {
                    _ = ReportAsync(false, RallyStrings.ToolTimeUp);
                }
            }
        }
    }

    private void BuildRiddle(Random random)
    {
        var riddle = RallyTools.DrawRiddle(random);
        Button show = null!; // used by the local function below
        show = Ui.Primary(RallyStrings.RiddleOpen, () =>
        {
            Save("open");
            Show();
            return Task.CompletedTask;
        });
        _body.Add(show);
        if (Load().Length > 0)
        {
            Show();
        }

        void Show()
        {
            show.IsVisible = false;
            _body.Add(Ui.Text(riddle.Question, 20, bold: true));
            for (var i = 0; i < riddle.Answers.Count; i++)
            {
                var index = i;
                _body.Add(Ui.Secondary(riddle.Answers[i], async () =>
                {
                    if (await _dialogs.ConfirmAsync(Title, string.Format(RallyStrings.RiddleConfirmFormat, riddle.Answers[index])))
                    {
                        await ReportAsync(index == riddle.Right, index == riddle.Right ? RallyStrings.RiddleRight : string.Format(RallyStrings.RiddleWrongFormat, riddle.Answers[riddle.Right]));
                    }
                }));
            }
        }
    }

    private void BuildClue(Random random)
    {
        var (clue, thing) = RallyTools.DrawClue(random);
        _body.Add(Ui.Text(clue, 20, bold: true));
        Button reveal = null!; // used by the local function below
        reveal = Ui.Primary(RallyStrings.ClueReveal, async () =>
        {
            if (await _dialogs.ConfirmAsync(Title, RallyStrings.ClueQuestion))
            {
                Save($"{_game.Now.ToUnixTimeSeconds()}");
                Show();
            }
        });
        _body.Add(reveal);
        if (Load().Length > 0)
        {
            Show();
        }

        void Show()
        {
            reveal.IsVisible = false;
            _body.Add(Ui.Text(thing, 26, bold: true));
            AddCountdown(TimeSpan.FromMinutes(1));
            _body.Add(Ui.Primary(RallyStrings.ClueTouched, () => ReportAsync(true, null)));
        }
    }

    /// <summary>
    /// Either a time after which a hidden player should be found, or a count the other one has to name.
    /// </summary>
    private void BuildNumber(RallyChallenge challenge, Random random)
    {
        var number = RallyTools.DrawNumber(challenge, random);
        var isTime = challenge.Minutes is not null;
        var shown = Ui.Text("•••", 34, bold: true);
        shown.HorizontalTextAlignment = TextAlignment.Center;
        _body.Add(Ui.Text(isTime ? RallyStrings.NumberHiderHint : RallyStrings.NumberHelperHint, 14));
        _body.Add(shown);
        _body.Add(Ui.Secondary(RallyStrings.NumberShow, async () =>
        {
            shown.Text = isTime ? string.Format(RallyStrings.MinutesFormat, number) : number.ToString(CultureInfo.CurrentCulture);
            await Task.Delay(TimeSpan.FromSeconds(4));
            shown.Text = "•••";
        }));
        if (!isTime)
        {
            _body.Add(Ui.Primary(RallyStrings.NumberGuess, async () =>
            {
                if (int.TryParse(await _dialogs.PromptAsync(Title, RallyStrings.NumberGuessPrompt, keyboard: Keyboard.Numeric), out var guess))
                {
                    await ReportAsync(guess == number, string.Format(RallyStrings.NumberWasFormat, number));
                }
            }));
            return;
        }

        var found = Ui.Primary(RallyStrings.NumberFound, async () =>
        {
            var took = _game.Now - DateTimeOffset.FromUnixTimeSeconds(long.Parse(Load()[0], CultureInfo.InvariantCulture));
            await ReportAsync((took - TimeSpan.FromMinutes(number)).Duration() <= TimeSpan.FromMinutes(challenge.Minutes!.Value), string.Format(RallyStrings.NumberTookFormat, number, RallyTexts.Duration(took)));
        });
        Button start = null!; // used by the local function below
        start = Ui.Primary(RallyStrings.NumberHidden, () =>
        {
            Save($"{_game.Now.ToUnixTimeSeconds()}");
            Update();
            return Task.CompletedTask;
        });
        _body.Add(start);
        _body.Add(found);
        _body.Add(Ui.Text(RallyStrings.NumberNoClock, 12));
        Update();

        void Update() => (start.IsVisible, found.IsVisible) = (Load().Length == 0, Load().Length > 0);
    }

    private void BuildPoint(RallyChallenge challenge, Random random)
    {
        Button start = null!; // used by the local function below
        start = Ui.Primary(string.Format(RallyStrings.ToolStartFormat, RallyTexts.Length(TimeSpan.FromMinutes(challenge.Minutes ?? 10))), async () =>
        {
            if (await _game.CurrentLocationAsync() is not { } here)
            {
                await _dialogs.AlertAsync(Title, RallyStrings.NoSignal);
                return;
            }

            var point = RallyTools.DrawPoint(here, random);
            Save(string.Create(CultureInfo.InvariantCulture, $"{_game.Now.ToUnixTimeSeconds()} {point.Latitude:F6} {point.Longitude:F6} {here.DistanceTo(point):F0} {RallyTools.Bearing(here, point):F0}"));
            Show();
        });
        _body.Add(start);
        if (Load().Length > 0)
        {
            Show();
        }

        void Show()
        {
            start.IsVisible = false;
            var parts = Load().Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            var point = new GeoPoint(parts[1], parts[2]);
            var arrow = new Label { Text = "⬆", FontSize = 90, HorizontalOptions = LayoutOptions.Center, Rotation = parts[4] };
            _body.Add(arrow);
            var where = Ui.Text(string.Format(RallyStrings.PointWhereFormat, RallyTexts.Distance(parts[3]), Compass(parts[4])), 18, bold: true);
            where.HorizontalTextAlignment = TextAlignment.Center;
            _body.Add(where);
            _body.Add(Ui.Text(RallyStrings.PointHint, 13));
            AddCountdown(TimeSpan.FromMinutes(challenge.Minutes ?? 10));
            _body.Add(Ui.Primary(RallyStrings.PointHere, async () =>
            {
                // One guess: otherwise the button would lead there step by step.
                if (_game.LastLocation is not { } here)
                {
                    await _dialogs.AlertAsync(Title, RallyStrings.NoSignal);
                }
                else if (await _dialogs.ConfirmAsync(Title, RallyStrings.PointQuestion))
                {
                    var away = here.DistanceTo(point);
                    await ReportAsync(away <= RallyTools.PointMeters, string.Format(RallyStrings.PointAwayFormat, RallyTexts.Distance(away)));
                }
            }));
            _body.Add(Ui.Secondary(RallyStrings.PointBlocked, async () =>
            {
                // Behind a fence or on the tracks: another point, with the time from the beginning.
                if (await _dialogs.ConfirmAsync(Title, RallyStrings.PointBlockedQuestion))
                {
                    Save(string.Empty);
                    await _navigation.GoBackAsync();
                }
            }));
        }

        static string Compass(double degrees) => RallyStrings.CompassNames.Split(' ')[(int)Math.Round(degrees / 45) % 8];
    }

    private void BuildDraw(RallyChallenge challenge, Random random)
    {
        foreach (var (name, entries) in RallyTools.DrawLists(challenge, random))
        {
            _body.Add(Ui.Card(new VerticalStackLayout { Children = { Ui.Text(name, 13), Ui.Text(string.Join("\n", entries), 24, bold: true) } }));
        }

        _body.Add(Ui.Text(RallyStrings.DrawnHint, 13));
    }

    private void BuildQuestion(RallyChallenge challenge)
    {
        if (_game.Session is { } running && RegionRallyController.OpenQuestion(running) is { } sent && sent.ChallengeId == challenge.Id)
        {
            _body.Add(Ui.Text(string.Format(RallyStrings.QuestionSentFormat, RallyTexts.LocalTime(sent.At + RegionRallyController.QuestionTime)), 16, bold: true));
            return;
        }

        _body.Add(Ui.Primary(RallyStrings.QuestionPhoto, async () =>
        {
            var options = new List<string>();
            var right = 0;
            if (challenge.Needed == 1)
            {
                for (var i = 0; i < 4; i++)
                {
                    var name = await _dialogs.PromptAsync(Title, i == 0 ? RallyStrings.QuestionRightName : string.Format(RallyStrings.QuestionOtherNameFormat, i));
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        return;
                    }

                    options.Add(name.Trim());
                }

                var first = options[0];
                options = [.. options.OrderBy(_ => Random.Shared.Next())];
                right = options.IndexOf(first);
            }
            else
            {
                options = [.. RallyStrings.Quarters.Split('|')];
            }

            try
            {
                if (await _photos.TakeAsync() is not { } data)
                {
                    return;
                }

                if (challenge.Needed != 1)
                {
                    if (await _dialogs.ChooseAsync(RallyStrings.QuestionWhere, options) is not { } chosen)
                    {
                        return;
                    }

                    right = options.IndexOf(chosen);
                }

                var photo = await _media.SendAsync(data, OnlineMedia.Jpeg);
                if (_game.Session is { } session)
                {
                    await _game.AskAsync(new RallyQuestion(Guid.NewGuid(), session.LocalTeam, challenge.Id, _game.Now, photo, options, right));
                    await _dialogs.AlertAsync(Title, RallyStrings.QuestionSent);
                    await _navigation.GoBackAsync();
                }
            }
            catch (Exception ex) when (ex is PermissionException or OnlineException or FeatureNotSupportedException)
            {
                await _dialogs.AlertAsync(RallyStrings.CannotTitle, ex is PermissionException ? RallyStrings.PhotoNoPermission : RallyStrings.PhotoNotSent);
            }
        }));
    }

    private void BuildTimer(TimeSpan time)
    {
        Button start = null!; // used by the local function below
        start = Ui.Primary(string.Format(RallyStrings.ToolStartFormat, RallyTexts.Length(time)), () =>
        {
            Save($"{_game.Now.ToUnixTimeSeconds()}");
            Show();
            return Task.CompletedTask;
        });
        _body.Add(start);
        if (Load().Length > 0)
        {
            Show();
        }

        void Show()
        {
            start.IsVisible = false;
            AddCountdown(time, fails: false);
            _body.Add(Ui.Text(RallyStrings.TimerHint, 13));
        }
    }

    // ---- Shared ----------------------------------------------------------------------------------------------

    /// <summary>Runs from the time saved first; at the end it fails the try or only rings.</summary>
    private void AddCountdown(TimeSpan time, bool fails = true)
    {
        var ends = DateTimeOffset.FromUnixTimeSeconds(long.Parse(Load()[0], CultureInfo.InvariantCulture)) + time;
        var text = Ui.Text(string.Empty, 44, bold: true);
        text.HorizontalTextAlignment = TextAlignment.Center;
        _body.Add(text);
        var hasRung = _game.Now >= ends;
        Update();
        _everySecond.Add(Update);

        void Update()
        {
            text.Text = RallyTexts.Duration(ends - _game.Now);
            if (_game.Now < ends)
            {
                return;
            }

            if (fails)
            {
                _ = ReportAsync(false, RallyStrings.ToolTimeUp);
            }
            else if (!hasRung)
            {
                hasRung = true;
                _sounds.Play(GameSound.Success);
            }
        }
    }

    private string[] Load() => _game.Session?.ToolProgress(_key)?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];

    private void Save(string progress) => _game.Session?.SaveToolProgress(_key, progress);

    /// <summary>Tells the result, goes back to the map and only then makes the move, so the map shows its effect.</summary>
    private async Task ReportAsync(bool success, string? message)
    {
        if (_isReported || _challenge is not { } challenge)
        {
            return;
        }

        _isReported = true;
        _timer?.Stop();
        if (message is not null)
        {
            await _dialogs.AlertAsync(Title, message);
        }

        await _navigation.GoToAsync("../..");
        if (await _game.MakeAsync((s, at) => s.CreateResult(challenge.Id, success, at)) is not MoveProblem.None and var problem)
        {
            await _dialogs.AlertAsync(RallyStrings.CannotTitle, RallyTexts.Problem(problem));
        }
    }
}
