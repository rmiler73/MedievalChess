namespace MedievalChess.Core.Models;

public readonly record struct Move(
    Square From,
    Square To,
    PieceType? Promotion = null,
    bool IsCapture = false,
    bool IsEnPassant = false,
    bool IsCastlingKingside = false,
    bool IsCastlingQueenside = false)
{
    public bool IsCastling => IsCastlingKingside || IsCastlingQueenside;

    /// <summary>
    /// Format UCI dla silnika Stockfish (np. "e2e4", "e7e8q").
    /// </summary>
    public string ToUci()
    {
        string promo = Promotion switch
        {
            PieceType.Queen => "q",
            PieceType.Rook => "r",
            PieceType.Bishop => "b",
            PieceType.Knight => "n",
            _ => string.Empty
        };
        return $"{From.ToAlgebraic()}{To.ToAlgebraic()}{promo}";
    }

    public override string ToString() => ToUci();
}

public sealed record MoveRecord(
    int MoveNumber,
    PieceColor Side,
    Move Move,
    Piece MovedPiece,
    Piece? CapturedPiece,
    string San,
    string FenAfter);