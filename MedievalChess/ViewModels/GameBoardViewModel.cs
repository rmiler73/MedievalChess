using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MedievalChess.Core;
using MedievalChess.Core.Models;
using MedievalChess.Engine;
using MedievalChess.Views.Styles;

namespace MedievalChess.ViewModels;

public sealed record MovePairItem(int Number, string WhiteSan, string BlackSan);

public sealed record MoveArrowVisual(
    int FromVisualRow,
    int FromVisualCol,
    int ToVisualRow,
    int ToVisualCol,
    bool IsCapture);

public sealed record EngineMoveVisual(
    MoveArrowVisual Arrow,
    ImageSource PieceImage,
    Square? RookFrom,
    int RookFromVisualRow,
    int RookFromVisualCol,
    int RookToVisualRow,
    int RookToVisualCol,
    ImageSource? RookImage);

public sealed partial class GameBoardViewModel : ObservableObject, IDisposable
{
    private readonly IChessEngine _engine;
    private readonly HintService _hintService;
    private readonly PieceSetProvider _pieceSetProvider;

    private BoardState _board = new();
    private Square? _selectedSquare;
    private List<Move> _selectedLegalMoves = [];
    private List<Move>? _pendingPromotionMoves;
    private Move? _activeHintMove;
    private CancellationTokenSource? _turnCts;

    public event Func<EngineMoveVisual, CancellationToken, Task>? EngineMoveAnimationRequested;
    public event Action<EngineMoveVisual>? EngineMoveLandingFlashRequested;
    public event Action<MoveArrowVisual?>? LastMoveArrowChanged;
    public event Action? ClearVisualEffectsRequested;

    public ObservableCollection<BoardSquareViewModel> Squares { get; } = [];
    public ObservableCollection<MovePairItem> MovePairs { get; } = [];

    public IReadOnlyList<DifficultyProfile> DifficultyProfiles { get; } = DifficultyPresets.All;
    public IReadOnlyList<string> AvailablePieceSets { get; }

    [ObservableProperty] private DifficultyProfile _selectedDifficulty;
    [ObservableProperty] private string _selectedPieceSet;
    [ObservableProperty] private bool _playAsWhite = true;
    [ObservableProperty] private bool _playAsBlack;

    [ObservableProperty] private bool _showLegalMoves = true;
    [ObservableProperty] private bool _showThreatenedSquares = true;
    [ObservableProperty] private bool _enableHints = true;
    [ObservableProperty] private bool _allowUndo = true;

    [ObservableProperty] private bool _isInGame;
    [ObservableProperty] private bool _isEndConfirmVisible;

    [ObservableProperty] private string _statusTitle = "Gotów do partii";
    [ObservableProperty] private string _statusMessage = "Wybierz ustawienia i rozpocznij partię.";
    [ObservableProperty] private string _hintMessage = string.Empty;
    [ObservableProperty] private bool _hasHintMessage;

    [ObservableProperty] private bool _isEngineThinking;
    [ObservableProperty] private bool _isPromotionPending;
    [ObservableProperty] private bool _isGameOver;

    public PieceColor PlayerColor => PlayAsWhite ? PieceColor.White : PieceColor.Black;

    public GameBoardViewModel(
        IChessEngine engine,
        HintService hintService,
        PieceSetProvider pieceSetProvider)
    {
        _engine = engine;
        _hintService = hintService;
        _pieceSetProvider = pieceSetProvider;

        AvailablePieceSets = _pieceSetProvider.GetAvailableSets();
        _selectedPieceSet = AvailablePieceSets[0];
        _selectedDifficulty = DifficultyPresets.Get(DifficultyLevel.Page);

        for (int r = 0; r < 8; r++)
        {
            for (int c = 0; c < 8; c++)
                Squares.Add(new BoardSquareViewModel(new Square(r, c)));
        }

        RefreshBoardVisuals();
    }

    public async Task InitializeAsync()
    {
        try
        {
            StatusTitle = "Budzenie silnika...";
            StatusMessage = "Przygotowuję przeciwnika (Stockfish)...";
            await _engine.InitializeAsync();
            UpdateStatusFromBoard();
        }
        catch (Exception ex)
        {
            StatusTitle = "Błąd silnika Stockfish";
            StatusMessage = ex.Message;
        }
    }

