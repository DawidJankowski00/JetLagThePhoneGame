using TransitGames.Core.Sync;
using TransitGames.Games.RegionRally.Maui.Services;
using TransitGames.Games.RegionRally.Maui.Views;
using TransitGames.Games.RegionRally.Resources;
using TransitGames.Sync;
using TransitGames.UI.Media;
using TransitGames.UI.Services;

namespace TransitGames.Games.RegionRally.Maui.Pages;

/// <summary>The hand, and before it whatever waits for a choice: cards on the conveyor, the rival's hand, challenges.</summary>
public sealed class HandPage : LivePage
{
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly PhotoTaker _photos;
    private readonly GameMedia _media;

    public HandPage(RegionRallyController game, IDialogService dialogs, INavigationService navigation, PhotoTaker photos, GameMedia media)
        : base(game)
    {
        (_dialogs, _navigation, _photos, _media) = (dialogs, navigation, photos, media);
        Title = RallyStrings.HandTitle;
    }

    protected override string KeyOf(RegionRallySession session, DateTimeOffset now)
    {
        var board = session.Board;
        var team = board.Of(session.LocalTeam);
        var draw = board.PendingDraw(session.LocalTeam);
        var choice = board.PendingChoice(session.LocalTeam);
        return string.Join('|', string.Join(',', team.Hand.Select(k => k + session.CardOf(k)?.Id)), draw?.Id, draw?.Taken, session.HasSecret, session.Phase(now), team.RegionId, team.IsHereOpen, team.IsOutside,
            choice?.PlayId, choice is null ? null : string.Join(',', board.OptionsOf(choice).Select(k => k + session.CardOf(k)?.Id)), team.IsOnExpress(now), board.Returnable(session.LocalTeam, now)?.PlayId,
            board.Of(session.RivalTeam).Hand.Count > 0, board.Of(session.RivalTeam).Opened.Count);
    }

    protected override IEnumerable<View> Build(RegionRallySession session, DateTimeOffset now)
    {
        var board = session.Board;
        var team = board.Of(session.LocalTeam);
        var isFull = team.Hand.Count >= RallyDeck.HandLimit;
        if (board.PendingChoice(session.LocalTeam) is { } choice)
        {
            foreach (var view in BuildChoice(session, choice))
            {
                yield return view;
            }
        }

        if (board.PendingDraw(session.LocalTeam) is { } draw)
        {
            yield return Ui.Text(draw.Rounds > 1 ? string.Format(RallyStrings.DrawTitleRoundFormat, draw.Taken + 1, draw.Rounds) : RallyStrings.DrawTitle, 20, bold: true);
            yield return Ui.Text(isFull ? RallyTexts.Problem(MoveProblem.HandFull) : RallyStrings.DrawText, 14);
            if (session.Conveyor(draw.Id, draw.Taken) is not { } cards)
            {
                yield return Ui.Text(RallyStrings.DrawWaiting, 14);
            }
            else
            {
                for (var i = 0; i < cards.Count; i++)
                {
                    var index = i;
                    yield return Ui.Tag(cards[i], session.Settings, string.Empty, Ui.Primary(RallyStrings.DrawTake, () => PickAsync(draw, index), !isFull));
                }

                yield return Ui.Secondary(RallyStrings.DrawNone, async () =>
                {
                    if (await _dialogs.ConfirmAsync(RallyStrings.DrawNone, RallyStrings.DrawNoneQuestion))
                    {
                        await PickAsync(draw, null);
                    }
                });
            }
        }

        yield return Ui.Text(string.Format(RallyStrings.HandCountFormat, team.Hand.Count, RallyDeck.HandLimit), 20, bold: true);
        if (team.Hand.Count == 0)
        {
            yield return Ui.Text(RallyStrings.HandEmpty, 14);
        }

        foreach (var key in team.Hand)
        {
            if (session.CardOf(key) is not { } card)
            {
                yield return Ui.Tag(null, session.Settings, RallyStrings.HandUnknown);
                continue;
            }

            // What the board says now; a missing region is asked for later.
            var problem = board.Check(session.CreatePlay(key, card.Id, session.NextAt(now), card.NeedsRegion ? Elsewhere(session)?.Id : null));
            var discard = Ui.Secondary(RallyStrings.HandDiscard, () => DiscardAsync(key, card));
            var play = Ui.Primary(RallyStrings.HandPlay, () => PlayAsync(key, card), problem == MoveProblem.None);
            yield return problem == MoveProblem.None
                ? Ui.Tag(card, session.Settings, string.Empty, Ui.Pair(discard, play))
                : Ui.Tag(card, session.Settings, string.Empty, Ui.Text(RallyTexts.Problem(problem), 12, color: TransitGames.UI.Effects.EffectColors.Disruption), Ui.Pair(discard, play));
        }

        yield return Ui.Text(RallyStrings.HandHint, 12);
    }

