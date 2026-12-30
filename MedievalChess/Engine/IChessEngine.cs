using MedievalChess.Core;
using MedievalChess.Core.Models;

namespace MedievalChess.Engine;

public interface IChessEngine : IAsyncDisposable, IDisposable
{
    bool IsReady { get; }

    Task InitializeAsync(CancellationToken ct = default);

    /// <summary>
    /// Wyznacza ruch komputera dostosowany do wybranego poziomu trudności.
    /// </summary>
    Task<Move?> GetEngineMoveAsync(BoardState board, DifficultyProfile profile, CancellationToken ct = default);

    /// <summary>
    /// Wyznacza mocną podpowiedź dla gracza (niezależnie od osłabienia przeciwnika).
    /// </summary>
    Task<Move?> GetBestHintMoveAsync(BoardState board, CancellationToken ct = default);
}