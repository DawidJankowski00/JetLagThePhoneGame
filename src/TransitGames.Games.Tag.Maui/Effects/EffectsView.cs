using TransitGames.Games.Tag.Resources;

namespace TransitGames.Games.Tag.Maui.Effects;

/// <summary>A full-screen moment of the game: a scene with a few words.</summary>
/// <param name="StaysOpen">Waits for a tap; otherwise it closes by itself shortly after the animation.</param>
internal sealed record GameEffect(Scene Scene, string Title, string? Subtitle = null, string? Detail = null, bool StaysOpen = false, uint Length = 1400);

/// <summary>A drawn card as shown to the runner.</summary>
internal sealed record CardTicket(string Kind, bool IsDisruption, bool IsDoubled, string Title, string Description, string Reward, string Terms, string DoneText, string VetoHint, bool CanVeto);

internal enum CardDecision
{
    Later,
    Done,
    Veto,
}

/// <summary>
/// The layer above the game screen for animations. Effects queue up, so a catch and the news after it never overlap;
/// a tap always closes the current one. Invisible and transparent for touches while idle.
/// </summary>
internal sealed class EffectsView : Grid
{
    private const string AnimationName = "scene";

    private readonly SemaphoreSlim _turn = new(1, 1);
    private TaskCompletionSource? _closed;
    private bool _isStopped;

    public EffectsView()
    {
        IsVisible = false;
        BackgroundColor = EffectColors.Backdrop;
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => _closed?.TrySetResult();
        GestureRecognizers.Add(tap);
    }

    /// <summary>The page went away: whatever is shown or waiting ends now.</summary>
    public void Stop()
    {
        _isStopped = true;
        _closed?.TrySetResult();
    }

    public void Resume() => _isStopped = false;

