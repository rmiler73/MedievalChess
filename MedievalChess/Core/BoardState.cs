using System.Text;
using MedievalChess.Core.Models;

namespace MedievalChess.Core;

public sealed class BoardState
{
    public const string InitialFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    private readonly Piece?[,] _squares = new Piece?[8, 8];
    private readonly List<MoveRecord> _history = [];
    private readonly Dictionary<string, int> _positionCounts = new(StringComparer.Ordinal);

    public PieceColor SideToMove { get; private set; } = PieceColor.White;
    public CastlingRights CastlingRights { get; private set; } = CastlingRights.All;
    public Square? EnPassantTarget { get; private set; }
    public int HalfmoveClock { get; private set; }
    public int FullmoveNumber { get; private set; } = 1;

    public IReadOnlyList<MoveRecord> History => _history;

    public BoardState()
    {
        LoadFen(InitialFen);
    }

    public Piece? this[int row, int col]
    {
        get => _squares[row, col];
        private set => _squares[row, col] = value;
    }

    public Piece? this[Square sq]
    {
        get => _squares[sq.Row, sq.Col];
        private set => _squares[sq.Row, sq.Col] = value;
    }

    public void LoadFen(string fen)
    {
        if (string.IsNullOrWhiteSpace(fen))
            throw new ArgumentException("FEN nie może być pusty.", nameof(fen));

        string[] parts = fen.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4)
            throw new ArgumentException($"Nieprawidłowy format FEN: '{fen}'", nameof(fen));

        Array.Clear(_squares);
        _history.Clear();
        _positionCounts.Clear();

        string[] ranks = parts[0].Split('/');
        if (ranks.Length != 8)
            throw new ArgumentException("FEN musi zawierać dokładnie 8 rzędów.", nameof(fen));

        for (int row = 0; row < 8; row++)
        {
            int col = 0;
            foreach (char ch in ranks[row])
            {
                if (char.IsDigit(ch))
                {
                    col += ch - '0';
                }
                else
                {
                    if (col >= 8)
                        throw new ArgumentException($"Za dużo pól w rzędzie {8 - row} FEN.");
                    _squares[row, col] = Piece.FromFenChar(ch);
                    col++;
                }
            }
            if (col != 8)
                throw new ArgumentException($"Nieprawidłowa liczba pól w rzędzie {8 - row} FEN.");
        }

        SideToMove = parts[1] == "b" ? PieceColor.Black : PieceColor.White;

        CastlingRights = CastlingRights.None;
        if (parts[2] != "-")
        {
            if (parts[2].Contains('K')) CastlingRights |= CastlingRights.WhiteKingside;
            if (parts[2].Contains('Q')) CastlingRights |= CastlingRights.WhiteQueenside;
            if (parts[2].Contains('k')) CastlingRights |= CastlingRights.BlackKingside;
            if (parts[2].Contains('q')) CastlingRights |= CastlingRights.BlackQueenside;
        }

        EnPassantTarget = parts[3] == "-" ? null : Square.Parse(parts[3]);
        HalfmoveClock = parts.Length > 4 && int.TryParse(parts[4], out int hmc) ? hmc : 0;
        FullmoveNumber = parts.Length > 5 && int.TryParse(parts[5], out int fmn) ? fmn : 1;

