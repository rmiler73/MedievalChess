using System.Diagnostics;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using MedievalChess.Audio;
using MedievalChess.Core;
using MedievalChess.Engine;
using MedievalChess.Input;
using MedievalChess.Persistence;
using MedievalChess.ViewModels;
using MedievalChess.Views;
using MedievalChess.Views.Styles;

namespace MedievalChess;

public partial class App : Application
{
    private const int MinimumSplashDurationMs = 3600;
    private ServiceProvider? _serviceProvider;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var stopwatch = Stopwatch.StartNew();

        var splash = new SplashWindow();
        splash.Show();
        splash.SetStatus("Budzenie silnika szachowego...", 0.25);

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

        // Sterowanie padem Xbox (XInput)
        services.AddSingleton<XboxGamepadService>();

        // Zasoby wizualne
        services.AddSingleton<PieceSetProvider>();

        // ViewModele i Okno główne
        services.AddSingleton<GameBoardViewModel>();
        services.AddSingleton<ReplayViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<MainWindow>();

        _serviceProvider = services.BuildServiceProvider();

        splash.SetStatus("Rzeźbienie bierek i przygotowanie stołu...", 0.65);

        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        MainWindow = mainWindow;

        splash.SetStatus("Otwieram bramy zamku...", 1.0);

        int remainingMs = MinimumSplashDurationMs - (int)stopwatch.ElapsedMilliseconds;
        if (remainingMs > 0)
            await Task.Delay(remainingMs);

        mainWindow.Show();
        _serviceProvider.GetRequiredService<XboxGamepadService>().Start();
        await splash.FadeOutAndCloseAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }
}