using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Plugin.Maui.Audio;
using TransitGames.Core.Sync;
using TransitGames.Games.HideAndSeek.Cards;
using TransitGames.Games.HideAndSeek.Maui.Effects;
using TransitGames.Games.HideAndSeek.Maui.Media;
using TransitGames.Games.HideAndSeek.Maui.Services;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Resources;
using TransitGames.Sync;
using TransitGames.UI.Media;
using TransitGames.UI.Services;

namespace TransitGames.Games.HideAndSeek.Maui.ViewModels;

/// <summary>One possible answer; the one that fits the phone's position is marked.</summary>
public sealed record AnswerOption(int Index, string Text, bool IsSuggested)
{
    public string Label => IsSuggested ? $"{Text}  📍" : Text;
}

/// <summary>
/// The hider answers the most urgent open question: with a choice, a text, a photo, a recording or a recorded walk. Photos
/// and sounds are sent only after a look at (or listen to) them; the time that counts is when they were made.
/// </summary>
public sealed partial class AnswerViewModel : ObservableObject
{
    private readonly HideAndSeekController _game;
    private readonly GameMedia _media;
    private readonly PhotoTaker _photos;
    private readonly SoundRecorder _sounds;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly ILogger<AnswerViewModel> _logger;
    private readonly PageTicker _ticker;
    private AskedQuestion? _asked;
    private DateTimeOffset? _recordingSince;
    private DateTimeOffset _madeAt;
    private byte[]? _file;
    private bool _isStopping;

    public AnswerViewModel(
        HideAndSeekController game,
        GameMedia media,
        PhotoTaker photos,
        SoundRecorder sounds,
        IDialogService dialogs,
        INavigationService navigation,
        ILogger<AnswerViewModel> logger)
    {
        _game = game;
        _media = media;
        _photos = photos;
        _sounds = sounds;
        _dialogs = dialogs;
        _navigation = navigation;
        _logger = logger;
        _ticker = new PageTicker(game, OnSecond, () => _ = LoadAsync());
    }

