using System.Collections.ObjectModel;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MedievalChess.Audio;
using MedievalChess.Core;
using MedievalChess.Core.Models;
using MedievalChess.Engine;
using MedievalChess.Persistence;
using MedievalChess.Views.Styles;

namespace MedievalChess.ViewModels;

public sealed class SavedGameListItem
{
    public SavedGameRecord Record { get; }
    public string DateDisplay { get; }
    public string DifficultyTitle { get; }
    public string ColorDisplay { get; }
    public string ResultDisplay { get; }
    public string MovesDisplay { get; }
    public string MatchupDisplay { get; }

    public SavedGameListItem(SavedGameRecord record)
    {
        Record = record;
        DateDisplay = record.PlayedAt.ToString("dd.MM.yyyy  HH:mm");
        DifficultyTitle = DifficultyPresets.Get(record.Difficulty).Title;
        ColorDisplay = record.PlayerColor == PieceColor.White ? "Białe" : "Czarne";
        ResultDisplay = record.ResultDisplay;
        MovesDisplay = $"{record.FullMoves} ruch.";
        MatchupDisplay = $"{record.WhitePlayer} vs {record.BlackPlayer}";
    }
}

public sealed partial class ReplayMovePairItem : ObservableObject
{
    public int Number { get; }
    public string WhiteSan { get; }
    public int WhitePlyIndex { get; }
    public string BlackSan { get; }
    public int BlackPlyIndex { get; }
    public bool HasBlackMove => BlackPlyIndex > 0;

    [ObservableProperty] private bool _isWhiteCurrent;
    [ObservableProperty] private bool _isBlackCurrent;

    public ReplayMovePairItem(int number, string whiteSan, int whitePlyIndex, string blackSan, int blackPlyIndex)
    {
        Number = number;
        WhiteSan = whiteSan;
        WhitePlyIndex = whitePlyIndex;
        BlackSan = blackSan;
        BlackPlyIndex = blackPlyIndex;
    }
}

public sealed record AutoPlaySpeedOption(string Label, int IntervalMs)
{
    public override string ToString() => Label;
}

public sealed record ReplayMoveAnimationVisual(
    MoveArrowVisual Arrow,
    ImageSource PieceImage,
    bool HasRookMove,
    int RookFromVisualRow,
    int RookFromVisualCol,
    int RookToVisualRow,
    int RookToVisualCol,
    ImageSource? RookImage);

public sealed partial class ReplayViewModel : ObservableObject, IDisposable
{
    private readonly IGameRepository _gameRepository;
    private readonly PieceSetProvider _pieceSetProvider;
    private readonly ISoundEffectService _soundEffects;
    private readonly DispatcherTimer _autoPlayTimer;

    private string _activePieceSet = PieceSetProvider.MedievalSetName;
    private List<BoardState> _snapshots = [];
    private List<MoveRecord> _moves = [];
    private CancellationTokenSource? _animCts;
    private ReplayMovePairItem? _lastHighlightedPair;

    private bool _suppressPlyChanged;
    private int _targetPly;

    public event Action? CloseRequested;
    public event Func<ReplayMoveAnimationVisual, CancellationToken, Task>? MoveAnimationRequested;
    public event Action<MoveArrowVisual?>? MoveArrowChanged;
    public event Action? ClearVisualEffectsRequested;
    public event Action<ReplayMovePairItem>? CurrentMovePairChanged;

    public ObservableCollection<SavedGameListItem> SavedGames { get; } = [];
    public ObservableCollection<BoardSquareViewModel> Squares { get; } = [];
    public ObservableCollection<ReplayMovePairItem> MovePairs { get; } = [];

    public IReadOnlyList<AutoPlaySpeedOption> SpeedOptions { get; } =
    [
        new("Wolno (2 s)", 2000),
        new("Normalnie (1,2 s)", 1200),
        new("Szybko (0,7 s)", 700)
    ];

    [ObservableProperty] private SavedGameListItem? _selectedGame;
    [ObservableProperty] private AutoPlaySpeedOption _selectedSpeed;
    [ObservableProperty] private bool _isBoardFlipped;
    [ObservableProperty] private bool _isAutoPlaying;
    [ObservableProperty] private bool _isDeleteConfirmVisible;
    [ObservableProperty] private bool _isLoading;

