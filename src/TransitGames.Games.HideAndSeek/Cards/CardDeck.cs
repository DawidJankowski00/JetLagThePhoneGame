using System.Text.Json;
using System.Text.Json.Serialization;
using TransitGames.Core.Games;
using TransitGames.Games.HideAndSeek.Curses;
using TransitGames.Games.HideAndSeek.Questions;

namespace TransitGames.Games.HideAndSeek.Cards;

public enum CardKind
{
    /// <summary>Minutes added to the hidden time when it is in the hand at the end of the round.</summary>
    Bonus,

    /// <summary>A bonus whose length a die decides; the hider learns it at the end of the round.</summary>
    RandomBonus,

    /// <summary>Played instead of an answer.</summary>
    Refusal,

    /// <summary>Puts another question of the category in the place of an open one.</summary>
    Swap,

    /// <summary>Becomes a copy of another card.</summary>
    Copy,

    /// <summary>Costs other cards and brings new ones.</summary>
    Trade,

    /// <summary>One more place in the hand, and a card.</summary>
    Room,

    /// <summary>A disruption for the seekers.</summary>
    Curse,
}

public sealed record CardDefinition
{
    public required string Id { get; init; }

    public required CardKind Kind { get; init; }

    /// <summary>How many of them are in the deck.</summary>
    public int Count { get; init; } = 1;

    /// <summary>Length of a bonus in a multi-day game; for <see cref="CardKind.RandomBonus"/> per pip of the die.</summary>
    public int Minutes { get; init; }

    /// <summary>How many other cards of the hand playing it costs.</summary>
    public int Discard { get; init; }

    /// <summary>Playing it costs the whole rest of the hand.</summary>
    public bool DiscardAll { get; init; }

    public int Draw { get; init; }

    /// <summary>For <see cref="CardKind.Curse"/>; its id is the id of the card.</summary>
    public CurseDefinition? Curse { get; init; }

    public Dictionary<string, string> Title { get; init; } = [];

    public Dictionary<string, string> Text { get; init; } = [];

    [JsonIgnore]
    public bool IsBonus => Kind is CardKind.Bonus or CardKind.RandomBonus;

    [JsonIgnore]
    public string LocalizedTitle => Curse?.LocalizedTitle ?? MenuQuestion.Localize(Title) ?? Id;

    [JsonIgnore]
    public string LocalizedText => MenuQuestion.Localize(Text) ?? string.Empty;
}

/// <summary>A card in a hand.</summary>
/// <param name="Minutes">What a bonus is worth in this game.</param>
/// <param name="IsCopy">Made by <see cref="CardKind.Copy"/>: it never goes back into the deck.</param>
public sealed record HandCard(Guid Id, string CardId, int Minutes = 0, bool IsCopy = false);

/// <summary>Cards lying open in front of the hider, who keeps some of them.</summary>
/// <param name="Shuffled">The discarded cards were shuffled back into the deck first.</param>
public sealed record CardDraw(Guid Id, IReadOnlyList<HandCard> Cards, int Keep, bool Shuffled = false);

/// <summary>The deck of the expert mode (<c>Cards/deck.json</c>).</summary>
public sealed class CardDeck
{
    private readonly Dictionary<string, CardDefinition> _cards;

    private CardDeck(IReadOnlyList<CardDefinition> cards)
    {
        Cards = cards;
        _cards = cards.ToDictionary(c => c.Id, StringComparer.Ordinal);
    }

    public static CardDeck BuiltIn { get; } = Load();

    public IReadOnlyList<CardDefinition> Cards { get; }

    public int Size => Cards.Sum(c => c.Count);

    public CardDefinition? Find(string id) => _cards.GetValueOrDefault(id);

    public static CardDeck Parse(string json)
    {
        var cards = JsonSerializer.Deserialize<DeckFile>(json, GameJson.Options)?.Cards ?? [];
        foreach (var card in cards)
        {
            var isComplete = card.Count > 0 && card.Kind switch
            {
                CardKind.Bonus or CardKind.RandomBonus => card.Minutes > 0,
                CardKind.Trade => card is { Draw: > 0, Discard: > 0 },
                CardKind.Room => card.Draw > 0,
                CardKind.Curse => card.Curse is { } curse && curse.Id == card.Id,
                _ => true,
            };
            if (!isComplete)
            {
                throw new JsonException($"Card '{card.Id}' is incomplete for its kind.");
            }

            card.Curse?.Check();
        }

        return cards.Count > 0 ? new CardDeck(cards) : throw new JsonException("The deck is empty.");
    }

    private static CardDeck Load()
    {
        using var stream = typeof(CardDeck).Assembly.GetManifestResourceStream("deck.json") ?? throw new InvalidOperationException("The deck is missing.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    private sealed record DeckFile(List<CardDefinition> Cards);
}