    [ObservableProperty]
    public partial string CategoryText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string QuestionText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRule))]
    public partial string? RuleText { get; set; }

    public bool HasRule => RuleText is not null;

    /// <summary>Expert mode: where a photo from a random place is taken.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSpot))]
    public partial string? SpotText { get; set; }

    public bool HasSpot => SpotText is not null;

    /// <summary>Expert mode: cards of the hand that can be played instead of an answer.</summary>
    [ObservableProperty]
    public partial bool CanUseRefusal { get; set; }

    [ObservableProperty]
    public partial bool CanUseSwap { get; set; }

    [ObservableProperty]
    public partial string TimeText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHint))]
    public partial string? HintText { get; set; }

    public bool HasHint => HintText is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChoice), nameof(IsText), nameof(IsPhoto), nameof(IsSound), nameof(IsTrace), nameof(CanSend))]
    public partial AnswerInput? Input { get; set; }

    public bool IsChoice => Input == AnswerInput.Choice;
    public bool IsText => Input == AnswerInput.Text;
    public bool IsPhoto => Input == AnswerInput.Photo;
    public bool IsSound => Input == AnswerInput.Sound;
    public bool IsTrace => Input == AnswerInput.Trace;

    [ObservableProperty]
    public partial IReadOnlyList<AnswerOption> Options { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSend))]
    public partial string AnswerText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ImageSource? Photo { get; set; }

    [ObservableProperty]
    public partial string RecordText { get; set; } = HideAndSeekStrings.SoundRecord;

    [ObservableProperty]
    public partial string TraceText { get; set; } = HideAndSeekStrings.TraceStart;

    [ObservableProperty]
    public partial string? TraceLength { get; set; }

    [ObservableProperty]
    public partial TraceDrawing? TraceShape { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSend))]
    public partial bool HasFile { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSend))]
    public partial IReadOnlyList<double> Trace { get; set; } = [];

    /// <summary>"I cannot do it" is offered for everything that takes going somewhere.</summary>
    [ObservableProperty]
    public partial bool CanRefuse { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSend), nameof(IsIdle))]
    public partial bool IsBusy { get; set; }

    public bool IsIdle => !IsBusy;

    public bool CanSend => !IsBusy && Input switch
    {
        AnswerInput.Text => !string.IsNullOrWhiteSpace(AnswerText),
        AnswerInput.Photo or AnswerInput.Sound => HasFile,
        AnswerInput.Trace => Trace.Count >= 4,
        _ => false,
    };

    public void OnAppearing() => _ticker.Start();

    public async void OnDisappearing()
    {
        _ticker.Stop();
        try
        {
            _sounds.StopPlaying();
            if (_sounds.IsRecording)
            {
                await _sounds.StopAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogInformation(ex, "Stopping the microphone failed");
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            if (IsBusy || _game.Session is not { } session)
            {
                return;
            }

            // The screen stays with the question it shows (a photo may already be taken), then goes on with the most urgent.
            var current = session.Questions.FirstOrDefault(q => q.Id == _asked?.Id && session.CanAnswer(q));
            if ((current ?? session.MostUrgentQuestion) is not { } asked || !session.CanAnswer(asked) || session.MenuOf(asked) is not { } question)
            {
                if (_asked is not null)
                {
                    _asked = null;
                    await _navigation.GoBackAsync(); // answered (or the round is over)
                }

                return;
            }

            if (_asked?.Id != asked.Id)
            {
                _asked = asked;
                Reset();
                CategoryText = $"{HideAndSeekTexts.Category(question.Category)} · "
                    + (session.IsExpert ? string.Format(HideAndSeekStrings.AnswerRewardFormat, HideAndSeekTexts.Reward(question.Category)) : HideAndSeekTexts.Coins(session.PriceOf(asked)));
                QuestionText = HideAndSeekTexts.Question(question, asked.Spec);
                RuleText = question.LocalizedRule;
                ShowOptions(question, null);
            }

            // The end game may begin while the hider is still thinking.
            var mustRefuse = session.MustRefuse(question);
            Input = mustRefuse ? null : question.Input;
            CanRefuse = question.NeedsMoving || question.Input != AnswerInput.Choice;
            CanUseRefusal = Playable(session, CardKind.Refusal) is not null;
            CanUseSwap = Playable(session, CardKind.Swap) is not null;
            if (mustRefuse)
            {
                HintText = HideAndSeekStrings.AnswerEndgame;
            }
            else if (HintText is null && await _game.SuggestAsync(asked) is { } hint && _asked?.Id == asked.Id)
            {
                HintText = string.Format(HideAndSeekStrings.AnswerHintFormat, HideAndSeekTexts.Answer(question, hint));
                ShowOptions(question, hint.Option);
            }

            await ShowTraceAsync();
            OnSecond();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Loading the question failed");
        }
    }

    private void Reset()
    {
        (HintText, AnswerText, Photo, HasFile, _file, Trace, TraceShape, TraceLength) = (null, string.Empty, null, false, null, [], null, null);
        RecordText = HideAndSeekStrings.SoundRecord;
    }

    private void ShowOptions(MenuQuestion question, int? suggested) =>
        Options = question.Input == AnswerInput.Choice ? [.. HideAndSeekTexts.Options(question).Select((text, i) => new AnswerOption(i, text, i == suggested))] : [];

    private void OnSecond()
    {
        if (_game.Session is not { } session || _asked is not { } asked)
        {
            return;
        }

        var left = session.AnswerDeadline(asked) - _game.Now;
        SpotText = session.MenuOf(asked) is { IsRandomSpot: true } && !session.MustRefuse(session.MenuOf(asked)!) ? DescribeSpot(session, asked) : null;
        TimeText = left > TimeSpan.Zero ? string.Format(HideAndSeekStrings.AnswerTimeFormat, HideAndSeekTexts.Countdown(left)) : HideAndSeekStrings.AnswerLateHider;
        if (_recordingSince is { } since)
        {
            var recorded = _game.Now - since;
            RecordText = string.Format(HideAndSeekStrings.SoundRecordingFormat, (int)recorded.TotalSeconds, (int)SoundRecorder.Length.TotalSeconds);
            if (recorded >= SoundRecorder.Length)
            {
                _ = FinishSoundAsync();
            }
        }

        if (IsTrace && session.Local.TraceStartedAt is not null)
        {
            _ = ShowTraceAsync();
        }
    }

    /// <summary>The place, and the way there from where the hider is now.</summary>
    private string DescribeSpot(HideAndSeekSession session, AskedQuestion asked)
    {
        var spot = RandomSpot.For(asked.Id, session.Settings.ZoneRadiusMeters);
        var text = string.Format(HideAndSeekStrings.SpotFormat, HideAndSeekTexts.Distance(spot.DistanceMeters), HideAndSeekTexts.Direction(spot.Direction), HideAndSeekTexts.Direction(spot.Facing));
        if (session.Local.ZoneCenter is not { } center || _game.LastLocation is not { } here)
        {
            return text;
        }

        var goal = spot.From(center);
        return $"{text}\n{string.Format(HideAndSeekStrings.SpotLeftFormat, HideAndSeekTexts.Distance(here.DistanceTo(goal)), HideAndSeekTexts.Direction(RandomSpot.DirectionTo(here, goal)))}";
    }

    private HandCard? Playable(HideAndSeekSession session, CardKind kind) =>
        session.IsExpert && session.MostUrgentQuestion?.Id == _asked?.Id
            ? session.Hand.FirstOrDefault(c => session.Settings.Deck.Find(c.CardId)?.Kind == kind && session.CanPlay(c, _game.Now) == PlayBlock.None)
            : null;

    [RelayCommand]
    private Task UseRefusalAsync() => UseCardAsync(CardKind.Refusal);

    [RelayCommand]
    private Task UseSwapAsync() => UseCardAsync(CardKind.Swap);

    private async Task UseCardAsync(CardKind kind)
    {
        if (_game.Session is not { } session || Playable(session, kind) is not { } held || session.Settings.Deck.Find(held.CardId) is not { } card
            || !await _dialogs.ConfirmAsync(card.LocalizedTitle, card.LocalizedText, HideAndSeekStrings.CardPlay, HideAndSeekStrings.Cancel))
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _game.PlayAsync(held, [], null, null);
        }
        finally
        {
            IsBusy = false;
        }

        await LoadAsync();
    }

    // ---- Choice, text ----------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task ChooseAsync(AnswerOption option)
    {
        if (await _dialogs.ConfirmAsync(QuestionText, string.Format(HideAndSeekStrings.AnswerConfirmFormat, option.Text)))
        {
            await SendAsync(new HiderAnswer(option.Index), _game.Now);
        }
    }

    [RelayCommand]
    private async Task RefuseAsync()
    {
        if (await _dialogs.ConfirmAsync(QuestionText, _game.Session?.IsExpert == true ? HideAndSeekStrings.AnswerImpossibleConfirmCards : HideAndSeekStrings.AnswerImpossibleConfirm))
        {
            await SendAsync(HiderAnswer.CannotDo, _game.Now);
        }
    }

    [RelayCommand]
    private Task SubmitAsync() => !CanSend ? Task.CompletedTask : Input switch
    {
        AnswerInput.Text => SendAsync(new HiderAnswer(Text: AnswerText.Trim()), _game.Now),
        AnswerInput.Photo => SendFileAsync(OnlineMedia.Jpeg),
        AnswerInput.Sound => SendFileAsync(OnlineMedia.WavAudio),
        _ => SendTraceAsync(),
    };

    private async Task SendAsync(HiderAnswer answer, DateTimeOffset at)
    {
        if (_asked is { } asked)
        {
            await _game.AnswerAsync(asked, answer, at);
        }
    }

    // ---- Photo, sound ----------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task TakePhotoAsync()
    {
        try
        {
            if (await _photos.TakeAsync() is { } photo)
            {
                _madeAt = _game.Now;
                _file = photo;
                Photo = ImageSource.FromStream(() => new MemoryStream(photo));
                HasFile = true;
            }
        }
        catch (Exception ex) when (ex is PermissionException or FeatureNotSupportedException or InvalidDataException or IOException)
        {
            _logger.LogInformation(ex, "Taking the photo failed");
            await _dialogs.AlertAsync(HideAndSeekStrings.PhotoTake, HideAndSeekStrings.PhotoFailed);
        }
    }

    [RelayCommand]
    private async Task RecordAsync()
    {
        if (_recordingSince is not null)
        {
            await FinishSoundAsync();
            return;
        }

        try
        {
            if (await _sounds.StartAsync())
            {
                HasFile = false;
                _recordingSince = _game.Now;
                OnSecond();
                return;
            }
        }
        catch (Exception ex) when (ex is FailedToStartRecordingException or InvalidOperationException or NotSupportedException)
        {
            _logger.LogInformation(ex, "Recording failed");
        }

        await _dialogs.AlertAsync(HideAndSeekStrings.SoundRecord, HideAndSeekStrings.SoundFailed);
    }

    private async Task FinishSoundAsync()
    {
        if (_isStopping)
        {
            return;
        }

        _isStopping = true;
        try
        {
            _file = await _sounds.StopAsync();
            _madeAt = _game.Now;
            HasFile = _file is { Length: > 0 and <= OnlineMedia.MaxBytes };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Saving the recording failed");
        }
        finally
        {
            _recordingSince = null;
            _isStopping = false;
            RecordText = HasFile ? HideAndSeekStrings.SoundAgain : HideAndSeekStrings.SoundRecord;
        }
    }

    [RelayCommand]
    private void PlaySound()
    {
        if (_file is { } sound)
        {
            _sounds.Play(sound);
        }
    }

    private async Task SendFileAsync(string contentType)
    {
        if (_file is not { } data)
        {
            return;
        }

        IsBusy = true;
        MediaRef? media = null;
        try
        {
            media = await _media.SendAsync(data, contentType);
        }
        catch (OnlineException ex)
        {
            _logger.LogInformation(ex, "Sending the file failed");
            await _dialogs.ShowAsync(ex); // the file stays here, the time it was made too
        }
        finally
        {
            IsBusy = false;
        }

        if (media is not null)
        {
            await SendAsync(new HiderAnswer(Media: media), _madeAt);
        }
    }

    // ---- Walk ------------------------------------------------------------------------------------------------

    [RelayCommand]
    private async Task TraceAsync()
    {
        if (!await _game.StartTraceAsync())
        {
            await _dialogs.AlertAsync(HideAndSeekStrings.TraceStart, HideAndSeekStrings.NoLocation);
            return;
        }

        Trace = [];
        await ShowTraceAsync();
    }

    private async Task ShowTraceAsync()
    {
        if (!IsTrace || _game.Session?.Local.TraceStartedAt is null)
        {
            TraceText = HideAndSeekStrings.TraceStart;
            return;
        }

        TraceText = HideAndSeekStrings.TraceAgain;
        var trace = await _game.TraceAsync();
        if (!trace.SequenceEqual(Trace))
        {
            Trace = trace;
            TraceShape = new TraceDrawing(trace);
        }

        TraceLength = HideAndSeekTexts.Distance(Questions.TraceShape.Length(trace));
    }

    private async Task SendTraceAsync()
    {
        var trace = Trace;
        if (await _dialogs.ConfirmAsync(QuestionText, string.Format(HideAndSeekStrings.TraceConfirmFormat, TraceLength)))
        {
            _game.EndTrace();
            await SendAsync(new HiderAnswer(Trace: trace), _game.Now);
        }
    }
}
