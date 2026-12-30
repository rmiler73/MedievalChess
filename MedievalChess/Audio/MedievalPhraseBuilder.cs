using MedievalChess.Core;
using MedievalChess.Core.Models;

namespace MedievalChess.Audio;

public static class MedievalPhraseBuilder
{
    public static string BuildGameStartAnnouncement(string opponentTitle)
    {
        return $"Zaczynamy! Twój przeciwnik to {opponentTitle}.";
    }

    public static string BuildEngineMoveAnnouncement(MoveRecord record, GameStatus statusAfter, PieceColor playerColor)
    {
        string baseMove = DescribeMove(record.MovedPiece, record.Move);

        return statusAfter switch
        {
            GameStatus.CheckmateWhiteWins when playerColor == PieceColor.Black => $"{baseMove} Szach-mat! Przeciwnik zwycięża.",
            GameStatus.CheckmateBlackWins when playerColor == PieceColor.White => $"{baseMove} Szach-mat! Przeciwnik zwycięża.",
            GameStatus.Stalemate => $"{baseMove} Pat! Partia kończy się remisem.",
            GameStatus.DrawInsufficientMaterial
                or GameStatus.DrawFiftyMoveRule
                or GameStatus.DrawThreefoldRepetition => $"{baseMove} Remis.",
            GameStatus.Check => $"{baseMove} Szach!",
            _ => baseMove
        };
    }

    public static string? BuildPlayerEventAnnouncement(GameStatus statusAfter, PieceColor playerColor)
    {
        return statusAfter switch
        {
            GameStatus.CheckmateWhiteWins when playerColor == PieceColor.White => "Szach-mat! Zwycięstwo! Chwała zwycięzcy!",
            GameStatus.CheckmateBlackWins when playerColor == PieceColor.Black => "Szach-mat! Zwycięstwo! Chwała zwycięzcy!",
            GameStatus.Stalemate => "Pat! Partia zakończona remisem.",
            GameStatus.DrawInsufficientMaterial
                or GameStatus.DrawFiftyMoveRule
                or GameStatus.DrawThreefoldRepetition => "Remis! Żadna ze stron nie zwyciężyła.",
            GameStatus.Check => "Szach!",
            _ => null
        };
    }

    public static string BuildHintAnnouncement(BoardState board, Move move)
    {
        if (board[move.From] is not { } piece)
            return "Doradca wskazuje ruch na szachownicy.";

        return $"Doradca radzi: {DescribeMove(piece, move)}";
    }

    public static string BuildTestPhrase()
    {
        return "Baczność, rycerzu! Skoczek z gie cztery bije na ef sześć. Szach!";
    }

    private static string DescribeMove(Piece movedPiece, Move move)
    {
        if (move.IsCastlingKingside)
            return "Roszada królewska.";

        if (move.IsCastlingQueenside)
            return "Roszada hetmańska.";

        string pieceName = movedPiece.PolishName;
        string fromSquare = FormatSquareForSpeech(move.From);
        string toSquare = FormatSquareForSpeech(move.To);

        if (move.Promotion.HasValue)
        {
            string promoName = move.Promotion.Value switch
            {
                PieceType.Queen => "hetmana",
                PieceType.Rook => "wieżę",
                PieceType.Bishop => "gońca",
                PieceType.Knight => "skoczka",
                _ => "hetmana"
            };
            return move.IsCapture
                ? $"{pieceName} z {fromSquare} bije na {toSquare}, awans na {promoName}."
                : $"{pieceName} z {fromSquare} na {toSquare}, awans na {promoName}.";
        }

        return move.IsCapture
            ? $"{pieceName} z {fromSquare} bije na {toSquare}."
            : $"{pieceName} z {fromSquare} na {toSquare}.";
    }

    private static string FormatSquareForSpeech(Square square)
    {
        string file = square.FileChar switch
        {
            'a' => "a",
            'b' => "be",
            'c' => "ce",
            'd' => "de",
            'e' => "e",
            'f' => "ef",
            'g' => "gie",
            'h' => "ha",
            _ => square.FileChar.ToString()
        };

        string rank = square.RankChar switch
        {
            '1' => "jeden",
            '2' => "dwa",
            '3' => "trzy",
            '4' => "cztery",
            '5' => "pięć",
            '6' => "sześć",
            '7' => "siedem",
            '8' => "osiem",
            _ => square.RankChar.ToString()
        };

        return $"{file} {rank}";
    }
}