using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TransitGames.Games.HideAndSeek.Maui.Services;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Resources;
using TransitGames.Geo.Weather;
using TransitGames.UI.Services;

namespace TransitGames.Games.HideAndSeek.Maui.ViewModels;

/// <summary>A category as a line of the timetable.</summary>
public sealed partial class CategoryLine(QuestionCategory category, Color color) : ObservableObject
{
    public QuestionCategory Category => category;

    public Color Color => color;

    /// <summary>Has to fit on a fifth of the screen.</summary>
    public string Name { get; } = category == QuestionCategory.Thermometer ? HideAndSeekStrings.ThermometerShort : HideAndSeekTexts.Category(category);

    /// <summary>Price, or how long the line does not run.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>Shown instead of a price in the expert mode.</summary>
    public string Sign => category switch
    {
        QuestionCategory.Compare => "⚖️",
        QuestionCategory.Radar => "📡",
        QuestionCategory.Thermometer => "🌡️",
        QuestionCategory.Weather => "⛅",
        _ => "📷",
    };

    [ObservableProperty]
    public partial double Opacity { get; set; } = 0.55;
}

/// <summary>A question as a departure; asked ones have left.</summary>
public sealed record DepartureRow(MenuQuestion Question, string Text, string? Rule, string Status, bool IsGone, Color Color)
{
    public bool HasRule => Rule is not null;

    public double Opacity => IsGone ? 0.45 : 1;
}

/// <summary>
/// The seekers' question menu as a timetable: categories are coloured lines, asked questions have "departed", and the
/// line at the top says why nothing can be asked right now.
/// </summary>
public sealed partial class QuestionMenuViewModel : ObservableObject
{
    private const double MinRadius = 10;
    private const double MaxRadius = 500_000;

    private readonly HideAndSeekController _game;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly PageTicker _ticker;
    private QuestionCategory _selected;

    public QuestionMenuViewModel(HideAndSeekController game, IDialogService dialogs, INavigationService navigation)
    {
        _game = game;
        _dialogs = dialogs;
        _navigation = navigation;
        _ticker = new PageTicker(game, UpdateStatus, Refresh);
        var categories = game.Session?.Settings.Menu.Categories.ToHashSet() ?? [];
        Lines = [.. Colors.Where(c => categories.Contains(c.Category)).Select(c => new CategoryLine(c.Category, Color.FromArgb(c.Color)))];
    }

    private static readonly (QuestionCategory Category, string Color)[] Colors =
    [
        (QuestionCategory.Compare, "#3949AB"),
        (QuestionCategory.Radar, "#00897B"),
        (QuestionCategory.Thermometer, "#EF6C00"),
        (QuestionCategory.Weather, "#0277BD"),
        (QuestionCategory.Photo, "#C2185B"),
        (QuestionCategory.Task, "#EF6C00"),
        (QuestionCategory.Precise, "#6D4C41"),
    ];

    /// <summary>The categories of this game; the expert mode has others.</summary>
    public IReadOnlyList<CategoryLine> Lines { get; private set; }

    /// <summary>Expert mode: how many cards a question of this line brings the hider.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReward))]
    public partial string? RewardText { get; set; }

    public bool HasReward => RewardText is not null;

    [ObservableProperty]
    public partial IReadOnlyList<DepartureRow> Departures { get; set; } = [];

    /// <summary>Why nothing of this line can be asked now.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBlock))]
    public partial string? BlockText { get; set; }

    public bool HasBlock => BlockText is not null;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    public void OnAppearing() => _ticker.Start();

    public void OnDisappearing() => _ticker.Stop();

    [RelayCommand]
    private void Select(CategoryLine line)
    {
        _selected = line.Category;
        Refresh();
    }