    partial void OnSelectedDifficultyChanged(DifficultyProfile value)
    {
        if (value.DefaultHintsEnabled)
        {
            ShowLegalMoves = true;
            EnableHints = true;
        }
        StatusMessage = $"{value.Title}: {value.Subtitle}";
        RefreshBoardVisuals();
    }

    partial void OnSelectedPieceSetChanged(string value) => RefreshBoardVisuals();
    partial void OnShowLegalMovesChanged(bool value) => RefreshBoardVisuals();
    partial void OnShowThreatenedSquaresChanged(bool value) => RefreshBoardVisuals();

    partial void OnPlayAsWhiteChanged(bool value)
    {
        if (value && PlayAsBlack) PlayAsBlack = false;
    }

    partial void OnPlayAsBlackChanged(bool value)
    {
        if (value && PlayAsWhite) PlayAsWhite = false;
    }

    [RelayCommand]
    private async Task NewGameAsync()
    {
        CancelOngoingTurn();
        ClearAllMoveVisuals();

        _board = new BoardState();
        _selectedSquare = null;
        _selectedLegalMoves.Clear();
        _pendingPromotionMoves = null;
        ClearHint();

        IsEngineThinking = false;
        IsPromotionPending = false;
        IsEndConfirmVisible = false;
        IsGameOver = false;
        IsInGame = true;

        RebuildMoveHistory();
        RefreshBoardVisuals();
        UpdateStatusFromBoard();

        if (_board.SideToMove != PlayerColor)
        {
            await ExecuteEngineTurnAsync();
        }
    }

    [RelayCommand]
    private void RequestEndGame()
    {
        if (IsGameOver || _board.History.Count == 0)
        {
            ReturnToMenu();
            return;
        }

        IsEndConfirmVisible = true;
    }

    [RelayCommand]
    private void CancelEndGame()
    {
        IsEndConfirmVisible = false;
    }

    [RelayCommand]
    private void ReturnToMenu()
    {
        CancelOngoingTurn();
        ClearAllMoveVisuals();
        ClearSelection();
        ClearHint();
        _pendingPromotionMoves = null;
        IsPromotionPending = false;
        IsEndConfirmVisible = false;
        IsEngineThinking = false;
        IsInGame = false;
        UpdateStatusFromBoard();
    }

    [RelayCommand]
    private async Task SquareClickAsync(BoardSquareViewModel? squareVm)
    {
        if (squareVm is null || !IsInGame || IsEngineThinking || IsPromotionPending || IsEndConfirmVisible || IsGameOver)
            return;

        if (_board.SideToMove != PlayerColor)
            return;

        Square clicked = squareVm.Position;

        if (_selectedSquare.HasValue)
        {
            var matchingMoves = _selectedLegalMoves.Where(m => m.To == clicked).ToList();
            if (matchingMoves.Count == 1)
            {
                await ExecutePlayerMoveAsync(matchingMoves[0]);
                return;
            }

            if (matchingMoves.Count > 1)
            {
                _pendingPromotionMoves = matchingMoves;
                IsPromotionPending = true;
                return;
            }

            if (_selectedSquare.Value == clicked)
            {
                ClearSelection();
                RefreshBoardVisuals();
                return;
            }
        }

        if (_board[clicked] is { } piece && piece.Color == PlayerColor)
        {
            _selectedSquare = clicked;
            _selectedLegalMoves = MoveGenerator.GetLegalMovesFrom(_board, clicked);
            RefreshBoardVisuals();
        }
        else
        {
            ClearSelection();
            RefreshBoardVisuals();
        }
    }

    [RelayCommand]
    private async Task ChoosePromotionAsync(string? pieceTypeName)
    {
        if (_pendingPromotionMoves is null || !Enum.TryParse<PieceType>(pieceTypeName, out var chosenType))
            return;

        var move = _pendingPromotionMoves.FirstOrDefault(m => m.Promotion == chosenType);
        _pendingPromotionMoves = null;
        IsPromotionPending = false;

        if (move != default)
            await ExecutePlayerMoveAsync(move);
    }

    [RelayCommand]
    private void CancelPromotion()
    {
        _pendingPromotionMoves = null;
        IsPromotionPending = false;
    }

