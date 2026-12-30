using MedievalChess.Core.Models;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace MedievalChess.Core;

public sealed record PgnMetadata(
    string EventName,
    DateTime PlayedAt,
    string WhitePlayer,
    string BlackPlayer,
    string Result,
    DifficultyLevel Difficulty,
    InputMode InputMode);

public sealed record ParsedPgnGame(
    Dictionary<string, string> Headers,
    IReadOnlyList<MoveRecord> Moves,
    string FinalFen);

public static partial class PgnSerializer
{
    [GeneratedRegex(@"^\[(?<key>\w+)\s+""(?<val>[^""]*)""\]$", RegexOptions.Compiled)]
    private static partial Regex HeaderRegex();

    [GeneratedRegex(@"\{[^}]*\}", RegexOptions.Compiled)]
    private static partial Regex CommentRegex();

    public static string GetResultToken(GameStatus status) => status switch
    {
        GameStatus.CheckmateWhiteWins => "1-0",
        GameStatus.CheckmateBlackWins => "0-1",
        GameStatus.Stalemate
            or GameStatus.DrawInsufficientMaterial
            or GameStatus.DrawFiftyMoveRule
            or GameStatus.DrawThreefoldRepetition => "1/2-1/2",
        _ => "*"
    };

    public static string Export(BoardState board, PgnMetadata metadata)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"[Event \"{EscapeTag(metadata.EventName)}\"]");
        sb.AppendLine("[Site \"MedievalChess\"]");
        sb.AppendLine($"[Date \"{metadata.PlayedAt:yyyy.MM.dd}\"]");
        sb.AppendLine($"[White \"{EscapeTag(metadata.WhitePlayer)}\"]");
        sb.AppendLine($"[Black \"{EscapeTag(metadata.BlackPlayer)}\"]");
        sb.AppendLine($"[Result \"{metadata.Result}\"]");
        sb.AppendLine($"[Difficulty \"{metadata.Difficulty}\"]");
        sb.AppendLine($"[InputMode \"{metadata.InputMode}\"]");
        sb.AppendLine();

        var moves = board.History;
        for (int i = 0; i < moves.Count; i++)
        {
            var rec = moves[i];
            if (rec.Side == PieceColor.White)
            {
                sb.Append(rec.MoveNumber).Append(". ").Append(rec.San).Append(' ');
            }
            else
            {
                if (i == 0)
                    sb.Append(rec.MoveNumber).Append("... ");
                sb.Append(rec.San).Append(' ');
            }
        }

        sb.Append(metadata.Result);
        return sb.ToString().Trim();
    }

    public static ParsedPgnGame Import(string pgnText)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var moveTextBuilder = new StringBuilder();

        using (var reader = new StringReader(pgnText))
        {
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0)
                    continue;

                var match = HeaderRegex().Match(trimmed);
                if (match.Success)
                {
                    headers[match.Groups["key"].Value] = match.Groups["val"].Value;
                }
                else
                {
                    moveTextBuilder.Append(' ').Append(trimmed);
                }
            }
        }

        string cleanedMoves = CommentRegex().Replace(moveTextBuilder.ToString(), " ");
        string[] tokens = cleanedMoves.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

        var board = new BoardState();
        if (headers.TryGetValue("FEN", out string? startFen) && !string.IsNullOrWhiteSpace(startFen))
            board.LoadFen(startFen);

        foreach (string rawToken in tokens)
        {
            if (rawToken is "1-0" or "0-1" or "1/2-1/2" or "*")
                break;

            // Pomijamy same numery ruchów (np. "1.", "12...")
            if (rawToken.EndsWith('.') && char.IsDigit(rawToken[0]))
                continue;

            // Obsługa zapisu bez spacji po kropce, np. "1.e4"
            string san = rawToken;
            int dotIndex = san.LastIndexOf('.');
            if (dotIndex >= 0)
                san = san[(dotIndex + 1)..];

            if (string.IsNullOrWhiteSpace(san))
                continue;

            Move matchedMove = MatchSanToLegalMove(board, san);
            MoveGenerator.MakeMove(board, matchedMove);
        }

        return new ParsedPgnGame(headers, board.History.ToList(), board.ToFen());
    }

    private static Move MatchSanToLegalMove(BoardState board, string rawSan)
    {
        string san = rawSan.Trim().TrimEnd('+', '#', '!', '?');
        var legalMoves = MoveGenerator.GetLegalMoves(board);

        if (san is "O-O" or "0-0")
            return legalMoves.First(m => m.IsCastlingKingside);

        if (san is "O-O-O" or "0-0-0")
            return legalMoves.First(m => m.IsCastlingQueenside);

        PieceType? promotion = null;
        int eqIndex = san.IndexOf('=');
        if (eqIndex >= 0 && eqIndex + 1 < san.Length)
        {
            promotion = CharToPieceType(san[eqIndex + 1]);
            san = san[..eqIndex];
        }

        san = san.Replace("x", string.Empty, StringComparison.Ordinal);

        PieceType pieceType = PieceType.Pawn;
        int startIdx = 0;
        if (san.Length > 0 && san[0] is 'N' or 'B' or 'R' or 'Q' or 'K')
        {
            pieceType = CharToPieceType(san[0]);
            startIdx = 1;
        }

        string remainder = san[startIdx..];
        if (remainder.Length < 2)
            throw new FormatException($"Nieprawidłowy zapis SAN: '{rawSan}'");

        Square target = Square.Parse(remainder[^2..]);
        string disambiguation = remainder[..^2];

        char? fromFile = null;
        char? fromRank = null;
        foreach (char ch in disambiguation)
        {
            if (ch is >= 'a' and <= 'h') fromFile = ch;
            else if (ch is >= '1' and <= '8') fromRank = ch;
        }

        var match = legalMoves.FirstOrDefault(m =>
            m.To == target
            && board[m.From] is { } p && p.Type == pieceType
            && m.Promotion == promotion
            && (!fromFile.HasValue || m.From.FileChar == fromFile.Value)
            && (!fromRank.HasValue || m.From.RankChar == fromRank.Value));

        if (match == default && !legalMoves.Contains(match))
            throw new InvalidOperationException($"Nie dopasowano ruchu SAN '{rawSan}' w pozycji {board.ToFen()}");

        return match;
    }

    private static PieceType CharToPieceType(char c) => char.ToUpperInvariant(c) switch
    {
        'N' => PieceType.Knight,
        'B' => PieceType.Bishop,
        'R' => PieceType.Rook,
        'Q' => PieceType.Queen,
        'K' => PieceType.King,
        _ => PieceType.Pawn
    };

    private static string EscapeTag(string value) =>
        value.Replace("\"", "'", StringComparison.Ordinal);
}