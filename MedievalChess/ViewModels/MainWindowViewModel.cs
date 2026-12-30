using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MedievalChess.ViewModels;

public enum AppScreen
{
    Menu,
    Game,
    Replay
}

public sealed partial class MainWindowViewModel : ObservableObject
{
    public GameBoardViewModel GameBoard { get; }
    public ReplayViewModel Replay { get; }

    [ObservableProperty] private AppScreen _currentScreen = AppScreen.Menu;

    public bool IsMenuVisible => CurrentScreen == AppScreen.Menu;
    public bool IsGameVisible => CurrentScreen == AppScreen.Game;
    public bool IsReplayVisible => CurrentScreen == AppScreen.Replay;

    public MainWindowViewModel(GameBoardViewModel gameBoard, ReplayViewModel replay)
    {
        GameBoard = gameBoard;
        Replay = replay;

        GameBoard.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GameBoardViewModel.IsInGame))
                CurrentScreen = GameBoard.IsInGame ? AppScreen.Game : AppScreen.Menu;
        };

        Replay.CloseRequested += () => CurrentScreen = AppScreen.Menu;
    }

    partial void OnCurrentScreenChanged(AppScreen value)
    {
        OnPropertyChanged(nameof(IsMenuVisible));
        OnPropertyChanged(nameof(IsGameVisible));
        OnPropertyChanged(nameof(IsReplayVisible));

        GameBoard.SetTitleScreenActive(value == AppScreen.Menu);
    }

    public async Task InitializeAsync()
    {
        GameBoard.SetTitleScreenActive(CurrentScreen == AppScreen.Menu);
        await GameBoard.InitializeAsync();
    }

    [RelayCommand]
    private async Task OpenReplayAsync()
    {
        CurrentScreen = AppScreen.Replay;
        await Replay.OpenAsync(GameBoard.SelectedPieceSet);
    }
}