namespace TransitGames.Games.StationControl.Tools;

/// <summary>A guess with its marks: right colour and place, right colour in a wrong place.</summary>
public sealed record CodeGuess(IReadOnlyList<int> Colors, int Exact, int Misplaced);

/// <summary>"The conductor's code": four coloured tickets in a hidden order, colours may repeat.</summary>
public sealed class CodeGame(Random random)
{
    public const int Length = 4;
    public const int Colors = 6;
    public const int MaxGuesses = 7;

    private readonly int[] _code = [.. Enumerable.Range(0, Length).Select(_ => random.Next(Colors))];
    private readonly List<CodeGuess> _guesses = [];

    public IReadOnlyList<int> Code => _code;

    public IReadOnlyList<CodeGuess> Guesses => _guesses;

    public bool IsSolved => _guesses.LastOrDefault()?.Exact == Length;

    public bool IsOver => IsSolved || _guesses.Count >= MaxGuesses;

    public CodeGuess Guess(IReadOnlyList<int> colors)
    {
        if (IsOver || colors.Count != Length)
        {
            throw new InvalidOperationException("This guess is not possible.");
        }

        var exact = colors.Where((c, i) => c == _code[i]).Count();
        var common = Enumerable.Range(0, Colors).Sum(c => Math.Min(colors.Count(x => x == c), _code.Count(x => x == c)));
        var guess = new CodeGuess([.. colors], exact, common - exact);
        _guesses.Add(guess);
        return guess;
    }
}
