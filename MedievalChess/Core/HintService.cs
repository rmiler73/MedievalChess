using MedievalChess.Core.Models;
using MedievalChess.Engine;

namespace MedievalChess.Core;

public sealed record HintSuggestion(Move Move, string Description);

public sealed class HintService
{
    private readonly IChessEngine _engine;

    public HintService(IChessEngine engine)
    {
        _engine = engine;
    }

    /// <summary>
    /// Zwraca pola z figurami gracza, które aktualnie znajdują się pod biciem przeciwnika.
    /// </summary>
    public HashSet<Square> GetThreatenedPlayerSquares(BoardState board, PieceColor playerColor)
    {
        var threatened = new HashSet<Square>();
        PieceColor enemy = playerColor.Opposite();

        for (int r = 0; r < 8; r++)
        {
            for (int c = 0; c < 8; c++)
            {
                if (board[r, c] is { } piece && piece.Color == playerColor)
                {
                    var sq = new Square(r, c);
                    if (MoveGenerator.IsSquareAttacked(board, sq, enemy))
                        threatened.Add(sq);
                }
            }
        }

        return threatened;
    }

    /// <summary>
    /// Dla wybranej figury zwraca legalne pola docelowe, na których po ruchu byłaby ona atakowana.
    /// </summary>
    public HashSet<Square> GetRiskyMoveTargets(BoardState board, Square selectedFrom)
    {
        var risky = new HashSet<Square>();
        if (board[selectedFrom] is not { } movingPiece)
            return risky;

        PieceColor enemy = movingPiece.Color.Opposite();
        var legalMoves = MoveGenerator.GetLegalMovesFrom(board, selectedFrom);

        foreach (var move in legalMoves)
        {
            var testBoard = board.Clone();
            testBoard.ApplyMove(move, recordHistory: false);

            if (MoveGenerator.IsSquareAttacked(testBoard, move.To, enemy))
                risky.Add(move.To);
        }

        return risky;
    }

    /// <summary>
    /// Prosi silnik o optymalny ruch i zwraca czytelną wskazówkę tekstową.
    /// </summary>
    public async Task<HintSuggestion?> SuggestMoveAsync(BoardState board, CancellationToken ct = default)
    {
        var bestMove = await _engine.GetBestHintMoveAsync(board, ct);
        if (!bestMove.HasValue)
            return null;

        Move move = bestMove.Value;
        var piece = board[move.From];
        string description;

        if (move.IsCastlingKingside)
        {
            description = "Podpowiedź: wykonaj krótką roszadę, aby bezpiecznie schronić Króla!";
        }
        else if (move.IsCastlingQueenside)
        {
            description = "Podpowiedź: wykonaj długą roszadę, aby zabezpieczyć Króla i wyprowadzić Wieżę!";
        }
        else if (move.IsCapture && piece.HasValue)
        {
            var targetPiece = move.IsEnPassant
                ? new Piece(piece.Value.Color.Opposite(), PieceType.Pawn)
                : board[move.To];

            string targetName = targetPiece.HasValue ? targetPiece.Value.PolishName.ToLowerInvariant() : "figurę";
            description = $"Podpowiedź: możesz zbić przeciwnika ({targetName}) — ruch {piece.Value.PolishName} z {move.From.ToAlgebraic()} na {move.To.ToAlgebraic()}.";
        }
        else if (piece.HasValue)
        {
            description = $"Podpowiedź: dobrym zagraniem jest {piece.Value.PolishName} z pola {move.From.ToAlgebraic()} na {move.To.ToAlgebraic()}.";
        }
        else
        {
            description = $"Podpowiedź: spróbuj ruchu {move.From.ToAlgebraic()} → {move.To.ToAlgebraic()}.";
        }

        return new HintSuggestion(move, description);
    }
}