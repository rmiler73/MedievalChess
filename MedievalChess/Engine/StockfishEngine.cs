using System.Diagnostics;
using System.IO;
using MedievalChess.Core;
using MedievalChess.Core.Models;

namespace MedievalChess.Engine;

public sealed class StockfishEngine : IChessEngine
{
    private readonly string _enginePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private Process? _process;
    private bool _disposed;

    public bool IsReady => _process is { HasExited: false };

    public StockfishEngine(string? customEnginePath = null)
    {
        _enginePath = customEnginePath
            ?? Path.Combine(AppContext.BaseDirectory, "Assets", "Engines", "stockfish.exe");
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (IsReady)
                return;

            if (!File.Exists(_enginePath))
            {
                throw new FileNotFoundException(
                    $"Nie znaleziono pliku silnika Stockfish pod ścieżką: {_enginePath}",
                    _enginePath);
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = _enginePath,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            _process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Nie udało się uruchomić procesu Stockfish.");

            await SendCommandAsync("uci");
            await WaitForTokenAsync("uciok", ct);

            await SendCommandAsync("setoption name Threads value 2");
            await EnsureReadyAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Move?> GetEngineMoveAsync(
        BoardState board,
        DifficultyProfile profile,
        CancellationToken ct = default)
    {
        if (!IsReady)
            await InitializeAsync(ct);

        var legalMoves = MoveGenerator.GetLegalMoves(board);
        if (legalMoves.Count == 0)
            return null;

        if (legalMoves.Count == 1)
            return legalMoves[0];

        await _gate.WaitAsync(ct);
        try
        {
            int multiPv = Math.Clamp(profile.MultiPvCount, 1, legalMoves.Count);

            await SendCommandAsync($"setoption name Skill Level value {Math.Clamp(profile.StockfishSkillLevel, 0, 20)}");
            await SendCommandAsync($"setoption name MultiPV value {multiPv}");
            await EnsureReadyAsync(ct);

            await SendCommandAsync($"position fen {board.ToFen()}");
            await SendCommandAsync($"go depth {profile.SearchDepth} movetime {profile.MoveTimeMs}");

            var (bestMoveUci, pvCandidates) = await ReadSearchResultAsync(ct);
            string? chosenUci = PickMoveForDifficulty(bestMoveUci, pvCandidates, profile);

            if (!string.IsNullOrEmpty(chosenUci))
            {
                var matched = MoveGenerator.FindLegalMoveByUci(board, chosenUci);
                if (matched.HasValue)
                    return matched.Value;
            }

            return legalMoves[Random.Shared.Next(legalMoves.Count)];
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Move?> GetBestHintMoveAsync(BoardState board, CancellationToken ct = default)
    {
        if (!IsReady)
            await InitializeAsync(ct);

        var legalMoves = MoveGenerator.GetLegalMoves(board);
        if (legalMoves.Count == 0)
            return null;

        await _gate.WaitAsync(ct);
        try
        {
            await SendCommandAsync("setoption name Skill Level value 16");
            await SendCommandAsync("setoption name MultiPV value 1");
            await EnsureReadyAsync(ct);

            await SendCommandAsync($"position fen {board.ToFen()}");
            await SendCommandAsync("go depth 12 movetime 600");

            var (bestMoveUci, _) = await ReadSearchResultAsync(ct);
            return string.IsNullOrEmpty(bestMoveUci)
                ? legalMoves[0]
                : MoveGenerator.FindLegalMoveByUci(board, bestMoveUci) ?? legalMoves[0];
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string? PickMoveForDifficulty(
        string? bestMoveUci,
        Dictionary<int, string> pvCandidates,
        DifficultyProfile profile)
    {
        if (profile.BlunderChance <= 0 || pvCandidates.Count <= 1)
            return bestMoveUci;

        if (Random.Shared.NextDouble() >= profile.BlunderChance)
            return bestMoveUci;

        // Odrzucamy najlepszy wariant (indeks 1) i wybieramy słabszy ruch z listy MultiPV
        var weakerMoves = pvCandidates
            .Where(kv => kv.Key >= 2)
            .OrderBy(kv => kv.Key)
            .Select(kv => kv.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (weakerMoves.Count == 0)
            return bestMoveUci;

        // Na poziomie Pazia częściej sięgamy po dolną połowę kandydatów
        if (profile.Level == DifficultyLevel.Page && weakerMoves.Count >= 4)
        {
            int startIndex = weakerMoves.Count / 2;
            return weakerMoves[Random.Shared.Next(startIndex, weakerMoves.Count)];
        }

        return weakerMoves[Random.Shared.Next(weakerMoves.Count)];
    }

    private async Task<(string? BestMove, Dictionary<int, string> PvMoves)> ReadSearchResultAsync(CancellationToken ct)
    {
        var pvMoves = new Dictionary<int, string>();
        string? bestMove = null;

        try
        {
            while (true)
            {
                string? line = await _process!.StandardOutput.ReadLineAsync(ct);
                if (line is null)
                    break;

                if (line.StartsWith("info ", StringComparison.Ordinal))
                {
                    ParseMultiPvLine(line, pvMoves);
                }
                else if (line.StartsWith("bestmove ", StringComparison.Ordinal))
                {
                    string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2 && parts[1] != "(none)")
                        bestMove = parts[1];
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Bezpieczne przerwanie analizy przy anulowaniu (np. restart partii)
            if (IsReady)
                await SendCommandAsync("stop");
            throw;
        }

        return (bestMove, pvMoves);
    }

    private static void ParseMultiPvLine(string line, Dictionary<int, string> pvMoves)
    {
        string[] tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int multiPvIndex = 1;
        string? firstPvMove = null;

        for (int i = 0; i < tokens.Length - 1; i++)
        {
            if (tokens[i] == "multipv" && int.TryParse(tokens[i + 1], out int parsedIdx))
            {
                multiPvIndex = parsedIdx;
            }
            else if (tokens[i] == "pv")
            {
                firstPvMove = tokens[i + 1];
                break;
            }
        }

        if (!string.IsNullOrEmpty(firstPvMove))
            pvMoves[multiPvIndex] = firstPvMove;
    }

    private async Task EnsureReadyAsync(CancellationToken ct)
    {
        await SendCommandAsync("isready");
        await WaitForTokenAsync("readyok", ct);
    }

    private async Task WaitForTokenAsync(string expectedToken, CancellationToken ct)
    {
        while (true)
        {
            string? line = await _process!.StandardOutput.ReadLineAsync(ct);
            if (line is null)
                throw new IOException("Proces Stockfish zakończył działanie nieoczekiwanie.");

            if (line.Trim() == expectedToken)
                return;
        }
    }

    private async Task SendCommandAsync(string command)
    {
        if (_process is null || _process.HasExited)
            throw new InvalidOperationException("Silnik Stockfish nie jest uruchomiony.");

        await _process.StandardInput.WriteLineAsync(command);
        await _process.StandardInput.FlushAsync();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        try
        {
            if (_process is { HasExited: false })
            {
                _process.StandardInput.WriteLine("quit");
                if (!_process.WaitForExit(500))
                    _process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Ignorujemy błędy podczas zamykania aplikacji
        }
        finally
        {
            _process?.Dispose();
            _gate.Dispose();
        }
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}