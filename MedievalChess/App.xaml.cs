using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using MedievalChess.Audio;
using MedievalChess.Core;
using MedievalChess.Engine;
using MedievalChess.Persistence;
using MedievalChess.ViewModels;
using MedievalChess.Views.Styles;

namespace MedievalChess;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var services = new ServiceCollection();

        // Warstwa Core i Engine
        services.AddSingleton<IChessEngine, StockfishEngine>();
        services.AddSingleton<HintService>();

        // Trwałość danych (SQLite + ustawienia JSON)
        services.AddSingleton<IGameRepository, SqliteGameRepository>();
        services.AddSingleton<SettingsService>();

        // Audio, muzyka tytułowa i lektor średniowieczny
        services.AddSingleton<ISoundEffectService, SoundEffectService>();
        services.AddSingleton<IVoiceAnnouncer, VoiceAnnouncerService>();
        services.AddSingleton<ITitleMusicService, TitleMusicService>();

        // Zasoby wizualne
        services.AddSingleton<PieceSetProvider>();

        // ViewModele i Okno główne
        services.AddSingleton<GameBoardViewModel>();
        services.AddSingleton<ReplayViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<MainWindow>();

        _serviceProvider = services.BuildServiceProvider();

        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }
}