    private IEnumerable<View> BuildChoice(RegionRallySession session, Effect choice)
    {
        yield return Ui.Text(choice.Card.Kind switch
        {
            CardKind.ChosenBag => RallyStrings.ChoiceBag,
            CardKind.SwitchTrack => RallyStrings.ChoiceTrack,
            _ => RallyStrings.ChoiceKeep,
        }, 18, bold: true);
        foreach (var value in session.Board.OptionsOf(choice))
        {
            var take = Ui.Primary(choice.Card.Kind == CardKind.ChosenBag ? RallyStrings.DrawTake : RallyStrings.ChoiceThis, () => MakeAsync((s, at) => new ChooseMove(choice.PlayId, value) { Id = Guid.NewGuid(), At = at, Team = s.LocalTeam }),
                choice.Card.Kind != CardKind.ChosenBag || session.CardOf(value) is not null);
            if (choice.Card.Kind == CardKind.ChosenBag)
            {
                yield return Ui.Tag(session.CardOf(value), session.Settings, RallyStrings.HandUnknown, take);
            }
            else if (session.ChallengeOf(value) is { } challenge)
            {
                yield return Ui.Card(new VerticalStackLayout
                {
                    Spacing = 6,
                    Children = { Ui.Text($"{challenge.LocalizedTitle} · {string.Format(RallyStrings.CardsFormat, challenge.Cards)}", 16, bold: true), Ui.Text(challenge.LocalizedBody, 13), take },
                });
            }
        }
    }

    private static Region? Elsewhere(RegionRallySession session) =>
        session.Settings.Regions.FirstOrDefault(r => r.Id != session.Board.Of(session.RivalTeam).RegionId);

    private Task PickAsync(RewardDraw draw, int? index) =>
        MakeAsync((s, at) => new PickMove(draw.Id, draw.Taken, index) { Id = Guid.NewGuid(), At = at, Team = s.LocalTeam });

    private async Task DiscardAsync(string key, RallyCard card)
    {
        if (Game.Session is { } session && await _dialogs.ConfirmAsync(RallyTexts.CardName(card, session.Settings), RallyStrings.HandDiscardQuestion))
        {
            await MakeAsync((s, at) => new DiscardMove(key) { Id = Guid.NewGuid(), At = at, Team = s.LocalTeam });
        }
    }

    private async Task PlayAsync(string key, RallyCard card)
    {
        if (Game.Session is not { } session)
        {
            return;
        }

        var title = RallyTexts.CardName(card, session.Settings);
        string? region = null, note = null;
        DateTimeOffset? until = null;
        MediaRef? photo = null;
        if (card.NeedsRegion)
        {
            var rival = session.Board.Of(session.RivalTeam).RegionId;
            var choices = session.Settings.Regions.Where(r => r.Id != rival || card.Kind is CardKind.DelayedExpress or CardKind.Companion).OrderBy(r => r.Name, StringComparer.CurrentCulture).ToList();
            region = (await _dialogs.ChooseAsync(title, choices, r => r.Name))?.Id;
            if (region is null)
            {
                return;
            }
        }
        else if (card.Kind == CardKind.Reservation)
        {
            note = await _dialogs.PromptAsync(title, RallyStrings.ReservationNote);
            if (string.IsNullOrWhiteSpace(note)
                || !int.TryParse(await _dialogs.PromptAsync(title, RallyStrings.ReservationMinutes, keyboard: Keyboard.Numeric), out var minutes) || minutes is < 1 or > 180)
            {
                return;
            }

            until = Game.Now.AddMinutes(minutes);
        }
        else if (card.Kind == CardKind.TicketCheck)
        {
            if (!await _dialogs.ConfirmAsync(title, RallyStrings.TicketCheckPhoto) || await TakePhotoAsync() is not { } taken)
            {
                return;
            }

            photo = taken;
        }

        if (!await _dialogs.ConfirmAsync(title, RallyTexts.CardText(card, session.Settings) + (region is null ? string.Empty : "\n\n" + session.NameOf(region)), RallyStrings.HandPlay, RallyStrings.PrepareBack))
        {
            return;
        }

        if (await MakeAsync((s, at) => s.CreatePlay(key, card.Id, at, region, note?.Trim(), until, photo)) && Game.Session?.Board.PendingChoice(session.LocalTeam) is null)
        {
            await _navigation.GoBackAsync();
        }
    }

    private async Task<MediaRef?> TakePhotoAsync()
    {
        try
        {
            return await _photos.TakeAsync() is { } data ? await _media.SendAsync(data, OnlineMedia.Jpeg) : null;
        }
        catch (Exception ex) when (ex is PermissionException or OnlineException or FeatureNotSupportedException)
        {
            await _dialogs.AlertAsync(RallyStrings.CannotTitle, ex is PermissionException ? RallyStrings.PhotoNoPermission : RallyStrings.PhotoNotSent);
            return null;
        }
    }

    private async Task<bool> MakeAsync(Func<RegionRallySession, DateTimeOffset, Move> create)
    {
        var problem = await Game.MakeAsync(create);
        if (problem != MoveProblem.None)
        {
            await _dialogs.AlertAsync(RallyStrings.CannotTitle, RallyTexts.Problem(problem));
        }

        Refresh(force: true);
        return problem == MoveProblem.None;
    }
}