    [ObservableProperty] private int _currentPly;
    [ObservableProperty] private int _totalPlies;

    [ObservableProperty] private string _selectedGameHeader = "Wybierz partię z listy";
    [ObservableProperty] private string _selectedGameSubheader = string.Empty;
    [ObservableProperty] private string _moveSummaryText = "Brak załadowanej partii";
    [ObservableProperty] private string _feedbackMessage = string.Empty;
    [ObservableProperty] private bool _hasFeedbackMessage;

    public bool HasSelectedGame => SelectedGame is not null;
    public bool HasGames => SavedGames.Count > 0;
    public bool HasNoGames => !HasGames;
    public bool CanStepBackward => HasSelectedGame && _targetPly > 0;
    public bool CanStepForward => HasSelectedGame && _targetPly < TotalPlies;
    public string AutoPlayButtonText => IsAutoPlaying ? "⏸ Pauza" : "▶ Graj";
    public string PlyProgressText => $"{CurrentPly} / {TotalPlies}";

    public ReplayViewModel(
        IGameRepository gameRepository,
        PieceSetProvider pieceSetProvider,
        ISoundEffectService soundEffects)
    {
        _gameRepository = gameRepository;
        _pieceSetProvider = pieceSetProvider;
        _soundEffects = soundEffects;
        _selectedSpeed = SpeedOptions[1];

        _autoPlayTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(_selectedSpeed.IntervalMs)
        };
        _autoPlayTimer.Tick += OnAutoPlayTick;

        for (int r = 0; r < 8; r++)
        {
            for (int c = 0; c < 8; c++)
                Squares.Add(new BoardSquareViewModel(new Square(r, c)));
        }

