namespace MedievalChess.Core.Models;

public readonly record struct Square(int Row, int Col)
{
    public bool IsValid => Row is >= 0 and < 8 && Col is >= 0 and < 8;

    public char FileChar => (char)('a' + Col);
    public char RankChar => (char)('8' - Row);

    public string ToAlgebraic() => $"{FileChar}{RankChar}";

    public bool IsLightSquare => (Row + Col) % 2 == 0;

    public static Square Parse(string algebraic)
    {
        if (string.IsNullOrWhiteSpace(algebraic) || algebraic.Length != 2)
            throw new ArgumentException($"Nieprawidłowe pole szachowe: '{algebraic}'", nameof(algebraic));

        int col = char.ToLowerInvariant(algebraic[0]) - 'a';
        int row = '8' - algebraic[1];
        var sq = new Square(row, col);

        if (!sq.IsValid)
            throw new ArgumentException($"Pole poza planszą: '{algebraic}'", nameof(algebraic));

        return sq;
    }

    public static bool TryParse(string? algebraic, out Square square)
    {
        square = default;
        if (string.IsNullOrWhiteSpace(algebraic) || algebraic.Length != 2)
            return false;

        int col = char.ToLowerInvariant(algebraic[0]) - 'a';
        int row = '8' - algebraic[1];
        var candidate = new Square(row, col);

        if (!candidate.IsValid)
            return false;

        square = candidate;
        return true;
    }

    public override string ToString() => IsValid ? ToAlgebraic() : "??";
}