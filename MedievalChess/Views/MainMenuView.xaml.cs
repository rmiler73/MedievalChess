using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using MedievalChess.ViewModels;

namespace MedievalChess.Views;

public partial class MainMenuView : UserControl
{
    public MainMenuView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        TryLoadTitleArtwork();
        Focus();
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
            Dispatcher.BeginInvoke(() => Focus());
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || DataContext is not GameBoardViewModel vm)
            return;

        if (vm.IsOptionsOpen)
        {
            vm.CloseOptionsCommand.Execute(null);
            e.Handled = true;
        }
        else if (vm.IsExitConfirmOpen)
        {
            vm.CancelExitCommand.Execute(null);
            e.Handled = true;
        }
        else
        {
            vm.RequestExitCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnConfirmExitClick(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }

    private void TryLoadTitleArtwork()
    {
        string[] candidateDirs =
        [
            Path.Combine(AppContext.BaseDirectory, "Assets", "Images"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MedievalChess")
        ];

        string[] fileNames = ["title_bg.png", "title_bg.jpg", "title_bg.jpeg"];

        foreach (string dir in candidateDirs)
        {
            foreach (string name in fileNames)
            {
                string fullPath = Path.Combine(dir, name);
                if (!File.Exists(fullPath))
                    continue;

                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(fullPath, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();

                    TitleArtworkImage.Source = bmp;
                    return;
                }
                catch
                {
                    // Jeśli plik uszkodzony, zostajemy przy domyślnym tle zamkowym
                }
            }
        }
    }
}