        _snapshots.Add(new BoardState());
        RefreshBoardVisuals();
    }

    public async Task OpenAsync(string pieceSetName)
    {
        _activePieceSet = pieceSetName;
        IsDeleteConfirmVisible = false;
        ClearFeedback();
        StopAutoPlay();
        CancelAnimation();

        await LoadGamesAsync();
    }

    partial void OnSelectedGameChanged(SavedGameListItem? value)
    {
        OnPropertyChanged(nameof(HasSelectedGame));
        ClearFeedback();
        IsDeleteConfirmVisible = false;
        LoadSelectedGame(value);
        NotifyNavigationProperties();
    }

    partial void OnSelectedSpeedChanged(AutoPlaySpeedOption value)
    {
        _autoPlayTimer.Interval = TimeSpan.FromMilliseconds(value.IntervalMs);
    }

    partial void OnIsAutoPlayingChanged(bool value)
    {
        OnPropertyChanged(nameof(AutoPlayButtonText));
    }

    partial void OnCurrentPlyChanged(int value)
    {
        OnPropertyChanged(nameof(PlyProgressText));
        if (_suppressPlyChanged)
            return;

        StopAutoPlay();
        JumpImmediate(value);
    }

    partial void OnTotalPliesChanged(int value)
    {
        OnPropertyChanged(nameof(PlyProgressText));
        NotifyNavigationProperties();
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        long? previousId = SelectedGame?.Record.Id;
        await LoadGamesAsync(previousId);
    }

    [RelayCommand]
    private void GoToStart()
    {
        StopAutoPlay();
        JumpImmediate(0);
    }

    [RelayCommand]
    private void PreviousMove()
    {
        StopAutoPlay();
        if (_targetPly <= 0)
            return;

        JumpImmediate(_targetPly - 1);
    }

    [RelayCommand]
    private async Task NextMoveAsync()
    {
        StopAutoPlay();
        await StepForwardAnimatedAsync();
    }

    [RelayCommand]
    private void GoToEnd()
    {
        StopAutoPlay();
        JumpImmediate(_moves.Count);
    }

    [RelayCommand]
    private async Task ToggleAutoPlayAsync()
    {
        if (!HasSelectedGame || _moves.Count == 0)
            return;

        if (IsAutoPlaying)
        {
            StopAutoPlay();
            return;
        }

        if (_targetPly >= _moves.Count)
            JumpImmediate(0);

        IsAutoPlaying = true;
        _autoPlayTimer.Start();
        await StepForwardAnimatedAsync();
    }

    [RelayCommand]
    private void JumpToPly(int plyIndex)
    {
        StopAutoPlay();
        JumpImmediate(plyIndex);
    }

    [RelayCommand]
    private void ToggleFlipBoard()
    {
        IsBoardFlipped = !IsBoardFlipped;
        CancelAnimation();
        SetCurrentPlyInternal(_targetPly);
        RefreshBoardVisuals();
        UpdateArrowForCurrentPly();
    }

    [RelayCommand]
    private void RequestDeleteGame()
    {
        if (SelectedGame?.Record.Id is null)
            return;

        StopAutoPlay();
        IsDeleteConfirmVisible = true;
    }

    [RelayCommand]
    private void CancelDeleteGame()
    {
        IsDeleteConfirmVisible = false;
    }

    [RelayCommand]
    private async Task ConfirmDeleteGameAsync()
    {
        if (SelectedGame?.Record.Id is not long gameId)
        {
            IsDeleteConfirmVisible = false;
            return;
        }

        try
        {
            await _gameRepository.DeleteAsync(gameId);
            int removedIndex = SavedGames.IndexOf(SelectedGame);
            SavedGames.Remove(SelectedGame);
            IsDeleteConfirmVisible = false;

            OnPropertyChanged(nameof(HasGames));
            OnPropertyChanged(nameof(HasNoGames));

            if (SavedGames.Count > 0)
            {
                int nextIdx = Math.Clamp(removedIndex, 0, SavedGames.Count - 1);
                SelectedGame = SavedGames[nextIdx];
            }
            else
            {
                SelectedGame = null;
            }

            SetFeedback("Partia została usunięta z archiwum.");
        }
        catch (Exception ex)
        {
            IsDeleteConfirmVisible = false;
            SetFeedback($"Nie udało się usunąć partii: {ex.Message}");
        }
    }

    [RelayCommand]
    private void Close()
    {
        StopAutoPlay();
        CancelAnimation();
        IsDeleteConfirmVisible = false;
        ClearVisualEffectsRequested?.Invoke();
        CloseRequested?.Invoke();
    }

    public void NotifyExportSuccess(string fileName)
    {
        SetFeedback($"Zapisano plik PGN: {fileName}");
    }

    public void NotifyExportError(string message)
    {
        SetFeedback($"Błąd eksportu PGN: {message}");
    }

    private async Task LoadGamesAsync(long? preferredGameId = null)
    {
        IsLoading = true;
        try
        {
            var records = await _gameRepository.GetAllAsync();
            SavedGames.Clear();
            foreach (var rec in records)
                SavedGames.Add(new SavedGameListItem(rec));

            OnPropertyChanged(nameof(HasGames));
            OnPropertyChanged(nameof(HasNoGames));

            if (SavedGames.Count == 0)
            {
                SelectedGame = null;
                return;
            }

            SavedGameListItem? toSelect = preferredGameId.HasValue
                ? SavedGames.FirstOrDefault(g => g.Record.Id == preferredGameId.Value)
                : null;

            SelectedGame = toSelect ?? SavedGames[0];
        }
        catch (Exception ex)
        {
            SetFeedback($"Nie udało się wczytać archiwum: {ex.Message}");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void LoadSelectedGame(SavedGameListItem? item)
    {
        StopAutoPlay();
        CancelAnimation();
        ClearVisualEffectsRequested?.Invoke();
        MoveArrowChanged?.Invoke(null);

        _snapshots.Clear();
        _moves.Clear();
        MovePairs.Clear();
        _lastHighlightedPair = null;

        if (item is null)
        {
            _snapshots.Add(new BoardState());
            _targetPly = 0;
            SetCurrentPlyInternal(0);
            TotalPlies = 0;
            SelectedGameHeader = "Wybierz partię z listy";
            SelectedGameSubheader = string.Empty;
            MoveSummaryText = "Brak zapisanych partii do wyświetlenia.";
            RefreshBoardVisuals();
            return;
        }

        try
        {
            ParsedPgnGame parsed = PgnSerializer.Import(item.Record.Pgn);
            var startBoard = new BoardState();
            if (parsed.Headers.TryGetValue("FEN", out string? startFen) && !string.IsNullOrWhiteSpace(startFen))
                startBoard.LoadFen(startFen);

            _snapshots.Add(startBoard);
            foreach (var moveRecord in parsed.Moves)
            {
                _moves.Add(moveRecord);
                var snap = new BoardState();
                snap.LoadFen(moveRecord.FenAfter);
                _snapshots.Add(snap);
            }

            for (int i = 0; i < _moves.Count; i += 2)
            {
                int moveNum = _moves[i].MoveNumber;
                string whiteSan = _moves[i].San;
                int whitePly = i + 1;
                string blackSan = (i + 1 < _moves.Count) ? _moves[i + 1].San : string.Empty;
                int blackPly = (i + 1 < _moves.Count) ? i + 2 : 0;

                MovePairs.Add(new ReplayMovePairItem(moveNum, whiteSan, whitePly, blackSan, blackPly));
            }

            IsBoardFlipped = item.Record.PlayerColor == PieceColor.Black;
            SelectedGameHeader = $"{item.MatchupDisplay}";
            SelectedGameSubheader = $"{item.DateDisplay}  •  {item.ResultDisplay} ({item.Record.Result})  •  Poziom: {item.DifficultyTitle}";

            _targetPly = 0;
            SetCurrentPlyInternal(0);
            TotalPlies = _moves.Count;

            UpdateMoveSummary();
            RefreshBoardVisuals();
            UpdateMovePairHighlight();
        }
        catch (Exception ex)
        {
            _snapshots.Add(new BoardState());
            _targetPly = 0;
            SetCurrentPlyInternal(0);
            TotalPlies = 0;
            SelectedGameHeader = "Nie udało się odczytać partii";
            SelectedGameSubheader = string.Empty;
            MoveSummaryText = $"Błąd zapisu PGN: {ex.Message}";
            RefreshBoardVisuals();
        }
    }

    private async void OnAutoPlayTick(object? sender, EventArgs e)
    {
        if (!IsAutoPlaying || _targetPly >= _moves.Count)
        {
            StopAutoPlay();
            return;
        }

        await StepForwardAnimatedAsync();
    }

    private void JumpImmediate(int plyIndex)
    {
        if (_snapshots.Count == 0)
            return;

        int clamped = Math.Clamp(plyIndex, 0, _moves.Count);
        CancelAnimation();

        _targetPly = clamped;
        SetCurrentPlyInternal(clamped);

        UpdateMoveSummary();
        RefreshBoardVisuals();
        UpdateArrowForCurrentPly();
        UpdateMovePairHighlight();
        NotifyNavigationProperties();
    }

    private async Task StepForwardAnimatedAsync()
    {
        if (_targetPly >= _moves.Count)
        {
            StopAutoPlay();
            return;
        }

        int fromPly = _targetPly;
        int toPly = fromPly + 1;
        MoveRecord moveRecord = _moves[toPly - 1];
        BoardState boardBefore = _snapshots[fromPly];

        CancelAnimation();
        var myCts = new CancellationTokenSource();
        _animCts = myCts;
        _targetPly = toPly;
        NotifyNavigationProperties();

        var visual = BuildMoveAnimationVisual(boardBefore, moveRecord);
        var hiddenSquares = new HashSet<Square> { moveRecord.Move.From };
        if (moveRecord.Move.IsCastlingKingside || moveRecord.Move.IsCastlingQueenside)
        {
            int row = moveRecord.Move.From.Row;
            hiddenSquares.Add(new Square(row, moveRecord.Move.IsCastlingKingside ? 7 : 0));
        }

        RefreshBoardVisuals(overrideBoard: boardBefore, overrideLastMove: moveRecord.Move, hiddenPieceSquares: hiddenSquares);
        MoveArrowChanged?.Invoke(visual.Arrow);

        try
        {
            if (MoveAnimationRequested is not null)
                await MoveAnimationRequested.Invoke(visual, myCts.Token);

            if (myCts.IsCancellationRequested)
                return;

            SetCurrentPlyInternal(toPly);
            UpdateMoveSummary();
            RefreshBoardVisuals();
            UpdateMovePairHighlight();
            NotifyNavigationProperties();

            BoardState boardAfter = _snapshots[toPly];
            GameStatus statusAfter = MoveGenerator.GetGameStatus(boardAfter);
            PieceColor playerColor = SelectedGame?.Record.PlayerColor ?? PieceColor.White;
            _soundEffects.PlayForMove(moveRecord, statusAfter, playerColor);

            if (toPly >= _moves.Count)
                StopAutoPlay();
        }
        catch (OperationCanceledException)
        {
            // Anulowano przez kolejny krok, skok suwakiem lub zamknięcie odtwarzacza
        }
        finally
        {
            if (ReferenceEquals(_animCts, myCts))
            {
                _animCts.Dispose();
                _animCts = null;
            }
        }
    }

    private ReplayMoveAnimationVisual BuildMoveAnimationVisual(BoardState boardBefore, MoveRecord moveRecord)
    {
        Move move = moveRecord.Move;
        int MapRow(int r) => IsBoardFlipped ? 7 - r : r;
        int MapCol(int c) => IsBoardFlipped ? 7 - c : c;

        ImageSource pieceImage = _pieceSetProvider.GetPieceImage(moveRecord.MovedPiece, _activePieceSet);

        bool hasRook = false;
        int rookFromVr = 0, rookFromVc = 0, rookToVr = 0, rookToVc = 0;
        ImageSource? rookImage = null;

        if (move.IsCastlingKingside || move.IsCastlingQueenside)
        {
            int row = move.From.Row;
            var rFrom = new Square(row, move.IsCastlingKingside ? 7 : 0);
            var rTo = new Square(row, move.IsCastlingKingside ? 5 : 3);
            if (boardBefore[rFrom] is { } rook)
            {
                hasRook = true;
                rookFromVr = MapRow(rFrom.Row);
                rookFromVc = MapCol(rFrom.Col);
                rookToVr = MapRow(rTo.Row);
                rookToVc = MapCol(rTo.Col);
                rookImage = _pieceSetProvider.GetPieceImage(rook, _activePieceSet);
            }
        }

        var arrow = new MoveArrowVisual(
            MapRow(move.From.Row),
            MapCol(move.From.Col),
            MapRow(move.To.Row),
            MapCol(move.To.Col),
            move.IsCapture);

        return new ReplayMoveAnimationVisual(
            arrow, pieceImage, hasRook,
            rookFromVr, rookFromVc, rookToVr, rookToVc, rookImage);
    }

    private void RefreshBoardVisuals(
        BoardState? overrideBoard = null,
        Move? overrideLastMove = null,
        HashSet<Square>? hiddenPieceSquares = null)
    {
        BoardState board = overrideBoard ?? _snapshots[Math.Clamp(CurrentPly, 0, _snapshots.Count - 1)];
        Move? lastMove = overrideLastMove ?? (CurrentPly > 0 && CurrentPly <= _moves.Count ? _moves[CurrentPly - 1].Move : null);

        Square? checkedKingSq = MoveGenerator.IsInCheck(board, board.SideToMove)
            ? board.FindKing(board.SideToMove)
            : null;

        for (int vr = 0; vr < 8; vr++)
        {
            for (int vc = 0; vc < 8; vc++)
            {
                int boardRow = IsBoardFlipped ? 7 - vr : vr;
                int boardCol = IsBoardFlipped ? 7 - vc : vc;
                var sq = new Square(boardRow, boardCol);

                var vm = Squares[vr * 8 + vc];
                vm.Position = sq;
                vm.IsLightSquare = sq.IsLightSquare;
                vm.RankLabel = vc == 0 ? sq.RankChar.ToString() : string.Empty;
                vm.FileLabel = vr == 7 ? sq.FileChar.ToString() : string.Empty;

                var piece = board[sq];
                bool isHidden = hiddenPieceSquares is not null && hiddenPieceSquares.Contains(sq);
                vm.PieceImage = (piece.HasValue && !isHidden)
                    ? _pieceSetProvider.GetPieceImage(piece.Value, _activePieceSet)
                    : null;

                vm.IsSelected = false;
                vm.IsSafeMoveMarker = false;
                vm.IsSafeCaptureMarker = false;
                vm.IsRiskyMoveMarker = false;
                vm.IsThreatened = false;
                vm.IsHintSquare = false;
                vm.IsLastMoveFrom = lastMove.HasValue && lastMove.Value.From == sq;
                vm.IsLastMoveTo = lastMove.HasValue && lastMove.Value.To == sq;
                vm.IsKingInCheck = checkedKingSq.HasValue && checkedKingSq.Value == sq;
            }
        }
    }

    private void UpdateArrowForCurrentPly()
    {
        if (CurrentPly <= 0 || CurrentPly > _moves.Count)
        {
            MoveArrowChanged?.Invoke(null);
            return;
        }

        Move move = _moves[CurrentPly - 1].Move;
        int MapRow(int r) => IsBoardFlipped ? 7 - r : r;
        int MapCol(int c) => IsBoardFlipped ? 7 - c : c;

        MoveArrowChanged?.Invoke(new MoveArrowVisual(
            MapRow(move.From.Row),
            MapCol(move.From.Col),
            MapRow(move.To.Row),
            MapCol(move.To.Col),
            move.IsCapture));
    }

    private void UpdateMoveSummary()
    {
        if (_moves.Count == 0)
        {
            MoveSummaryText = "Partia nie zawiera ruchów.";
            return;
        }

        if (CurrentPly == 0)
        {
            MoveSummaryText = "Pozycja początkowa";
            return;
        }

        var rec = _moves[CurrentPly - 1];
        string sideLabel = rec.Side == PieceColor.White ? "Białe" : "Czarne";
        MoveSummaryText = $"{rec.MoveNumber}. {sideLabel}: {rec.MovedPiece.PolishName} {rec.Move.From.ToAlgebraic()} → {rec.Move.To.ToAlgebraic()} ({rec.San})";
    }

    private void UpdateMovePairHighlight()
    {
        if (_lastHighlightedPair is not null)
        {
            _lastHighlightedPair.IsWhiteCurrent = false;
            _lastHighlightedPair.IsBlackCurrent = false;
            _lastHighlightedPair = null;
        }

        if (CurrentPly <= 0)
            return;

        int pairIndex = (CurrentPly - 1) / 2;
        if (pairIndex < 0 || pairIndex >= MovePairs.Count)
            return;

        var pair = MovePairs[pairIndex];
        if (CurrentPly % 2 == 1)
            pair.IsWhiteCurrent = true;
        else
            pair.IsBlackCurrent = true;

        _lastHighlightedPair = pair;
        CurrentMovePairChanged?.Invoke(pair);
    }

    private void SetCurrentPlyInternal(int ply)
    {
        _suppressPlyChanged = true;
        CurrentPly = ply;
        _suppressPlyChanged = false;
    }

    private void NotifyNavigationProperties()
    {
        OnPropertyChanged(nameof(CanStepBackward));
        OnPropertyChanged(nameof(CanStepForward));
    }

    private void StopAutoPlay()
    {
        if (_autoPlayTimer.IsEnabled)
            _autoPlayTimer.Stop();

        IsAutoPlaying = false;
    }

    private void CancelAnimation()
    {
        if (_animCts is not null)
        {
            _animCts.Cancel();
            _animCts.Dispose();
            _animCts = null;
        }
        ClearVisualEffectsRequested?.Invoke();
    }

    private void SetFeedback(string message)
    {
        FeedbackMessage = message;
        HasFeedbackMessage = !string.IsNullOrWhiteSpace(message);
    }

    private void ClearFeedback()
    {
        FeedbackMessage = string.Empty;
        HasFeedbackMessage = false;
    }

    public void Dispose()
    {
        StopAutoPlay();
        CancelAnimation();
    }
}