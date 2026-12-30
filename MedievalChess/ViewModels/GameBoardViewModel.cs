using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MedievalChess.Audio;
using MedievalChess.Core;
using MedievalChess.Core.Models;
using MedievalChess.Engine;
using MedievalChess.Persistence;
using MedievalChess.Views.Styles;

namespace MedievalChess.ViewModels;

public sealed record MovePairItem(int Number, string WhiteSan, string BlackSan);

public sealed record TtsProviderOption(string Id, string Label, string VoiceHint)
{
    public override string ToString() => Label;
}

public sealed record MusicSourceOption(string Id, string Label, string Hint)
{
    public override string ToString() => Label;
}

public sealed record MoveArrowVisual(
    int FromVisualRow,
    int FromVisualCol,
    int ToVisualRow,
    int ToVisualCol,
    bool IsCapture);

public sealed record EngineMoveVisual(
    MoveArrowVisual Arrow,
    Piece MovingPiece,
    ImageSource PieceImage,
    Square? RookFrom,
    Piece? RookPiece,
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
    private readonly IGameRepository _gameRepository;
    private readonly SettingsService _settingsService;
    private readonly ISoundEffectService _soundEffects;
    private readonly IVoiceAnnouncer _voiceAnnouncer;
    private readonly ITitleMusicService _titleMusic;
    private readonly GameSettings _settings;

    private BoardState _board = new();
    private Square? _selectedSquare;
    private List<Move> _selectedLegalMoves = [];
    private List<Move>? _pendingPromotionMoves;
    private Move? _activeHintMove;
    private CancellationTokenSource? _turnCts;

    private long? _savedGameId;
    private bool _currentGameSaved;
    private DateTime _gameStartedAt = DateTime.Now;

    public event Action? BoardStateVisualsUpdated;
    public event Func<CancellationToken, Task>? BoardSetupAnimationRequested;
    public event Func<EngineMoveVisual, CancellationToken, Task>? EngineMoveAnimationRequested;
    public event Action<EngineMoveVisual>? EngineMoveLandingFlashRequested;
    public event Action<MoveArrowVisual?>? LastMoveArrowChanged;
    public event Action? ClearVisualEffectsRequested;

    public ObservableCollection<BoardSquareViewModel> Squares { get; } = [];
    public ObservableCollection<MovePairItem> MovePairs { get; } = [];

    public IReadOnlyList<DifficultyProfile> DifficultyProfiles { get; } = DifficultyPresets.All;
    public string SelectedPieceSet => PieceSetProvider.MedievalSetName;

    public ImageSource? WhiteKingPreview { get; }
    public ImageSource? BlackKingPreview { get; }

    public IReadOnlyList<MusicSourceOption> TitleMusicSources { get; } =
    [
        new(TitleMusicService.SourceAncientFm, "Ancient FM — Średniowiecze i Renesans (Radio)", "Radio internetowe non-profit bez reklam: lutnie, harfy, muzyka dawna."),
        new(TitleMusicService.SourceRadioRivendell, "Radio Rivendell — Fantasy i folk (Radio)", "Instrumentalne utwory średniowieczne, celtyckie i fantasy."),
        new(TitleMusicService.SourceLocalFile, "Plik lokalny (Assets\\Audio\\title_music.mp3)", "Odtwarza w pętli Twój własny plik MP3/WAV bez dostępu do internetu."),
        new(TitleMusicService.SourceCustomUrl, "Własny adres radia (URL)", "Wklej poniżej bezpośredni adres strumienia MP3/AAC.")
    ];

    public IReadOnlyList<TtsProviderOption> TtsProviders { get; } =
    [
        new(VoiceAnnouncerService.ProviderPiper, "Piper AI — Polski męski (Offline + Cache)", "Lokalny głos AI (pl_PL-darkman-medium) bez internetu i bez klucza API."),
        new(VoiceAnnouncerService.ProviderOffline, "Wbudowany głos Windows (Offline)", "Używa zainstalowanego głosu polskiego Windows (bez klucza API)."),
        new(VoiceAnnouncerService.ProviderOpenAi, "OpenAI TTS (Online + Cache)", "Głos np. onyx, ash, fable (puste = onyx)."),
        new(VoiceAnnouncerService.ProviderElevenLabs, "ElevenLabs (Online + Cache)", "Wklej Voice ID z panelu ElevenLabs (puste = domyślny głos)."),
        new(VoiceAnnouncerService.ProviderAzure, "Azure Speech (Online + Cache)", "Np. pl-PL-MarekNeural lub pl-PL-ZofiaNeural (puste = Marek).")
    ];

    [ObservableProperty] private DifficultyProfile _selectedDifficulty;
    [ObservableProperty] private bool _playAsWhite;
    [ObservableProperty] private bool _playAsBlack;

    [ObservableProperty] private bool _showLegalMoves;
    [ObservableProperty] private bool _showThreatenedSquares;
    [ObservableProperty] private bool _enableHints;
    [ObservableProperty] private bool _allowUndo;

    [ObservableProperty] private bool _soundEffectsEnabled;
    [ObservableProperty] private bool _voiceAnnouncerEnabled;
    [ObservableProperty] private bool _titleMusicEnabled;
    [ObservableProperty] private MusicSourceOption _selectedTitleMusicSource;
    [ObservableProperty] private string _customTitleMusicUrl;
    [ObservableProperty] private int _masterVolumePercent;
    [ObservableProperty] private TtsProviderOption _selectedTtsProvider;
    [ObservableProperty] private string _ttsApiKey;
    [ObservableProperty] private string _ttsVoiceId;
    [ObservableProperty] private string _ttsRegion;

    [ObservableProperty] private bool _isOptionsOpen;
    [ObservableProperty] private bool _isExitConfirmOpen;
    [ObservableProperty] private bool _isTestingVoice;
    [ObservableProperty] private string _audioStatusMessage = string.Empty;
    [ObservableProperty] private bool _hasAudioStatusMessage;

    [ObservableProperty] private bool _hasEngineError;
    [ObservableProperty] private string _engineErrorMessage = string.Empty;

    [ObservableProperty] private bool _isInGame;
    [ObservableProperty] private bool _isColorSelectionPending;
    [ObservableProperty] private bool _isSettingUpBoard;
    [ObservableProperty] private bool _isEndConfirmVisible;

    [ObservableProperty] private string _statusTitle = "Gotów do partii";
    [ObservableProperty] private string _statusMessage = "Wybierz ustawienia i rozpocznij partię.";
    [ObservableProperty] private string _hintMessage = string.Empty;
    [ObservableProperty] private bool _hasHintMessage;

    [ObservableProperty] private bool _isEngineThinking;
    [ObservableProperty] private bool _isPromotionPending;
    [ObservableProperty] private bool _isGameOver;

    public PieceColor PlayerColor => PlayAsWhite ? PieceColor.White : PieceColor.Black;
    public bool IsBoardUiVisible => !IsColorSelectionPending;
    public bool IsCustomMusicUrlSelected => SelectedTitleMusicSource.Id == TitleMusicService.SourceCustomUrl;
    public string TitleMusicHint => SelectedTitleMusicSource.Hint;
    public bool IsOnlineTtsSelected => SelectedTtsProvider.Id is VoiceAnnouncerService.ProviderOpenAi
        or VoiceAnnouncerService.ProviderElevenLabs
        or VoiceAnnouncerService.ProviderAzure;
    public bool IsAzureTtsSelected => SelectedTtsProvider.Id == VoiceAnnouncerService.ProviderAzure;
    public string TtsVoiceHint => SelectedTtsProvider.VoiceHint;
    public string VolumeDisplayText => $"{MasterVolumePercent}%";

    public GameBoardViewModel(
        IChessEngine engine,
        HintService hintService,
        PieceSetProvider pieceSetProvider,
        IGameRepository gameRepository,
        SettingsService settingsService,
        ISoundEffectService soundEffects,
        IVoiceAnnouncer voiceAnnouncer,
        ITitleMusicService titleMusic)
    {
        _engine = engine;
        _hintService = hintService;
        _pieceSetProvider = pieceSetProvider;
        _gameRepository = gameRepository;
        _settingsService = settingsService;
        _soundEffects = soundEffects;
        _voiceAnnouncer = voiceAnnouncer;
        _titleMusic = titleMusic;

        _settings = _settingsService.Load();

        _selectedDifficulty = DifficultyPresets.Get(_settings.Difficulty);
        _playAsWhite = _settings.PlayerColor == PieceColor.White;
        _playAsBlack = _settings.PlayerColor == PieceColor.Black;
        _showLegalMoves = _settings.ShowLegalMoves;
        _showThreatenedSquares = _settings.ShowThreatenedSquares;
        _enableHints = _settings.EnableHints;
        _allowUndo = _settings.AllowUndo;

        _soundEffectsEnabled = _settings.SoundEffectsEnabled;
        _voiceAnnouncerEnabled = _settings.VoiceAnnouncerEnabled;
        _titleMusicEnabled = _settings.TitleMusicEnabled;
        _selectedTitleMusicSource = TitleMusicSources.FirstOrDefault(s =>
                                        s.Id.Equals(_settings.TitleMusicSource, StringComparison.OrdinalIgnoreCase))
                                    ?? TitleMusicSources[0];
        _customTitleMusicUrl = _settings.CustomTitleMusicUrl ?? string.Empty;
        _masterVolumePercent = Math.Clamp((int)Math.Round(_settings.Volume * 100.0), 0, 100);
        _selectedTtsProvider = TtsProviders.FirstOrDefault(p =>
                                   p.Id.Equals(_settings.TtsProvider, StringComparison.OrdinalIgnoreCase))
                               ?? TtsProviders[0];
        _ttsApiKey = _settings.TtsApiKey ?? string.Empty;
        _ttsVoiceId = _settings.TtsVoiceId ?? string.Empty;
        _ttsRegion = string.IsNullOrWhiteSpace(_settings.TtsRegion) ? "westeurope" : _settings.TtsRegion;

        ApplyAudioSettings();

        WhiteKingPreview = FindKingPreview(PieceColor.White);
        BlackKingPreview = FindKingPreview(PieceColor.Black);

        for (int r = 0; r < 8; r++)
        {
            for (int c = 0; c < 8; c++)
                Squares.Add(new BoardSquareViewModel(new Square(r, c)));
        }

        RefreshBoardVisuals();
    }

    private ImageSource? FindKingPreview(PieceColor color)
    {
        for (int r = 0; r < 8; r++)
        {
            for (int c = 0; c < 8; c++)
            {
                if (_board[new Square(r, c)] is { } piece && piece.Color == color && piece.Type == PieceType.King)
                    return _pieceSetProvider.GetPieceImage(piece, SelectedPieceSet);
            }
        }

        return null;
    }

    public void SetTitleScreenActive(bool isActive)
    {
        _titleMusic.SetMenuActive(isActive);
    }

    public async Task InitializeAsync()
    {
        try
        {
            await _gameRepository.InitializeAsync();
        }
        catch (Exception ex)
        {
            SetHintMessage($"Archiwum niedostępne: {ex.Message}");
        }

        try
        {
            HasEngineError = false;
            EngineErrorMessage = string.Empty;
            StatusTitle = "Budzenie silnika...";
            StatusMessage = "Przygotowuję przeciwnika (Stockfish)...";
            await _engine.InitializeAsync();
            UpdateStatusFromBoard();
        }
        catch (Exception ex)
        {
            StatusTitle = "Błąd silnika Stockfish";
            StatusMessage = ex.Message;
            EngineErrorMessage = $"Błąd silnika Stockfish: {ex.Message}";
            HasEngineError = true;
        }
    }

    partial void OnIsColorSelectionPendingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsBoardUiVisible));
    }

    partial void OnSelectedDifficultyChanged(DifficultyProfile value)
    {
        if (value.DefaultHintsEnabled)
        {
            ShowLegalMoves = true;
            EnableHints = true;
        }
        StatusMessage = $"{value.Title}: {value.Subtitle}";
        SaveCurrentSettings();
        RefreshBoardVisuals();
    }

    partial void OnShowLegalMovesChanged(bool value)
    {
        SaveCurrentSettings();
        RefreshBoardVisuals();
    }

    partial void OnShowThreatenedSquaresChanged(bool value)
    {
        SaveCurrentSettings();
        RefreshBoardVisuals();
    }

    partial void OnEnableHintsChanged(bool value) => SaveCurrentSettings();
    partial void OnAllowUndoChanged(bool value) => SaveCurrentSettings();

    partial void OnSoundEffectsEnabledChanged(bool value)
    {
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnVoiceAnnouncerEnabledChanged(bool value)
    {
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnTitleMusicEnabledChanged(bool value)
    {
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnSelectedTitleMusicSourceChanged(MusicSourceOption value)
    {
        OnPropertyChanged(nameof(IsCustomMusicUrlSelected));
        OnPropertyChanged(nameof(TitleMusicHint));
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnCustomTitleMusicUrlChanged(string value)
    {
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnMasterVolumePercentChanged(int value)
    {
        OnPropertyChanged(nameof(VolumeDisplayText));
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnSelectedTtsProviderChanged(TtsProviderOption value)
    {
        OnPropertyChanged(nameof(IsOnlineTtsSelected));
        OnPropertyChanged(nameof(IsAzureTtsSelected));
        OnPropertyChanged(nameof(TtsVoiceHint));
        ClearAudioStatus();
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnTtsApiKeyChanged(string value)
    {
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnTtsVoiceIdChanged(string value)
    {
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnTtsRegionChanged(string value)
    {
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnPlayAsWhiteChanged(bool value)
    {
        if (value && PlayAsBlack) PlayAsBlack = false;
        OnPropertyChanged(nameof(PlayerColor));
        SaveCurrentSettings();
    }

    partial void OnPlayAsBlackChanged(bool value)
    {
        if (value && PlayAsWhite) PlayAsWhite = false;
        OnPropertyChanged(nameof(PlayerColor));
        SaveCurrentSettings();
    }

    [RelayCommand]
    private void OpenOptions()
    {
        _soundEffects.Play(SoundEffectType.UiClick);
        ClearAudioStatus();
        IsExitConfirmOpen = false;
        IsOptionsOpen = true;
    }

    [RelayCommand]
    private void CloseOptions()
    {
        _soundEffects.Play(SoundEffectType.UiClick);
        _voiceAnnouncer.Stop();
        _titleMusic.SetDucked(false);
        IsOptionsOpen = false;
    }

    [RelayCommand]
    private void RequestExit()
    {
        _soundEffects.Play(SoundEffectType.UiClick);
        IsOptionsOpen = false;
        IsExitConfirmOpen = true;
    }

    [RelayCommand]
    private void CancelExit()
    {
        _soundEffects.Play(SoundEffectType.UiClick);
        IsExitConfirmOpen = false;
    }

    [RelayCommand]
    private async Task TestVoiceAsync()
    {
        if (IsTestingVoice)
            return;

        IsTestingVoice = true;
        _titleMusic.SetDucked(true);
        SetAudioStatus("Przygotowuję próbkę głosu...");

        try
        {
            SaveCurrentSettings();
            ApplyAudioSettings();
            _soundEffects.Play(SoundEffectType.UiClick);

            var result = await _voiceAnnouncer.TestVoiceAsync(MedievalPhraseBuilder.BuildTestPhrase());
            SetAudioStatus(result.Message);
            _ = RestoreMusicVolumeAfterDelayAsync(4200);
        }
        finally
        {
            IsTestingVoice = false;
        }
    }

    private async Task RestoreMusicVolumeAfterDelayAsync(int delayMs)
    {
        await Task.Delay(delayMs);
        if (!IsTestingVoice)
            _titleMusic.SetDucked(false);
    }

    [RelayCommand]
    private void ClearVoiceCache()
    {
        int removed = _voiceAnnouncer.ClearCache();
        SetAudioStatus(removed > 0
            ? $"Usunięto {removed} zapisanych plików głosowych z bufora."
            : "Bufor głosowy jest już pusty.");
    }

    [RelayCommand]
    private void NewGame()
    {
        CancelOngoingTurn();
        _voiceAnnouncer.Stop();
        _titleMusic.SetMenuActive(false);
        ClearAllMoveVisuals();

        _board = new BoardState();
        _savedGameId = null;
        _currentGameSaved = false;
        _gameStartedAt = DateTime.Now;

        _selectedSquare = null;
        _selectedLegalMoves.Clear();
        _pendingPromotionMoves = null;
        ClearHint();

        IsOptionsOpen = false;
        IsExitConfirmOpen = false;
        IsEngineThinking = false;
        IsPromotionPending = false;
        IsEndConfirmVisible = false;
        IsGameOver = false;
        IsSettingUpBoard = false;
        IsColorSelectionPending = true;
        IsInGame = true;

        StatusTitle = "Wybierz kolor";
        StatusMessage = "Jakim kolorem chcesz zagrać?";

        RebuildMoveHistory();
        RefreshBoardVisuals();

        _soundEffects.Play(SoundEffectType.UiClick);
    }

    [RelayCommand]
    private async Task ChooseColorAndStartAsync(string? colorName)
    {
        if (!IsInGame || !IsColorSelectionPending)
            return;

        bool asWhite = !string.Equals(colorName, "Black", StringComparison.OrdinalIgnoreCase);
        SetPlayerColor(asWhite);

        bool willPlaySetup = BoardSetupAnimationRequested is not null;

        // Ustawiamy IsSettingUpBoard zanim zniknie okno wyboru, aby po pokazaniu szachownicy bierki nie mignęły
        IsSettingUpBoard = willPlaySetup;
        IsColorSelectionPending = false;

        RefreshBoardVisuals();
        UpdateStatusFromBoard();

        _soundEffects.Play(SoundEffectType.UiClick);

        if (_board.SideToMove == PlayerColor)
            _ = _voiceAnnouncer.SpeakAsync(MedievalPhraseBuilder.BuildGameStartAnnouncement(SelectedDifficulty.Title));

        if (willPlaySetup && BoardSetupAnimationRequested is { } setupHandler)
        {
            var setupCts = new CancellationTokenSource();
            var setupToken = setupCts.Token;
            _turnCts = setupCts;

            try
            {
                await setupHandler.Invoke(setupToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                IsSettingUpBoard = false;
                if (ReferenceEquals(_turnCts, setupCts))
                {
                    _turnCts.Dispose();
                    _turnCts = null;
                }
            }

            if (setupToken.IsCancellationRequested || !IsInGame)
                return;
        }

        if (_board.SideToMove != PlayerColor)
        {
            await ExecuteEngineTurnAsync();
        }
    }

    private void SetPlayerColor(bool asWhite)
    {
        if (asWhite)
        {
            _playAsBlack = false;
            _playAsWhite = true;
        }
        else
        {
            _playAsWhite = false;
            _playAsBlack = true;
        }

        OnPropertyChanged(nameof(PlayAsWhite));
        OnPropertyChanged(nameof(PlayAsBlack));
        OnPropertyChanged(nameof(PlayerColor));
        SaveCurrentSettings();
    }

    [RelayCommand]
    private async Task RequestEndGameAsync()
    {
        if (IsGameOver || _board.History.Count == 0)
        {
            await ReturnToMenuAsync();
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
    private async Task ReturnToMenuAsync()
    {
        CancelOngoingTurn();
        _voiceAnnouncer.Stop();

        if (_board.History.Count > 0 && !_currentGameSaved)
            await SaveCurrentGameAsync();

        ClearAllMoveVisuals();
        ClearSelection();
        ClearHint();
        _pendingPromotionMoves = null;
        IsPromotionPending = false;
        IsEndConfirmVisible = false;
        IsColorSelectionPending = false;
        IsSettingUpBoard = false;
        IsEngineThinking = false;
        IsInGame = false;
        UpdateStatusFromBoard();
    }

    [RelayCommand]
    private async Task SquareClickAsync(BoardSquareViewModel? squareVm)
    {
        if (squareVm is null || !IsInGame || IsColorSelectionPending || IsSettingUpBoard || IsEngineThinking || IsPromotionPending || IsEndConfirmVisible || IsGameOver)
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
        if (!EnableHints || !IsInGame || IsColorSelectionPending || IsSettingUpBoard || IsEngineThinking || IsEndConfirmVisible || IsGameOver || _board.SideToMove != PlayerColor)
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

                _soundEffects.Play(SoundEffectType.UiClick);
                _ = _voiceAnnouncer.SpeakAsync(MedievalPhraseBuilder.BuildHintAnnouncement(_board, hint.Move));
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
        if (!AllowUndo || !IsInGame || IsColorSelectionPending || IsSettingUpBoard || IsEngineThinking || IsEndConfirmVisible || _board.History.Count == 0)
            return;

        _voiceAnnouncer.Stop();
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
        _currentGameSaved = false;

        _soundEffects.Play(SoundEffectType.UiClick);

        RebuildMoveHistory();
        UpdateStatusFromBoard();
        RefreshBoardVisuals();
    }

    private async Task ExecutePlayerMoveAsync(Move move)
    {
        ClearAllMoveVisuals();
        ClearSelection();
        ClearHint();

        var record = MoveGenerator.MakeMove(_board, move);
        _currentGameSaved = false;
        RebuildMoveHistory();

        GameStatus status = MoveGenerator.GetGameStatus(_board);
        UpdateStatusFromBoard();
        RefreshBoardVisuals();

        _soundEffects.PlayForMove(record, status, PlayerColor);

        string? announcement = MedievalPhraseBuilder.BuildPlayerEventAnnouncement(status, PlayerColor);
        if (announcement is not null)
            _ = _voiceAnnouncer.SpeakAsync(announcement);

        if (IsGameOver)
        {
            await SaveCurrentGameAsync();
            return;
        }

        if (_board.SideToMove != PlayerColor)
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
            _currentGameSaved = false;
            RebuildMoveHistory();

            GameStatus status = MoveGenerator.GetGameStatus(_board);
            UpdateStatusFromBoard(lastEngineRecord: record);
            RefreshBoardVisuals();

            EngineMoveLandingFlashRequested?.Invoke(visual);

            _soundEffects.PlayForMove(record, status, PlayerColor);
            _ = _voiceAnnouncer.SpeakAsync(MedievalPhraseBuilder.BuildEngineMoveAnnouncement(record, status, PlayerColor));

            if (IsGameOver)
                await SaveCurrentGameAsync();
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

    private async Task SaveCurrentGameAsync()
    {
        if (_board.History.Count == 0)
            return;

        GameStatus status = MoveGenerator.GetGameStatus(_board);
        string result = PgnSerializer.GetResultToken(status);
        string whitePlayer = PlayerColor == PieceColor.White ? "Gracz" : $"Komputer ({SelectedDifficulty.Title})";
        string blackPlayer = PlayerColor == PieceColor.Black ? "Gracz" : $"Komputer ({SelectedDifficulty.Title})";

        var metadata = new PgnMetadata(
            EventName: $"MedievalChess ({SelectedDifficulty.Title})",
            PlayedAt: _gameStartedAt,
            WhitePlayer: whitePlayer,
            BlackPlayer: blackPlayer,
            Result: result,
            Difficulty: SelectedDifficulty.Level,
            InputMode: InputMode.ScreenBoard);

        string pgn = PgnSerializer.Export(_board, metadata);

        var record = new SavedGameRecord(
            Id: _savedGameId,
            PlayedAt: _gameStartedAt,
            WhitePlayer: whitePlayer,
            BlackPlayer: blackPlayer,
            PlayerColor: PlayerColor,
            Difficulty: SelectedDifficulty.Level,
            InputMode: InputMode.ScreenBoard,
            Result: result,
            Status: status,
            PlyCount: _board.History.Count,
            Pgn: pgn);

        try
        {
            _savedGameId = await _gameRepository.SaveAsync(record);
            _currentGameSaved = true;
        }
        catch (Exception ex)
        {
            SetHintMessage($"Nie udało się zapisać partii: {ex.Message}");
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
        Piece? rookPiece = null;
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
                rookPiece = rook;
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
            movingPiece,
            pieceImage,
            rookFrom,
            rookPiece,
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
                vm.Piece = (piece.HasValue && !isHidden) ? piece : null;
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

        BoardStateVisualsUpdated?.Invoke();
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

    private void ApplyAudioSettings()
    {
        double vol = Math.Clamp(MasterVolumePercent / 100.0, 0.0, 1.0);
        _soundEffects.Configure(SoundEffectsEnabled, vol);

        _settings.SoundEffectsEnabled = SoundEffectsEnabled;
        _settings.VoiceAnnouncerEnabled = VoiceAnnouncerEnabled;
        _settings.TitleMusicEnabled = TitleMusicEnabled;
        _settings.TitleMusicSource = SelectedTitleMusicSource.Id;
        _settings.CustomTitleMusicUrl = CustomTitleMusicUrl;
        _settings.Volume = vol;
        _settings.TtsProvider = SelectedTtsProvider.Id;
        _settings.TtsApiKey = TtsApiKey;
        _settings.TtsVoiceId = TtsVoiceId;
        _settings.TtsRegion = TtsRegion;

        _voiceAnnouncer.Configure(_settings);
        _titleMusic.Configure(_settings);
    }

    private void SaveCurrentSettings()
    {
        _settings.Difficulty = SelectedDifficulty.Level;
        _settings.PlayerColor = PlayerColor;
        _settings.PieceSetName = PieceSetProvider.MedievalSetName;
        _settings.ShowLegalMoves = ShowLegalMoves;
        _settings.ShowThreatenedSquares = ShowThreatenedSquares;
        _settings.EnableHints = EnableHints;
        _settings.AllowUndo = AllowUndo;
        _settings.SoundEffectsEnabled = SoundEffectsEnabled;
        _settings.VoiceAnnouncerEnabled = VoiceAnnouncerEnabled;
        _settings.TitleMusicEnabled = TitleMusicEnabled;
        _settings.TitleMusicSource = SelectedTitleMusicSource.Id;
        _settings.CustomTitleMusicUrl = CustomTitleMusicUrl;
        _settings.Volume = Math.Clamp(MasterVolumePercent / 100.0, 0.0, 1.0);
        _settings.TtsProvider = SelectedTtsProvider.Id;
        _settings.TtsApiKey = TtsApiKey;
        _settings.TtsVoiceId = TtsVoiceId;
        _settings.TtsRegion = TtsRegion;
        _settingsService.Save(_settings);
    }

    private void SetAudioStatus(string message)
    {
        AudioStatusMessage = message;
        HasAudioStatusMessage = !string.IsNullOrWhiteSpace(message);
    }

    private void ClearAudioStatus()
    {
        AudioStatusMessage = string.Empty;
        HasAudioStatusMessage = false;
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
        _voiceAnnouncer.Stop();
        _titleMusic.StopImmediate();
    }
}