        RecordPositionKey();
    }

    public string ToFen()
    {
        var sb = new StringBuilder(90);
        AppendPositionKey(sb);
        sb.Append(' ').Append(HalfmoveClock).Append(' ').Append(FullmoveNumber);
        return sb.ToString();
    }

    public string GetPositionKey()
    {
        var sb = new StringBuilder(80);
        AppendPositionKey(sb);
        return sb.ToString();
    }

    public int GetCurrentPositionRepetitionCount()
    {
        string key = GetPositionKey();
        return _positionCounts.TryGetValue(key, out int count) ? count : 0;
    }

    public Square FindKing(PieceColor color)
    {
        for (int r = 0; r < 8; r++)
        {
            for (int c = 0; c < 8; c++)
            {
                if (_squares[r, c] is { } p && p.Color == color && p.Type == PieceType.King)
                    return new Square(r, c);
            }
        }
        throw new InvalidOperationException($"Brak króla koloru {color} na planszy.");
    }

    public BoardState Clone()
    {
        var copy = new BoardState();
        Array.Copy(_squares, copy._squares, _squares.Length);
        copy.SideToMove = SideToMove;
        copy.CastlingRights = CastlingRights;
        copy.EnPassantTarget = EnPassantTarget;
        copy.HalfmoveClock = HalfmoveClock;
        copy.FullmoveNumber = FullmoveNumber;

        copy._history.Clear();
        copy._history.AddRange(_history);

        copy._positionCounts.Clear();
        foreach (var kv in _positionCounts)
            copy._positionCounts[kv.Key] = kv.Value;

        return copy;
    }

    /// <summary>
    /// Aplikuje ruch na planszy. Do pełnej gry z walidacją i zapisem SAN używaj MoveGenerator.MakeMove.
    /// </summary>
    public void ApplyMove(Move move, string? san = null, bool recordHistory = true)
    {
        var movingPiece = this[move.From]
            ?? throw new InvalidOperationException($"Brak figury na polu startowym {move.From}.");

        Piece? capturedPiece = this[move.To];
        int moveNumberBefore = FullmoveNumber;
        PieceColor sideBefore = SideToMove;

        // 1. Przesunięcie figury (lub promocja)
        this[move.From] = null;
        this[move.To] = move.Promotion.HasValue
            ? new Piece(movingPiece.Color, move.Promotion.Value)
            : movingPiece;

        // 2. Bicie w przelocie — zdjęcie zbitego piona
        if (move.IsEnPassant)
        {
            var capturedPawnSq = new Square(move.From.Row, move.To.Col);
            capturedPiece = this[capturedPawnSq];
            this[capturedPawnSq] = null;
        }

        // 3. Roszada — przesunięcie wieży
        if (move.IsCastlingKingside)
        {
            int row = move.From.Row;
            this[row, 5] = this[row, 7];
            this[row, 7] = null;
        }
        else if (move.IsCastlingQueenside)
        {
            int row = move.From.Row;
            this[row, 3] = this[row, 0];
            this[row, 0] = null;
        }

        // 4. Aktualizacja praw do roszady (ruch króla, ruch wieży lub zbicie wieży w narożniku)
        UpdateCastlingRights(move, movingPiece);

        // 5. Aktualizacja pola bicia w przelocie (en passant)
        if (movingPiece.Type == PieceType.Pawn && Math.Abs(move.To.Row - move.From.Row) == 2)
        {
            int skippedRow = (move.From.Row + move.To.Row) / 2;
            EnPassantTarget = new Square(skippedRow, move.From.Col);
        }
        else
        {
            EnPassantTarget = null;
        }

        // 6. Zegar 50 ruchów i numer ruchu
        if (movingPiece.Type == PieceType.Pawn || capturedPiece.HasValue)
            HalfmoveClock = 0;
        else
            HalfmoveClock++;

        if (SideToMove == PieceColor.Black)
            FullmoveNumber++;

        SideToMove = SideToMove.Opposite();

        if (recordHistory)
        {
            RecordPositionKey();
            _history.Add(new MoveRecord(
                moveNumberBefore,
                sideBefore,
                move,
                movingPiece,
                capturedPiece,
                san ?? move.ToUci(),
                ToFen()));
        }
    }

    private void UpdateCastlingRights(Move move, Piece movingPiece)
    {
        if (movingPiece.Type == PieceType.King)
        {
            CastlingRights &= movingPiece.Color == PieceColor.White
                ? ~(CastlingRights.WhiteKingside | CastlingRights.WhiteQueenside)
                : ~(CastlingRights.BlackKingside | CastlingRights.BlackQueenside);
        }

        if (move.From == new Square(7, 7) || move.To == new Square(7, 7))
            CastlingRights &= ~CastlingRights.WhiteKingside;
        if (move.From == new Square(7, 0) || move.To == new Square(7, 0))
            CastlingRights &= ~CastlingRights.WhiteQueenside;
        if (move.From == new Square(0, 7) || move.To == new Square(0, 7))
            CastlingRights &= ~CastlingRights.BlackKingside;
        if (move.From == new Square(0, 0) || move.To == new Square(0, 0))
            CastlingRights &= ~CastlingRights.BlackQueenside;
    }

    private void RecordPositionKey()
    {
        string key = GetPositionKey();
        _positionCounts[key] = _positionCounts.TryGetValue(key, out int count) ? count + 1 : 1;
    }

    private void AppendPositionKey(StringBuilder sb)
    {
        for (int r = 0; r < 8; r++)
        {
            int emptyCount = 0;
            for (int c = 0; c < 8; c++)
            {
                if (_squares[r, c] is { } p)
                {
                    if (emptyCount > 0)
                    {
                        sb.Append(emptyCount);
                        emptyCount = 0;
                    }
                    sb.Append(p.ToFenChar());
                }
                else
                {
                    emptyCount++;
                }
            }
            if (emptyCount > 0) sb.Append(emptyCount);
            if (r < 7) sb.Append('/');
        }

        sb.Append(SideToMove == PieceColor.White ? " w " : " b ");

        if (CastlingRights == CastlingRights.None)
        {
            sb.Append('-');
        }
        else
        {
            if (CastlingRights.HasFlag(CastlingRights.WhiteKingside)) sb.Append('K');
            if (CastlingRights.HasFlag(CastlingRights.WhiteQueenside)) sb.Append('Q');
            if (CastlingRights.HasFlag(CastlingRights.BlackKingside)) sb.Append('k');
            if (CastlingRights.HasFlag(CastlingRights.BlackQueenside)) sb.Append('q');
        }

        sb.Append(' ');
        sb.Append(EnPassantTarget.HasValue ? EnPassantTarget.Value.ToAlgebraic() : "-");
    }
}