    public Task PlayAsync(GameEffect effect) => ShowAsync(async () =>
    {
        var canvas = new GraphicsView { Drawable = effect.Scene, InputTransparent = true };
        var texts = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(28, 0), VerticalOptions = LayoutOptions.Center, InputTransparent = true, TranslationY = 70 };
        texts.Add(Text(effect.Title, 38, FontAttributes.Bold));
        if (effect.Subtitle is not null)
        {
            texts.Add(Text(effect.Subtitle, 22, FontAttributes.Bold));
        }

        if (effect.Detail is not null)
        {
            texts.Add(Text(effect.Detail, 16));
        }

        texts.Opacity = 0;
        Children.Add(canvas);
        Children.Add(texts);
        if (effect.StaysOpen)
        {
            var hint = Text(TagStrings.EffectTapToClose, 13);
            hint.VerticalOptions = LayoutOptions.End;
            hint.Margin = new Thickness(0, 0, 0, 36);
            hint.InputTransparent = true;
            Children.Add(hint);
        }

        SemanticScreenReader.Announce(string.Join(". ", new[] { effect.Title, effect.Subtitle, effect.Detail }.OfType<string>()));
        new Animation(value =>
        {
            effect.Scene.Progress = (float)value;
            canvas.Invalidate();
        }).Commit(this, AnimationName, rate: 16, length: effect.Length);
        _ = Task.WhenAll(texts.FadeToAsync(1, 350), texts.TranslateToAsync(0, 50, 450, Easing.CubicOut));

        await (effect.StaysOpen ? _closed!.Task : Task.WhenAny(_closed!.Task, Task.Delay((int)effect.Length + 700)));
        this.AbortAnimation(AnimationName);
    });

    /// <summary>
    /// The card comes out of a slot like from a ticket machine and waits for a decision. Tapping beside it, or leaving
    /// the screen, decides nothing: the card stays in hand.
    /// </summary>
    public async Task<CardDecision> ShowCardAsync(CardTicket card)
    {
        var decision = CardDecision.Later;
        await ShowAsync(async () =>
        {
            var accent = card.IsDisruption ? EffectColors.Disruption : EffectColors.Challenge;
            var head = Text(card.IsDoubled ? $"{card.Kind} · {TagStrings.CardDoubled} ×2" : card.Kind, 17, FontAttributes.Bold);
            head.HeightRequest = TicketShape.HeadHeight;
            head.VerticalTextAlignment = TextAlignment.Center;

            var body = new ScrollView
            {
                MaximumHeightRequest = 260,
                Margin = new Thickness(18, 10),
                Content = new VerticalStackLayout
                {
                    Spacing = 10,
                    Children = { Text(card.Title, 24, FontAttributes.Bold, EffectColors.Ink), Text(card.Description, 16, color: EffectColors.Ink) },
                },
            };
            var stub = new VerticalStackLayout
            {
                HeightRequest = TicketShape.StubHeight,
                Padding = new Thickness(14, 10),
                Spacing = 2,
                Children = { Text(card.Reward, card.Reward.Length > 14 ? 17 : 24, FontAttributes.Bold, accent), Text(card.Terms, 13, color: EffectColors.Ink) },
            };
            var ticket = new Grid
            {
                WidthRequest = Math.Min(360, Width - 32),
                Padding = 8,
                RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)],
            };
            var shape = new GraphicsView { Drawable = new TicketShape(accent, card.IsDisruption, card.IsDoubled), Margin = -8 };
            ticket.Add(shape);
            ticket.SetRowSpan(shape, 3);
            ticket.Add(head);
            ticket.Add(body, 0, 1);
            ticket.Add(stub, 0, 2);
            ticket.GestureRecognizers.Add(new TapGestureRecognizer()); // a tap on the ticket does not close it

            var buttons = new Grid { ColumnSpacing = 10, RowSpacing = 6, WidthRequest = ticket.WidthRequest, Opacity = 0, ColumnDefinitions = [new(), new()] };
            buttons.Add(Choice(TagStrings.CardButtonVeto, CardDecision.Veto, EffectColors.Coral, card.CanVeto));
            buttons.Add(Choice(card.DoneText, CardDecision.Done, EffectColors.Mint, true), 1);
            var hint = Text(card.VetoHint, 13);
            buttons.Add(hint, 0, 1);
            buttons.SetColumnSpan(hint, 2);
            var later = Choice(TagStrings.CardButtonDecideLater, CardDecision.Later, Colors.Transparent, true);
            later.TextColor = Colors.White;
            buttons.Add(later, 0, 2);
            buttons.SetColumnSpan(later, 2);

            var column = new VerticalStackLayout { Spacing = 18, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Center, Children = { ticket, buttons } };
            Children.Add(column);
            SemanticScreenReader.Announce($"{card.Kind}. {card.Title}. {card.Description}. {card.Reward}. {card.Terms}");

            // Printed in three pushes.
            var hidden = -Math.Max(500, Height);
            ticket.TranslationY = hidden;
            foreach (var part in new[] { 0.45, 0.2, 0.0 })
            {
                await ticket.TranslateToAsync(0, hidden * part, 260, Easing.CubicOut);
            }

            await buttons.FadeToAsync(1, 200);
            await _closed!.Task;
            if (decision == CardDecision.Later && !_isStopped)
            {
                await ticket.TranslateToAsync(0, hidden, 220, Easing.CubicIn);
            }
        });
        return decision;

        Button Choice(string text, CardDecision value, Color color, bool enabled)
        {
            var button = new Button
            {
                Text = text,
                BackgroundColor = color,
                TextColor = EffectColors.Ink,
                FontAttributes = FontAttributes.Bold,
                CornerRadius = 14,
                MinimumHeightRequest = 50,
                IsEnabled = enabled,
                Opacity = enabled ? 1 : 0.45,
            };
            button.Clicked += (_, _) =>
            {
                decision = value;
                _closed?.TrySetResult();
            };
            return button;
        }
    }

    private async Task ShowAsync(Func<Task> show)
    {
        await _turn.WaitAsync();
        try
        {
            if (_isStopped)
            {
                return;
            }

            _closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Opacity = 0;
            IsVisible = true;
            await this.FadeToAsync(1, 160);
            await show();
            if (!_isStopped)
            {
                await this.FadeToAsync(0, 160);
            }
        }
        finally
        {
            IsVisible = false;
            Children.Clear();
            _closed = null;
            _turn.Release();
        }
    }

    private static Label Text(string text, double size, FontAttributes attributes = FontAttributes.None, Color? color = null) => new()
    {
        Text = text,
        FontSize = size,
        FontAttributes = attributes,
        TextColor = color ?? Colors.White,
        HorizontalTextAlignment = TextAlignment.Center,
    };
}
