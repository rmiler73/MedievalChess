using System.Text;
using MedievalChess.Core.Models;

namespace MedievalChess.Core;

public static class MoveGenerator
{
    private static readonly (int dr, int dc)[] KnightOffsets =
    [
        (-2, -1), (-2, 1), (-1, -2), (-1, 2),
        (1, -2), (1, 2), (2, -1), (2, 1)
    ];

    private static readonly (int dr, int dc)[] KingOffsets =
    [
        (-1, -1), (-1, 0), (-1, 1),
        (0, -1),           (0, 1),
        (1, -1),  (1, 0),  (1, 1)
    ];

    private static readonly (int dr, int dc)[] RookDirections = [(-1, 0), (1, 0), (0, -1), (0, 1)];
    private static readonly (int dr, int dc)[] BishopDirections = [(-1, -1), (-1, 1), (1, -1), (1, 1)];
    private static readonly PieceType[] PromotionTypes = [PieceType.Queen, PieceType.Rook, PieceType.Bishop, PieceType.Knight];

    public static List<Move> GetLegalMoves(BoardState board)
    {
        var pseudoMoves = GeneratePseudoLegalMoves(board, board.SideToMove);
        var legalMoves = new List<Move>(pseudoMoves.Count);

        foreach (var move in pseudoMoves)
        {
            var testBoard = board.Clone();
            testBoard.ApplyMove(move, recordHistory: false);

            if (!IsInCheck(testBoard, board.SideToMove))
                legalMoves.Add(move);
        }

        return legalMoves;
    }

    public static List<Move> GetLegalMovesFrom(BoardState board, Square from)
    {
        return GetLegalMoves(board).Where(m => m.From == from).ToList();
    }

    /// <summary>
    /// Znajduje legalny ruch odpowiadający zapisowi UCI (np. "e2e4" lub "e7e8q").
    /// </summary>
    public static Move? FindLegalMoveByUci(BoardState board, string uci)
    {
        if (string.IsNullOrWhiteSpace(uci))
            return null;

        string normalized = uci.Trim().ToLowerInvariant();
        return GetLegalMoves(board).FirstOrDefault(m => m.ToUci() == normalized);
    }

    /// <summary>
    /// Wykonuje legalny ruch na planszy, wyliczając wcześniej pełną notację SAN (łącznie z '+' i '#').
    /// </summary>
    public static MoveRecord MakeMove(BoardState board, Move move)
    {
        var allLegal = GetLegalMoves(board);
        if (!allLegal.Contains(move))
            throw new InvalidOperationException($"Nielegalny ruch: {move.ToUci()}");

        string san = FormatSan(board, move, allLegal);
        board.ApplyMove(move, san, recordHistory: true);
        return board.History[^1];
    }

    public static bool IsInCheck(BoardState board, PieceColor color)
    {
        Square kingSq = board.FindKing(color);
        return IsSquareAttacked(board, kingSq, color.Opposite());
    }

    public static bool IsSquareAttacked(BoardState board, Square target, PieceColor byColor)
    {
        // 1. Atak pionów
        int pawnSourceRow = byColor == PieceColor.White ? target.Row + 1 : target.Row - 1;
        if (pawnSourceRow is >= 0 and < 8)
        {
            if (target.Col > 0 && board[pawnSourceRow, target.Col - 1] is { } leftPawn
                && leftPawn.Color == byColor && leftPawn.Type == PieceType.Pawn)
                return true;

            if (target.Col < 7 && board[pawnSourceRow, target.Col + 1] is { } rightPawn
                && rightPawn.Color == byColor && rightPawn.Type == PieceType.Pawn)
                return true;
        }

        // 2. Atak skoczków
        foreach (var (dr, dc) in KnightOffsets)
        {
            int r = target.Row + dr;
            int c = target.Col + dc;
            if (r is >= 0 and < 8 && c is >= 0 and < 8
                && board[r, c] is { } p && p.Color == byColor && p.Type == PieceType.Knight)
                return true;
        }

        // 3. Atak króla
        foreach (var (dr, dc) in KingOffsets)
        {
            int r = target.Row + dr;
            int c = target.Col + dc;
            if (r is >= 0 and < 8 && c is >= 0 and < 8
                && board[r, c] is { } p && p.Color == byColor && p.Type == PieceType.King)
                return true;
        }

        // 4. Atak w pionie i poziomie (Wieża / Hetman)
        foreach (var (dr, dc) in RookDirections)
        {
            if (IsRayAttacked(board, target, dr, dc, byColor, PieceType.Rook, PieceType.Queen))
                return true;
        }

        // 5. Atak po przekątnych (Goniec / Hetman)
        foreach (var (dr, dc) in BishopDirections)
        {
            if (IsRayAttacked(board, target, dr, dc, byColor, PieceType.Bishop, PieceType.Queen))
                return true;
        }

        return false;
    }

