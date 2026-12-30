using TransitGames.Core.Sync;
using TransitGames.Games.RegionRally.Maui.Services;
using TransitGames.Games.RegionRally.Maui.Views;
using TransitGames.Games.RegionRally.Resources;
using TransitGames.Sync;
using TransitGames.UI.Media;
using TransitGames.UI.Services;

namespace TransitGames.Games.RegionRally.Maui.Pages;

/// <summary>A photo of the rivals with four answers; or the photo of a ticket check, only to look at.</summary>
public sealed class QuestionPage : ContentPage, IQueryAttributable
{
    private readonly RegionRallyController _game;
    private readonly INavigationService _navigation;
    private readonly GameMedia _media;
    private readonly VerticalStackLayout _body = new() { Padding = 16, Spacing = 12 };

    public QuestionPage(RegionRallyController game, INavigationService navigation, GameMedia media)
    {
        (_game, _navigation, _media) = (game, navigation, media);
        Style = (Style)Application.Current!.Resources["PageBackground"];
        Content = new ScrollView { Content = _body };
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (_body.Count > 0 || _game.Session is not { } session)
        {
            return;
        }

        if (query.TryGetValue("photo", out var photo) && photo is MediaRef media)
        {
            Title = RallyStrings.Card_TicketCheck;
            AddPhoto(media);
        }
        else if (query.TryGetValue("question", out var id) && session.Questions.FirstOrDefault(q => q.Id.Equals(id)) is { } question)
        {
            Title = session.ChallengeOf(question.ChallengeId)?.LocalizedTitle;
            _body.Add(Ui.Text(session.ChallengeOf(question.ChallengeId)?.Needed == 1 ? RallyStrings.QuestionNames : RallyStrings.QuestionQuarter, 17, bold: true));
            _body.Add(Ui.Text(string.Format(RallyStrings.QuestionUntilFormat, RallyTexts.LocalTime(question.At + RegionRallyController.QuestionTime)), 13));
            AddPhoto(question.Photo);
            for (var i = 0; i < question.Options.Count; i++)
            {
                var index = i;
                _body.Add(Ui.Primary(question.Options[i], async () =>
                {
                    await _game.AnswerAsync(question.Id, index);
                    await _navigation.GoBackAsync();
                }, question.Answer is null));
            }
        }
    }

    private async void AddPhoto(MediaRef media)
    {
        var image = new Image { Aspect = Aspect.AspectFit, MaximumHeightRequest = 420 };
        _body.Add(image);
        try
        {
            image.Source = ImageSource.FromFile(await _media.GetFileAsync(media));
        }
        catch (OnlineException)
        {
            _body.Add(Ui.Text(RallyStrings.PhotoNotLoaded, 14));
        }
    }
}