    [RelayCommand]
    private async Task RequestHintAsync()
    {
        if (!EnableHints || !IsInGame || IsEngineThinking || IsEndConfirmVisible || IsGameOver || _board.SideToMove != PlayerColor)
            return;

        CancelOngoingTurn();
        var myCts = new CancellationTokenSource();
        _turnCts = myCts;
        IsEngineThinking = true;

        try
        {
            SetHintMessage("Doradca bada szachownicę...");
            var hint = await _hintService.SuggestMoveAsync(_board, myCts.Token);
            if (hint is not null && !myCts.IsCancellationRequested)
            {
                _activeHintMove = hint.Move;
                SetHintMessage(hint.Description);
                RefreshBoardVisuals();
            }
        }
        catch (OperationCanceledException)
        {
            // Anulowano
        }
        catch (Exception ex)
        {
            SetHintMessage($"Nie udało się wyznaczyć podpowiedzi: {ex.Message}");
        }
        finally
        {
            if (ReferenceEquals(_turnCts, myCts))
                IsEngineThinking = false;
        }
    }

    [RelayCommand]
    private void UndoMove()
    {
        if (!AllowUndo || !IsInGame || IsEngineThinking || IsEndConfirmVisible || _board.History.Count == 0)
            return;

        ClearAllMoveVisuals();

        int movesToRemove = _board.SideToMove == PlayerColor ? 2 : 1;
        int keepCount = Math.Max(0, _board.History.Count - movesToRemove);

        if (PlayerColor == PieceColor.Black && keepCount == 0 && _board.History.Count >= 1)
            keepCount = 1;

        var movesToReplay = _board.History.Take(keepCount).Select(r => r.Move).ToList();
        _board = new BoardState();
        foreach (var move in movesToReplay)
            MoveGenerator.MakeMove(_board, move);

        ClearSelection();
        ClearHint();
        IsGameOver = false;

        RebuildMoveHistory();
        UpdateStatusFromBoard();
        RefreshBoardVisuals();
    }

    private async Task ExecutePlayerMoveAsync(Move move)
    {
        ClearAllMoveVisuals();
        ClearSelection();
        ClearHint();

        MoveGenerator.MakeMove(_board, move);
        RebuildMoveHistory();
        UpdateStatusFromBoard();
        RefreshBoardVisuals();

        if (!IsGameOver && _board.SideToMove != PlayerColor)
        {
            await ExecuteEngineTurnAsync();
        }
    }

    private async Task ExecuteEngineTurnAsync()
    {
        CancelOngoingTurn();
        var myCts = new CancellationTokenSource();
        _turnCts = myCts;
        var ct = myCts.Token;

        IsEngineThinking = true;
        StatusTitle = $"{SelectedDifficulty.Title} myśli...";
        StatusMessage = "Przeciwnik rozważa kolejny ruch.";

        try
        {
            var delayTask = Task.Delay(320, ct);
            var moveTask = _engine.GetEngineMoveAsync(_board, SelectedDifficulty, ct);
            await Task.WhenAll(delayTask, moveTask);

            var engineMove = await moveTask;
            if (!engineMove.HasValue || ct.IsCancellationRequested)
                return;

            Move move = engineMove.Value;
            var visual = BuildEngineMoveVisual(move);

            // Chwilowo ukrywamy figurę (i wieżę przy roszadzie) na polu startowym, żeby nie było podwójnej kopii w trakcie lotu
            var hiddenSquares = new HashSet<Square> { move.From };
            if (visual.RookFrom.HasValue)
                hiddenSquares.Add(visual.RookFrom.Value);

            LastMoveArrowChanged?.Invoke(visual.Arrow);
            RefreshBoardVisuals(hiddenPieceSquares: hiddenSquares, previewFrom: move.From);

            if (EngineMoveAnimationRequested is not null)
                await EngineMoveAnimationRequested.Invoke(visual, ct);

            if (ct.IsCancellationRequested)
                return;

            var record = MoveGenerator.MakeMove(_board, move);
            RebuildMoveHistory();
            UpdateStatusFromBoard(lastEngineRecord: record);
            RefreshBoardVisuals();

            EngineMoveLandingFlashRequested?.Invoke(visual);
        }
        catch (OperationCanceledException)
        {
            // Przerwano np. przez powrót do menu lub nową partię
        }
        catch (Exception ex)
        {
            StatusTitle = "Błąd silnika";
            StatusMessage = ex.Message;
            SetHintMessage($"Błąd silnika: {ex.Message}");
            RefreshBoardVisuals();
        }
        finally
        {
            if (ReferenceEquals(_turnCts, myCts))
                IsEngineThinking = false;
        }
    }

