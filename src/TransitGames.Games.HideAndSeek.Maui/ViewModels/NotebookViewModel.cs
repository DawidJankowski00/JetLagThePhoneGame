using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TransitGames.Core.Sync;
using TransitGames.Games.HideAndSeek.Maui.Effects;
using TransitGames.Games.HideAndSeek.Maui.Media;
using TransitGames.Games.HideAndSeek.Maui.Services;
using TransitGames.Games.HideAndSeek.Questions;
using TransitGames.Games.HideAndSeek.Resources;
using TransitGames.Sync;
using TransitGames.UI.Media;
using TransitGames.UI.Services;

namespace TransitGames.Games.HideAndSeek.Maui.ViewModels;

/// <summary>A question with its answer; the photo is loaded after the row is shown.</summary>
public sealed partial class NoteRow : ObservableObject
{
    public required Guid Id { get; init; }
    public required string Heading { get; init; }
    public required string Question { get; init; }
    public required string Answer { get; init; }
    public MediaRef? Media { get; init; }
    public TraceDrawing? Trace { get; init; }

    public bool HasTrace => Trace is not null;

    public bool HasPhoto => Media?.ContentType == OnlineMedia.Jpeg;

    public bool HasSound => Media is not null && !HasPhoto;

    [ObservableProperty]
    public partial ImageSource? Photo { get; set; }
}

/// <summary>All questions and answers of the game, newest first, with photos, recordings and walks.</summary>
public sealed partial class NotebookViewModel : ObservableObject
{
    private readonly HideAndSeekController _game;
    private readonly GameMedia _media;
    private readonly SoundRecorder _sounds;
    private readonly IDialogService _dialogs;
    private readonly ILogger<NotebookViewModel> _logger;
    private readonly PageTicker _ticker;
    private string _shown = string.Empty;

    public NotebookViewModel(HideAndSeekController game, GameMedia media, SoundRecorder sounds, IDialogService dialogs, ILogger<NotebookViewModel> logger)
    {
        _game = game;
        _media = media;
        _sounds = sounds;
        _dialogs = dialogs;
        _logger = logger;
        _ticker = new PageTicker(game, () => { }, Refresh);
    }

    [ObservableProperty]
    public partial IReadOnlyList<NoteRow> Notes { get; set; } = [];

    [ObservableProperty]
    public partial bool IsSeeker { get; set; }

    public void OnAppearing() => _ticker.Start();

    public void OnDisappearing()
    {
        _ticker.Stop();
        _sounds.StopPlaying();
    }

    private void Refresh()
    {
        if (_game.Session is not { } session)
        {
            return;
        }

        IsSeeker = session.IsSeeker;
        var asked = session.Rounds.SelectMany(r => session.QuestionsOf(r.Index)).OrderByDescending(q => q.AskedAt).ToList();
        var key = string.Join(';', asked.Select(q => $"{q.Id}{q.IsAnswered}"));
        if (key == _shown)
        {
            return;
        }

        _shown = key;
        Notes = [.. asked.Select(q => (Asked: q, Question: session.MenuOf(q))).Where(x => x.Question is not null).Select(x => Row(session, x.Asked, x.Question!))];
        _ = LoadPhotosAsync(Notes);
    }

    private static NoteRow Row(HideAndSeekSession session, AskedQuestion asked, MenuQuestion question) => new()
    {
        Id = asked.Id,
        Heading = string.Join(" · ",
            string.Format(HideAndSeekStrings.RoundRowFormat, asked.Round + 1, session.NameOf(session.Rounds[asked.Round].HiderId)),
            HideAndSeekTexts.Category(question.Category),
            asked.AskedAt.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture))
            + (session.IsExpert ? string.Empty : " · " + HideAndSeekTexts.Coins(session.PriceOf(asked))),
        Question = HideAndSeekTexts.Question(question, asked.Spec),
        Answer = HideAndSeekTexts.Answer(question, asked.Answer),
        Media = asked.Answer?.Media,
        Trace = asked.Answer?.Trace is { Count: >= 4 } trace ? new TraceDrawing(trace) : null,
    };

    private async Task LoadPhotosAsync(IReadOnlyList<NoteRow> rows)
    {
        foreach (var row in rows.Where(r => r.HasPhoto))
        {
            try
            {
                row.Photo = ImageSource.FromFile(await _media.GetFileAsync(row.Media!));
            }
            catch (Exception ex) when (ex is OnlineException or IOException)
            {
                _logger.LogInformation(ex, "A photo could not be loaded");
            }
        }
    }

    /// <summary>Loads a missing photo again, or opens it in the photo app of the phone to zoom in.</summary>
    [RelayCommand]
    private async Task OpenPhotoAsync(NoteRow row)
    {
        try
        {
            var path = await _media.GetFileAsync(row.Media!);
            row.Photo ??= ImageSource.FromFile(path);
            await Launcher.Default.OpenAsync(new OpenFileRequest(row.Question, new ReadOnlyFile(path, OnlineMedia.Jpeg)));
        }
        catch (OnlineException ex)
        {
            await _dialogs.ShowAsync(ex);
        }
        catch (Exception ex) when (ex is IOException or FeatureNotSupportedException)
        {
            _logger.LogInformation(ex, "No app shows the photo");
        }
    }

    [RelayCommand]
    private async Task PlaySoundAsync(NoteRow row)
    {
        try
        {
            _sounds.Play(await File.ReadAllBytesAsync(await _media.GetFileAsync(row.Media!)));
        }
        catch (OnlineException ex)
        {
            await _dialogs.ShowAsync(ex);
        }
        catch (Exception ex)
        {
            _logger.LogInformation(ex, "Playing the recording failed");
        }
    }
}
