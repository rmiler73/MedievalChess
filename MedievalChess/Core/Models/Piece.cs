namespace MedievalChess.Core.Models;

public readonly record struct Piece(PieceColor Color, PieceType Type)
{
    /// <summary>
    /// Klucz grafiki używany w Assets/PieceSets (np. "wK", "bP").
    /// </summary>
    public string AssetKey => $"{(Color == PieceColor.White ? 'w' : 'b')}{TypeLetter}";

    public char TypeLetter => Type switch
    {
        PieceType.Pawn => 'P',
        PieceType.Knight => 'N',
        PieceType.Bishop => 'B',
        PieceType.Rook => 'R',
        PieceType.Queen => 'Q',
        PieceType.King => 'K',
        _ => '?'
    };

    public char ToFenChar() =>
        Color == PieceColor.White ? TypeLetter : char.ToLowerInvariant(TypeLetter);

    public string PolishName => Type switch
    {
        PieceType.Pawn => "Pion",
        PieceType.Knight => "Skoczek",
        PieceType.Bishop => "Goniec",
        PieceType.Rook => "Wieża",
        PieceType.Queen => "Hetman",
        PieceType.King => "Król",
        _ => "Figura"
    };

    public string UnicodeSymbol => (Color, Type) switch
    {
        (PieceColor.White, PieceType.King) => "♔",
        (PieceColor.White, PieceType.Queen) => "♕",
        (PieceColor.White, PieceType.Rook) => "♖",
        (PieceColor.White, PieceType.Bishop) => "♗",
        (PieceColor.White, PieceType.Knight) => "♘",
        (PieceColor.White, PieceType.Pawn) => "♙",
        (PieceColor.Black, PieceType.King) => "♚",
        (PieceColor.Black, PieceType.Queen) => "♛",
        (PieceColor.Black, PieceType.Rook) => "♜",
        (PieceColor.Black, PieceType.Bishop) => "♝",
        (PieceColor.Black, PieceType.Knight) => "♞",
        (PieceColor.Black, PieceType.Pawn) => "♟",
        _ => ""
    };

    public int MaterialValue => Type switch
    {
        PieceType.Pawn => 1,
        PieceType.Knight => 3,
        PieceType.Bishop => 3,
        PieceType.Rook => 5,
        PieceType.Queen => 9,
        PieceType.King => 100,
        _ => 0
    };

    public static Piece FromFenChar(char c)
    {
        var color = char.IsUpper(c) ? PieceColor.White : PieceColor.Black;
        var type = char.ToUpperInvariant(c) switch
        {
            'P' => PieceType.Pawn,
            'N' => PieceType.Knight,
            'B' => PieceType.Bishop,
            'R' => PieceType.Rook,
            'Q' => PieceType.Queen,
            'K' => PieceType.King,
            _ => throw new ArgumentException($"Nieznany znak figury FEN: '{c}'")
        };
        return new Piece(color, type);
    }
}