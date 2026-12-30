using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using MedievalChess.Core.Models;

namespace MedievalChess.Persistence;

public sealed class SqliteGameRepository : IGameRepository, IDisposable
{
    private readonly string _connectionString;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _initialized;

    public string DatabasePath { get; }

    public SqliteGameRepository(string? customDatabasePath = null)
    {
        DatabasePath = customDatabasePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MedievalChess",
            "games.db");

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 3
        }.ToString();
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        if (_initialized)
            return;

        await _initLock.WaitAsync(ct);
        try
        {
            if (_initialized)
                return;

            string? dir = Path.GetDirectoryName(DatabasePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            await using var conn = new SqliteConnection(_connectionString);
            await conn.OpenAsync(ct);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS Games (
                    Id          INTEGER PRIMARY KEY AUTOINCREMENT,
                    PlayedAt    TEXT    NOT NULL,
                    WhitePlayer TEXT    NOT NULL,
                    BlackPlayer TEXT    NOT NULL,
                    PlayerColor TEXT    NOT NULL,
                    Difficulty  TEXT    NOT NULL,
                    InputMode   TEXT    NOT NULL,
                    Result      TEXT    NOT NULL,
                    Status      TEXT    NOT NULL,
                    PlyCount    INTEGER NOT NULL,
                    Pgn         TEXT    NOT NULL
                );
                """;
            await cmd.ExecuteNonQueryAsync(ct);

            _initialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task<long> SaveAsync(SavedGameRecord record, CancellationToken ct = default)
    {
        await InitializeAsync(ct);

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);

        if (record.Id.HasValue)
        {
            await using var updateCmd = conn.CreateCommand();
            updateCmd.CommandText = """
                UPDATE Games
                SET PlayedAt    = $playedAt,
                    WhitePlayer = $whitePlayer,
                    BlackPlayer = $blackPlayer,
                    PlayerColor = $playerColor,
                    Difficulty  = $difficulty,
                    InputMode   = $inputMode,
                    Result      = $result,
                    Status      = $status,
                    PlyCount    = $plyCount,
                    Pgn         = $pgn
                WHERE Id = $id;
                """;
            updateCmd.Parameters.AddWithValue("$id", record.Id.Value);
            BindRecordParameters(updateCmd, record);

            int affected = await updateCmd.ExecuteNonQueryAsync(ct);
            if (affected > 0)
                return record.Id.Value;
        }

        await using var insertCmd = conn.CreateCommand();
        insertCmd.CommandText = """
            INSERT INTO Games (
                PlayedAt, WhitePlayer, BlackPlayer, PlayerColor,
                Difficulty, InputMode, Result, Status, PlyCount, Pgn
            )
            VALUES (
                $playedAt, $whitePlayer, $blackPlayer, $playerColor,
                $difficulty, $inputMode, $result, $status, $plyCount, $pgn
            );
            SELECT last_insert_rowid();
            """;
        BindRecordParameters(insertCmd, record);

        object? scalar = await insertCmd.ExecuteScalarAsync(ct);
        return Convert.ToInt64(scalar, CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<SavedGameRecord>> GetAllAsync(CancellationToken ct = default)
    {
        await InitializeAsync(ct);

        var games = new List<SavedGameRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, PlayedAt, WhitePlayer, BlackPlayer, PlayerColor,
                   Difficulty, InputMode, Result, Status, PlyCount, Pgn
            FROM Games
            ORDER BY Id DESC;
            """;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            games.Add(MapRecord(reader));

        return games;
    }

    public async Task<SavedGameRecord?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        await InitializeAsync(ct);

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, PlayedAt, WhitePlayer, BlackPlayer, PlayerColor,
                   Difficulty, InputMode, Result, Status, PlyCount, Pgn
            FROM Games
            WHERE Id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? MapRecord(reader) : null;
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        await InitializeAsync(ct);

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Games WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static void BindRecordParameters(SqliteCommand cmd, SavedGameRecord record)
    {
        cmd.Parameters.AddWithValue("$playedAt", record.PlayedAt.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$whitePlayer", record.WhitePlayer);
        cmd.Parameters.AddWithValue("$blackPlayer", record.BlackPlayer);
        cmd.Parameters.AddWithValue("$playerColor", record.PlayerColor.ToString());
        cmd.Parameters.AddWithValue("$difficulty", record.Difficulty.ToString());
        cmd.Parameters.AddWithValue("$inputMode", record.InputMode.ToString());
        cmd.Parameters.AddWithValue("$result", record.Result);
        cmd.Parameters.AddWithValue("$status", record.Status.ToString());
        cmd.Parameters.AddWithValue("$plyCount", record.PlyCount);
        cmd.Parameters.AddWithValue("$pgn", record.Pgn);
    }

    private static SavedGameRecord MapRecord(SqliteDataReader reader)
    {
        long id = reader.GetInt64(0);
        DateTime playedAt = DateTime.TryParse(
            reader.GetString(1),
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var dt)
            ? dt
            : DateTime.Now;

        string whitePlayer = reader.GetString(2);
        string blackPlayer = reader.GetString(3);
        var playerColor = Enum.TryParse<PieceColor>(reader.GetString(4), out var pc) ? pc : PieceColor.White;
        var difficulty = Enum.TryParse<DifficultyLevel>(reader.GetString(5), out var dl) ? dl : DifficultyLevel.Page;
        var inputMode = Enum.TryParse<InputMode>(reader.GetString(6), out var im) ? im : InputMode.ScreenBoard;
        string result = reader.GetString(7);
        var status = Enum.TryParse<GameStatus>(reader.GetString(8), out var st) ? st : GameStatus.InProgress;
        int plyCount = reader.GetInt32(9);
        string pgn = reader.GetString(10);

        return new SavedGameRecord(
            id, playedAt, whitePlayer, blackPlayer, playerColor,
            difficulty, inputMode, result, status, plyCount, pgn);
    }

    public void Dispose()
    {
        _initLock.Dispose();
    }
}