    private void Refresh()
    {
        if (_game.Session is not { } session)
        {
            return;
        }

        // A radar can be asked again after some disruptions; questions a card took away are open again.
        var asked = session.Questions.Where(q => q.Answer is not { IsWithdrawn: true }).GroupBy(q => q.Spec.QuestionId).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
        var line = Lines.First(l => l.Category == _selected);
        var price = PriceOf(session, _selected);
        RewardText = session.IsExpert ? string.Format(HideAndSeekStrings.MenuRewardFormat, HideAndSeekTexts.Reward(_selected)) : null;
        Departures = [.. session.Settings.Menu.In(_selected).Select(q => asked.TryGetValue(q.Id, out var done)
            ? new DepartureRow(q, HideAndSeekTexts.Question(q, done.Spec), HideAndSeekTexts.Answer(q, done.Answer), done.AskedAt.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture), true, line.Color)
            : new DepartureRow(q, HideAndSeekTexts.Question(q, session.Settings), q.LocalizedRule, session.Thermometer?.QuestionId == q.Id ? HideAndSeekStrings.ThermometerRunning : price, false, line.Color))];
        UpdateStatus();
    }

    private static string PriceOf(HideAndSeekSession session, QuestionCategory category) =>
        session.IsExpert ? string.Empty : HideAndSeekTexts.Coins(session.Settings.Menu.Prices[category]);

    private void UpdateStatus()
    {
        if (_game.Session is not { } session)
        {
            return;
        }

        var now = _game.Now;
        foreach (var line in Lines)
        {
            line.Opacity = line.Category == _selected ? 1 : 0.55;
            line.Status = session.CooldownEndsAt(line.Category, now) is { } until
                ? HideAndSeekTexts.Countdown(until - now)
                : session.IsExpert ? line.Sign : PriceOf(session, line.Category);
        }

        var next = session.Settings.Menu.In(_selected).Select(q => session.CanAsk(q, now)).FirstOrDefault(s => s.Block != AskBlock.AlreadyAsked);
        BlockText = next is null ? HideAndSeekStrings.BlockAllAsked : Describe(next, now);
    }

    private static string? Describe(AskStatus status, DateTimeOffset now)
    {
        var left = status.Until is { } until ? HideAndSeekTexts.Countdown(until - now) : string.Empty;
        return status.Block switch
        {
            AskBlock.None => null,
            AskBlock.NotSeeker => HideAndSeekStrings.BlockNotSeeker,
            AskBlock.WrongPhase => HideAndSeekStrings.BlockWrongPhase,
            AskBlock.AlreadyAsked => HideAndSeekStrings.BlockAlreadyAsked,
            AskBlock.Task => status.Until is null ? HideAndSeekStrings.BlockTask : string.Format(HideAndSeekStrings.BlockTaskRetryFormat, left),
            AskBlock.Search => HideAndSeekStrings.BlockSearch,
            AskBlock.Cursed => string.Format(HideAndSeekStrings.BlockCursedFormat, left),
            _ => string.Format(HideAndSeekStrings.BlockCooldownFormat, left),
        };
    }

    [RelayCommand]
    private async Task AskAsync(DepartureRow row)
    {
        if (IsBusy || _game.Session is not { } session)
        {
            return;
        }

        var question = row.Question;
        if (Describe(session.CanAsk(question, _game.Now), _game.Now) is { } block)
        {
            await _dialogs.AlertAsync(row.Text, block);
            return;
        }

        double? radius = null;
        if (question.Kind == QuestionKind.Radar && session.Settings.RadarRadius(question) is null)
        {
            var text = await _dialogs.PromptAsync(HideAndSeekTexts.Category(question.Category), HideAndSeekStrings.RadarPrompt, keyboard: Keyboard.Numeric);
            if (!double.TryParse(text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var meters) || meters is < MinRadius or > MaxRadius)
            {
                return;
            }

            radius = meters;
        }

        if (question.Kind == QuestionKind.CameCloser && !await IsThermometerReadyAsync(session, question))
        {
            return;
        }

        // Without a position the hider gets no hint and the map learns nothing: worth knowing before it costs something.
        var hasPosition = question.Kind == QuestionKind.Manual || await HasPositionAsync();
        var time = HideAndSeekTexts.Minutes(session.Settings.TimeToAnswer(question));
        var details = string.Join("\n\n", new[]
        {
            question.LocalizedRule,
            hasPosition && question.Kind == QuestionKind.MoreWeather ? await DescribeWeatherAsync(question) : null,
            !hasPosition ? HideAndSeekStrings.AskNoPosition : question.Kind == QuestionKind.Manual ? null : HideAndSeekStrings.AskSendsPosition,
            session.IsExpert
                ? string.Format(HideAndSeekStrings.AskConfirmCardsFormat, HideAndSeekTexts.Reward(question.Category), time)
                : string.Format(HideAndSeekStrings.AskConfirmFormat, row.Status, time),
        }.OfType<string>());
        if (!await _dialogs.ConfirmAsync(HideAndSeekTexts.Question(question, radius ?? HideAndSeekTexts.DistanceOf(question, session.Settings)), details, HideAndSeekStrings.ActionAsk, HideAndSeekStrings.Cancel))
        {
            return;
        }

        IsBusy = true;
        try
        {
            if (!await _game.AskAsync(question, radius))
            {
                await _dialogs.AlertAsync(row.Text, HideAndSeekStrings.AskWithoutData);
            }
        }
        finally
        {
            IsBusy = false;
        }

        await _navigation.GoBackAsync();
    }

    /// <summary>A thermometer is started first; the question follows when the seekers have come far enough.</summary>
    private async Task<bool> IsThermometerReadyAsync(HideAndSeekSession session, MenuQuestion question)
    {
        var distance = HideAndSeekTexts.Distance(session.Settings.ThermometerDistance(question) ?? 0);
        if (session.Thermometer is { } run && run.QuestionId == question.Id)
        {
            var here = await _game.CurrentLocationAsync();
            if (here is not null && session.ThermometerLeft(run, here.Point) <= 0)
            {
                return true;
            }

            await _dialogs.AlertAsync(HideAndSeekTexts.Category(question.Category), here is null
                ? HideAndSeekStrings.NoLocation
                : string.Format(HideAndSeekStrings.ThermometerLeftFormat, HideAndSeekTexts.Distance(session.ThermometerLeft(run, here.Point))));
            return false;
        }

        if (await _dialogs.ConfirmAsync(HideAndSeekTexts.Category(question.Category), string.Format(HideAndSeekStrings.ThermometerStartFormat, distance), HideAndSeekStrings.ThermometerStart, HideAndSeekStrings.Cancel))
        {
            if (await _game.StartThermometerAsync(question))
            {
                await _navigation.GoBackAsync();
            }
            else
            {
                await _dialogs.AlertAsync(HideAndSeekTexts.Category(question.Category), HideAndSeekStrings.NoLocation);
            }
        }

        return false;
    }

    private async Task<bool> HasPositionAsync()
    {
        IsBusy = true;
        try
        {
            return await _game.CurrentLocationAsync() is not null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<string> DescribeWeatherAsync(MenuQuestion question)
    {
        IsBusy = true;
        try
        {
            return await _game.PreviewWeatherAsync(question) is { } weather
                ? string.Format(HideAndSeekStrings.WeatherPreviewFormat, weather.Here, weather.Lowest, weather.Highest, WeatherService.UnitOf(question.Weather), WeatherService.Attribution)
                : HideAndSeekStrings.WeatherMissing;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