    private EngineMoveVisual BuildEngineMoveVisual(Move move)
    {
        bool flip = !PlayAsWhite;
        int MapRow(int r) => flip ? 7 - r : r;
        int MapCol(int c) => flip ? 7 - c : c;

        var movingPiece = _board[move.From]!.Value;
        ImageSource pieceImage = _pieceSetProvider.GetPieceImage(movingPiece, SelectedPieceSet);

        Square? rookFrom = null;
        int rookFromVr = 0, rookFromVc = 0, rookToVr = 0, rookToVc = 0;
        ImageSource? rookImage = null;

        if (move.IsCastlingKingside || move.IsCastlingQueenside)
        {
            int row = move.From.Row;
            var rFrom = new Square(row, move.IsCastlingKingside ? 7 : 0);
            var rTo = new Square(row, move.IsCastlingKingside ? 5 : 3);
            if (_board[rFrom] is { } rook)
            {
                rookFrom = rFrom;
                rookFromVr = MapRow(rFrom.Row);
                rookFromVc = MapCol(rFrom.Col);
                rookToVr = MapRow(rTo.Row);
                rookToVc = MapCol(rTo.Col);
                rookImage = _pieceSetProvider.GetPieceImage(rook, SelectedPieceSet);
            }
        }

        var arrow = new MoveArrowVisual(
            MapRow(move.From.Row),
            MapCol(move.From.Col),
            MapRow(move.To.Row),
            MapCol(move.To.Col),
            move.IsCapture);

        return new EngineMoveVisual(
            arrow,
            pieceImage,
            rookFrom,
            rookFromVr,
            rookFromVc,
            rookToVr,
            rookToVc,
            rookImage);
    }

    private void UpdateStatusFromBoard(MoveRecord? lastEngineRecord = null)
    {
        GameStatus status = MoveGenerator.GetGameStatus(_board);
        IsGameOver = MoveGenerator.IsGameOver(status);

        switch (status)
        {
            case GameStatus.CheckmateWhiteWins:
                StatusTitle = PlayerColor == PieceColor.White ? "ZWYCIĘSTWO! SZACH-MAT!" : "PORAŻKA — SZACH-MAT";
                StatusMessage = "Białe dały mata i zwyciężyły w bitwie!";
                break;

            case GameStatus.CheckmateBlackWins:
                StatusTitle = PlayerColor == PieceColor.Black ? "ZWYCIĘSTWO! SZACH-MAT!" : "PORAŻKA — SZACH-MAT";
                StatusMessage = "Czarne dały mata i zwyciężyły w bitwie!";
                break;

            case GameStatus.Stalemate:
                StatusTitle = "REMIS — PAT";
                StatusMessage = "Brak legalnych posunięć. Partia zakończona remisem.";
                break;

            case GameStatus.DrawInsufficientMaterial:
                StatusTitle = "REMIS";
                StatusMessage = "Niewystarczający materiał do zamatowania.";
                break;

            case GameStatus.DrawFiftyMoveRule:
                StatusTitle = "REMIS";
                StatusMessage = "Zasada 50 ruchów bez bicia i posunięcia pionem.";
                break;

            case GameStatus.DrawThreefoldRepetition:
                StatusTitle = "REMIS";
                StatusMessage = "Trzykrotne powtórzenie tej samej pozycji.";
                break;

            case GameStatus.Check:
                StatusTitle = _board.SideToMove == PlayerColor ? "SZACH!" : $"SZACH! Tura: {SelectedDifficulty.Title}";
                StatusMessage = lastEngineRecord is not null
                    ? $"{SelectedDifficulty.Title} zagrał {lastEngineRecord.MovedPiece.PolishName} na {lastEngineRecord.Move.To.ToAlgebraic()}."
                    : "Król jest szachowany.";
                break;

            default:
                StatusTitle = _board.SideToMove == PlayerColor
                    ? $"Twoja tura ({(PlayerColor == PieceColor.White ? "Białe" : "Czarne")})"
                    : $"Tura przeciwnika ({SelectedDifficulty.Title})";

                if (_board.History.Count == 0 || !IsInGame)
                    StatusMessage = $"{SelectedDifficulty.Title}: {SelectedDifficulty.Subtitle}";
                else if (lastEngineRecord is not null)
                    StatusMessage = $"{SelectedDifficulty.Title} zagrał: {lastEngineRecord.MovedPiece.PolishName} {lastEngineRecord.Move.From.ToAlgebraic()} → {lastEngineRecord.Move.To.ToAlgebraic()}";
                break;
        }
    }

