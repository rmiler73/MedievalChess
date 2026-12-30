using System.Windows;
using System.Windows.Controls;

namespace MedievalChess.Views;

public partial class MainMenuView : UserControl
{
    public MainMenuView()
    {
        InitializeComponent();
    }

    private void OnExitAppClick(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }
}