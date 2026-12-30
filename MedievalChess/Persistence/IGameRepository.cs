using MedievalChess.Core.Models;

namespace MedievalChess.Persistence;

public sealed record SavedGameRecord(
    long? Id,
    DateTime PlayedAt,
    string WhitePlayer,
    string BlackPlayer,
    PieceColor PlayerColor,
    DifficultyLevel Difficulty,
    InputMode InputMode,
    string Result,
    GameStatus Status,
    int PlyCount,
    string Pgn)
{
    public int FullMoves => (PlyCount + 1) / 2;

    public string ResultDisplay => Status switch
    {
        GameStatus.CheckmateWhiteWins => PlayerColor == PieceColor.White ? "Wygrana" : "Porażka",
        GameStatus.CheckmateBlackWins => PlayerColor == PieceColor.Black ? "Wygrana" : "Porażka",
        GameStatus.Stalemate
            or GameStatus.DrawInsufficientMaterial
            or GameStatus.DrawFiftyMoveRule
            or GameStatus.DrawThreefoldRepetition => "Remis",
        _ => "Przerwana"
    };
}

public interface IGameRepository
{
    string DatabasePath { get; }

    Task InitializeAsync(CancellationToken ct = default);
    Task<long> SaveAsync(SavedGameRecord record, CancellationToken ct = default);
    Task<IReadOnlyList<SavedGameRecord>> GetAllAsync(CancellationToken ct = default);
    Task<SavedGameRecord?> GetByIdAsync(long id, CancellationToken ct = default);
    Task DeleteAsync(long id, CancellationToken ct = default);
}