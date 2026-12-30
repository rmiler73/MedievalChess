namespace MedievalChess.Core.Models;

public enum PieceColor
{
    White,
    Black
}

public static class PieceColorExtensions
{
    public static PieceColor Opposite(this PieceColor color) =>
        color == PieceColor.White ? PieceColor.Black : PieceColor.White;
}

public enum PieceType
{
    Pawn,
    Knight,
    Bishop,
    Rook,
    Queen,
    King
}

[Flags]
public enum CastlingRights
{
    None = 0,
    WhiteKingside = 1,
    WhiteQueenside = 2,
    BlackKingside = 4,
    BlackQueenside = 8,
    All = WhiteKingside | WhiteQueenside | BlackKingside | BlackQueenside
}

public enum GameStatus
{
    InProgress,
    Check,
    CheckmateWhiteWins,
    CheckmateBlackWins,
    Stalemate,
    DrawInsufficientMaterial,
    DrawFiftyMoveRule,
    DrawThreefoldRepetition
}

public enum InputMode
{
    ScreenBoard,
    CameraVision
}

public enum DifficultyLevel
{
    Page = 0,       // Paź — poziom dla 7-latka
    Squire = 1,     // Giermek — początkujący
    Knight = 2,     // Rycerz — średniozaawansowany
    Castellan = 3,  // Kasztelan — zaawansowany
    King = 4        // Król — pełna moc silnika
}