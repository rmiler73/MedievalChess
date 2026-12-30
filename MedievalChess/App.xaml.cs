using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using MedievalChess.Core;
using MedievalChess.Engine;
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

        // Zasoby wizualne
        services.AddSingleton<PieceSetProvider>();

        // ViewModele i Okno główne
        services.AddSingleton<GameBoardViewModel>();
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