    private void RefreshBoardVisuals(HashSet<Square>? hiddenPieceSquares = null, Square? previewFrom = null)
    {
        bool flip = !PlayAsWhite;

        var legalTargets = ShowLegalMoves
            ? _selectedLegalMoves.Select(m => m.To).ToHashSet()
            : [];

        var riskyTargets = (ShowLegalMoves && ShowThreatenedSquares && _selectedSquare.HasValue)
            ? _hintService.GetRiskyMoveTargets(_board, _selectedSquare.Value)
            : [];

        var threatenedPlayerSquares = (ShowThreatenedSquares && !IsGameOver && _board.SideToMove == PlayerColor)
            ? _hintService.GetThreatenedPlayerSquares(_board, PlayerColor)
            : [];

        Move? lastMove = _board.History.Count > 0 ? _board.History[^1].Move : null;
        Square? lastFrom = previewFrom ?? lastMove?.From;
        Square? lastTo = previewFrom.HasValue ? null : lastMove?.To;

        Square? checkedKingSq = MoveGenerator.IsInCheck(_board, _board.SideToMove)
            ? _board.FindKing(_board.SideToMove)
            : null;

        for (int vr = 0; vr < 8; vr++)
        {
            for (int vc = 0; vc < 8; vc++)
            {
                int boardRow = flip ? 7 - vr : vr;
                int boardCol = flip ? 7 - vc : vc;
                var sq = new Square(boardRow, boardCol);

                var vm = Squares[vr * 8 + vc];
                vm.Position = sq;
                vm.IsLightSquare = sq.IsLightSquare;
                vm.RankLabel = vc == 0 ? sq.RankChar.ToString() : string.Empty;
                vm.FileLabel = vr == 7 ? sq.FileChar.ToString() : string.Empty;

                var piece = _board[sq];
                bool isHidden = hiddenPieceSquares is not null && hiddenPieceSquares.Contains(sq);
                vm.PieceImage = (piece.HasValue && !isHidden)
                    ? _pieceSetProvider.GetPieceImage(piece.Value, SelectedPieceSet)
                    : null;

                vm.IsSelected = _selectedSquare.HasValue && _selectedSquare.Value == sq;
                vm.IsLastMoveFrom = lastFrom.HasValue && lastFrom.Value == sq;
                vm.IsLastMoveTo = lastTo.HasValue && lastTo.Value == sq;
                vm.IsHintSquare = _activeHintMove.HasValue && (_activeHintMove.Value.From == sq || _activeHintMove.Value.To == sq);
                vm.IsKingInCheck = checkedKingSq.HasValue && checkedKingSq.Value == sq;
                vm.IsThreatened = threatenedPlayerSquares.Contains(sq);

                bool isLegal = legalTargets.Contains(sq);
                bool isRisky = riskyTargets.Contains(sq);
                bool isCapture = isLegal && _selectedLegalMoves.Any(m => m.To == sq && m.IsCapture);

                vm.IsRiskyMoveMarker = isLegal && isRisky;
                vm.IsSafeCaptureMarker = isLegal && isCapture && !isRisky;
                vm.IsSafeMoveMarker = isLegal && !isCapture && !isRisky;
            }
        }
    }

    private void RebuildMoveHistory()
    {
        MovePairs.Clear();
        var history = _board.History;
        for (int i = 0; i < history.Count; i += 2)
        {
            string whiteSan = history[i].San;
            string blackSan = (i + 1 < history.Count) ? history[i + 1].San : string.Empty;
            MovePairs.Add(new MovePairItem(history[i].MoveNumber, whiteSan, blackSan));
        }
    }

    private void ClearAllMoveVisuals()
    {
        LastMoveArrowChanged?.Invoke(null);
        ClearVisualEffectsRequested?.Invoke();
    }

    private void SetHintMessage(string message)
    {
        HintMessage = message;
        HasHintMessage = !string.IsNullOrWhiteSpace(message);
    }

    private void ClearHint()
    {
        _activeHintMove = null;
        HintMessage = string.Empty;
        HasHintMessage = false;
    }

    private void ClearSelection()
    {
        _selectedSquare = null;
        _selectedLegalMoves.Clear();
    }

    private void CancelOngoingTurn()
    {
        if (_turnCts is not null)
        {
            _turnCts.Cancel();
            _turnCts.Dispose();
            _turnCts = null;
        }
    }

    public void Dispose()
    {
        CancelOngoingTurn();
    }
}