    public static GameStatus GetGameStatus(BoardState board)
    {
        var legalMoves = GetLegalMoves(board);
        bool inCheck = IsInCheck(board, board.SideToMove);

        if (legalMoves.Count == 0)
        {
            if (!inCheck)
                return GameStatus.Stalemate;

            return board.SideToMove == PieceColor.White
                ? GameStatus.CheckmateBlackWins
                : GameStatus.CheckmateWhiteWins;
        }

        if (IsInsufficientMaterial(board))
            return GameStatus.DrawInsufficientMaterial;

        if (board.HalfmoveClock >= 100)
            return GameStatus.DrawFiftyMoveRule;

        if (board.GetCurrentPositionRepetitionCount() >= 3)
            return GameStatus.DrawThreefoldRepetition;

        return inCheck ? GameStatus.Check : GameStatus.InProgress;
    }

    public static bool IsGameOver(GameStatus status) =>
        status is not GameStatus.InProgress and not GameStatus.Check;

    private static List<Move> GeneratePseudoLegalMoves(BoardState board, PieceColor side)
    {
        var moves = new List<Move>(48);

        for (int r = 0; r < 8; r++)
        {
            for (int c = 0; c < 8; c++)
            {
                if (board[r, c] is not { } piece || piece.Color != side)
                    continue;

                var from = new Square(r, c);
                switch (piece.Type)
                {
                    case PieceType.Pawn:
                        AddPawnMoves(board, from, side, moves);
                        break;
                    case PieceType.Knight:
                        AddStepMoves(board, from, side, KnightOffsets, moves);
                        break;
                    case PieceType.Bishop:
                        AddSlidingMoves(board, from, side, BishopDirections, moves);
                        break;
                    case PieceType.Rook:
                        AddSlidingMoves(board, from, side, RookDirections, moves);
                        break;
                    case PieceType.Queen:
                        AddSlidingMoves(board, from, side, RookDirections, moves);
                        AddSlidingMoves(board, from, side, BishopDirections, moves);
                        break;
                    case PieceType.King:
                        AddStepMoves(board, from, side, KingOffsets, moves);
                        AddCastlingMoves(board, from, side, moves);
                        break;
                }
            }
        }

        return moves;
    }

    private static void AddPawnMoves(BoardState board, Square from, PieceColor side, List<Move> moves)
    {
        int dir = side == PieceColor.White ? -1 : 1;
        int startRow = side == PieceColor.White ? 6 : 1;
        int promotionRow = side == PieceColor.White ? 0 : 7;

        int oneStepRow = from.Row + dir;
        if (oneStepRow is >= 0 and < 8 && board[oneStepRow, from.Col] is null)
        {
            AddPawnMoveWithOptionalPromotion(from, new Square(oneStepRow, from.Col), false, promotionRow, moves);

            int twoStepRow = from.Row + 2 * dir;
            if (from.Row == startRow && board[twoStepRow, from.Col] is null)
            {
                moves.Add(new Move(from, new Square(twoStepRow, from.Col)));
            }
        }

        foreach (int dc in new[] { -1, 1 })
        {
            int targetCol = from.Col + dc;
            if (oneStepRow is < 0 or >= 8 || targetCol is < 0 or >= 8)
                continue;

            var target = new Square(oneStepRow, targetCol);
            if (board[target] is { } occupant && occupant.Color != side)
            {
                AddPawnMoveWithOptionalPromotion(from, target, true, promotionRow, moves);
            }
            else if (board.EnPassantTarget.HasValue && board.EnPassantTarget.Value == target)
            {
                moves.Add(new Move(from, target, IsCapture: true, IsEnPassant: true));
            }
        }
    }

    private static void AddPawnMoveWithOptionalPromotion(
        Square from, Square to, bool isCapture, int promotionRow, List<Move> moves)
    {
        if (to.Row == promotionRow)
        {
            foreach (var promo in PromotionTypes)
                moves.Add(new Move(from, to, Promotion: promo, IsCapture: isCapture));
        }
        else
        {
            moves.Add(new Move(from, to, IsCapture: isCapture));
        }
    }

    private static void AddStepMoves(
        BoardState board, Square from, PieceColor side, (int dr, int dc)[] offsets, List<Move> moves)
    {
        foreach (var (dr, dc) in offsets)
        {
            int r = from.Row + dr;
            int c = from.Col + dc;
            if (r is < 0 or >= 8 || c is < 0 or >= 8)
                continue;

            var occupant = board[r, c];
            if (occupant is null)
                moves.Add(new Move(from, new Square(r, c)));
            else if (occupant.Value.Color != side)
                moves.Add(new Move(from, new Square(r, c), IsCapture: true));
        }
    }

    private static void AddSlidingMoves(
        BoardState board, Square from, PieceColor side, (int dr, int dc)[] directions, List<Move> moves)
    {
        foreach (var (dr, dc) in directions)
        {
            int r = from.Row + dr;
            int c = from.Col + dc;

            while (r is >= 0 and < 8 && c is >= 0 and < 8)
            {
                var occupant = board[r, c];
                if (occupant is null)
                {
                    moves.Add(new Move(from, new Square(r, c)));
                }
                else
                {
                    if (occupant.Value.Color != side)
                        moves.Add(new Move(from, new Square(r, c), IsCapture: true));
                    break;
                }

                r += dr;
                c += dc;
            }
        }
    }

