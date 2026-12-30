using System.Windows;
using MedievalChess.ViewModels;

namespace MedievalChess;

public partial class MainWindow : Window
{
    private readonly GameBoardViewModel _viewModel;

    public MainWindow(GameBoardViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;

        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.InitializeAsync();
    }
}