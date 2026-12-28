using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TransitGames.Games.HideAndSeek.Maui.Services;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Resources;
using TransitGames.UI.Services;

namespace TransitGames.Games.HideAndSeek.Maui.ViewModels;

/// <summary>A category as a line of the timetable.</summary>
public sealed partial class CategoryLine(QuestionCategory category, Color color) : ObservableObject
{
    public QuestionCategory Category => category;

    public Color Color => color;

    public string Name { get; } = HideAndSeekTexts.Category(category);

    /// <summary>Price, or how long the line does not run.</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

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
    }

    public IReadOnlyList<CategoryLine> Lines { get; } =
    [
        new(QuestionCategory.Compare, Color.FromArgb("#3949AB")),
        new(QuestionCategory.Radar, Color.FromArgb("#00897B")),
        new(QuestionCategory.Photo, Color.FromArgb("#C2185B")),
        new(QuestionCategory.Task, Color.FromArgb("#EF6C00")),
        new(QuestionCategory.Precise, Color.FromArgb("#6D4C41")),
    ];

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

        var asked = session.Questions.ToDictionary(q => q.Spec.QuestionId, StringComparer.Ordinal);
        var line = Lines.First(l => l.Category == _selected);
        var price = HideAndSeekTexts.Coins(session.Settings.Menu.Prices[_selected]);
        Departures = [.. session.Settings.Menu.In(_selected).Select(q => asked.TryGetValue(q.Id, out var done)
            ? new DepartureRow(q, HideAndSeekTexts.Question(q, done.Spec), HideAndSeekTexts.Answer(q, done.Answer), done.AskedAt.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture), true, line.Color)
            : new DepartureRow(q, HideAndSeekTexts.Question(q, session.Settings.RadarRadius(q)), q.LocalizedRule, price, false, line.Color))];
        UpdateStatus();
    }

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
                : HideAndSeekTexts.Coins(session.Settings.Menu.Prices[line.Category]);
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

        var details = string.Join("\n\n", new[]
        {
            question.LocalizedRule,
            question.Kind == QuestionKind.Manual ? null : HideAndSeekStrings.AskSendsPosition,
            string.Format(HideAndSeekStrings.AskConfirmFormat, row.Status, HideAndSeekTexts.Minutes(session.Settings.TimeToAnswer(question))),
        }.OfType<string>());
        if (!await _dialogs.ConfirmAsync(HideAndSeekTexts.Question(question, radius ?? session.Settings.RadarRadius(question)), details, HideAndSeekStrings.ActionAsk, HideAndSeekStrings.Cancel))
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
}