    private static void AddCastlingMoves(BoardState board, Square kingSq, PieceColor side, List<Move> moves)
    {
        int row = side == PieceColor.White ? 7 : 0;
        if (kingSq != new Square(row, 4))
            return;

        PieceColor enemy = side.Opposite();
        if (IsSquareAttacked(board, kingSq, enemy))
            return;

        // Roszada krótka (O-O)
        var kingSideFlag = side == PieceColor.White ? CastlingRights.WhiteKingside : CastlingRights.BlackKingside;
        if (board.CastlingRights.HasFlag(kingSideFlag)
            && board[row, 7] is { } hRook && hRook.Color == side && hRook.Type == PieceType.Rook
            && board[row, 5] is null && board[row, 6] is null
            && !IsSquareAttacked(board, new Square(row, 5), enemy)
            && !IsSquareAttacked(board, new Square(row, 6), enemy))
        {
            moves.Add(new Move(kingSq, new Square(row, 6), IsCastlingKingside: true));
        }

        // Roszada długa (O-O-O)
        var queenSideFlag = side == PieceColor.White ? CastlingRights.WhiteQueenside : CastlingRights.BlackQueenside;
        if (board.CastlingRights.HasFlag(queenSideFlag)
            && board[row, 0] is { } aRook && aRook.Color == side && aRook.Type == PieceType.Rook
            && board[row, 1] is null && board[row, 2] is null && board[row, 3] is null
            && !IsSquareAttacked(board, new Square(row, 3), enemy)
            && !IsSquareAttacked(board, new Square(row, 2), enemy))
        {
            moves.Add(new Move(kingSq, new Square(row, 2), IsCastlingQueenside: true));
        }
    }

    private static bool IsRayAttacked(
        BoardState board, Square target, int dr, int dc, PieceColor byColor, PieceType typeA, PieceType typeB)
    {
        int r = target.Row + dr;
        int c = target.Col + dc;

        while (r is >= 0 and < 8 && c is >= 0 and < 8)
        {
            if (board[r, c] is { } p)
                return p.Color == byColor && (p.Type == typeA || p.Type == typeB);

            r += dr;
            c += dc;
        }
        return false;
    }

    private static bool IsInsufficientMaterial(BoardState board)
    {
        var minors = new List<(Piece piece, Square sq)>();

        for (int r = 0; r < 8; r++)
        {
            for (int c = 0; c < 8; c++)
            {
                if (board[r, c] is not { } p || p.Type == PieceType.King)
                    continue;

                if (p.Type is PieceType.Pawn or PieceType.Rook or PieceType.Queen)
                    return false;

                minors.Add((p, new Square(r, c)));
            }
        }

        // K vs K, K+B vs K, K+N vs K
        if (minors.Count <= 1)
            return true;

        // K+B vs K+B na polach tego samego koloru
        if (minors.Count == 2
            && minors[0].piece.Type == PieceType.Bishop
            && minors[1].piece.Type == PieceType.Bishop
            && minors[0].piece.Color != minors[1].piece.Color
            && minors[0].sq.IsLightSquare == minors[1].sq.IsLightSquare)
            return true;

        return false;
    }

    private static string FormatSan(BoardState boardBefore, Move move, List<Move> allLegalMoves)
    {
        var sb = new StringBuilder(8);
        var movingPiece = boardBefore[move.From]!.Value;

        if (move.IsCastlingKingside)
        {
            sb.Append("O-O");
        }
        else if (move.IsCastlingQueenside)
        {
            sb.Append("O-O-O");
        }
        else
        {
            if (movingPiece.Type != PieceType.Pawn)
            {
                sb.Append(movingPiece.TypeLetter);

                // Ujednoznacznienie (np. Nbd2 lub R1e2), gdy dwie identyczne figury mogą wejść na to samo pole
                var ambiguous = allLegalMoves
                    .Where(m => m.To == move.To
                                && m.From != move.From
                                && boardBefore[m.From] == movingPiece)
                    .ToList();

                if (ambiguous.Count > 0)
                {
                    bool sameFile = ambiguous.Any(m => m.From.Col == move.From.Col);
                    bool sameRank = ambiguous.Any(m => m.From.Row == move.From.Row);

                    if (!sameFile)
                        sb.Append(move.From.FileChar);
                    else if (!sameRank)
                        sb.Append(move.From.RankChar);
                    else
                        sb.Append(move.From.ToAlgebraic());
                }
            }
            else if (move.IsCapture)
            {
                sb.Append(move.From.FileChar);
            }

            if (move.IsCapture)
                sb.Append('x');

            sb.Append(move.To.ToAlgebraic());

            if (move.Promotion.HasValue)
            {
                sb.Append('=');
                sb.Append(new Piece(movingPiece.Color, move.Promotion.Value).TypeLetter);
            }
        }

        // Sprawdzenie, czy ruch daje szach (+) lub mat (#)
        var after = boardBefore.Clone();
        after.ApplyMove(move, recordHistory: false);

        if (IsInCheck(after, after.SideToMove))
        {
            bool hasReply = GetLegalMoves(after).Count > 0;
            sb.Append(hasReply ? '+' : '#');
        }

        return sb.ToString();
    }
}