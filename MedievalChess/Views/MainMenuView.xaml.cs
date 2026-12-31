using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MedievalChess.Input;
using MedievalChess.ViewModels;

namespace MedievalChess.Views;

public partial class MainMenuView : UserControl
{
    private const double FireAudioMixFactor = 0.42;
    private const double FireAudioDuckedFactor = 0.12;

    private static readonly string[] ImageExtensions = [".jpg", ".png", ".jpeg"];
    private static readonly string[] VideoExtensions = [".mp4", ".wmv", ".mov"];

    private GameBoardViewModel? _viewModel;
    private bool _hasVideoSource;
    private bool _videoFadeShown;

    public MainMenuView()
    {
        InitializeComponent();
        LoadTitleArtwork();
        LoadTitleVideo();

        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (XboxGamepadService.Current is not null)
        {
            XboxGamepadService.Current.ConnectionChanged += OnGamepadConnectionChanged;
            UpdateGamepadHintVisibility(XboxGamepadService.Current.IsConnected);
        }

        if (!_hasVideoSource && TitleBackgroundVideo.Visibility == Visibility.Visible)
            LoadTitleVideo();

        UpdateVideoAudioVolume();
        UpdateVideoPlaybackState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        DetachViewModel();

        if (XboxGamepadService.Current is not null)
            XboxGamepadService.Current.ConnectionChanged -= OnGamepadConnectionChanged;

        StopAndCloseVideo();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        DetachViewModel();

        _viewModel = e.NewValue as GameBoardViewModel;
        if (_viewModel is not null)
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;

        UpdateVideoAudioVolume();
    }

    private void DetachViewModel()
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel = null;
        }
    }

    private void OnGamepadConnectionChanged(bool connected)
    {
        Dispatcher.BeginInvoke(() => UpdateGamepadHintVisibility(connected));
    }

    private void UpdateGamepadHintVisibility(bool connected)
    {
        GamepadHintBar.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(GameBoardViewModel.MasterVolumePercent)
            or nameof(GameBoardViewModel.SoundEffectsEnabled)
            or nameof(GameBoardViewModel.IsTestingVoice))
        {
            UpdateVideoAudioVolume();
        }
        else if (e.PropertyName == nameof(GameBoardViewModel.IsOptionsOpen))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (_viewModel?.IsOptionsOpen == true)
                    XboxGamepadService.Current?.FocusFirstControlIn(OptionsOverlay);
                else if (XboxGamepadService.Current?.IsFocusNavigationMode == true)
                    BtnStart.Focus();
            });
        }
        else if (e.PropertyName == nameof(GameBoardViewModel.IsExitConfirmOpen))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (_viewModel?.IsExitConfirmOpen == true)
                {
                    if (XboxGamepadService.Current?.IsConnected == true)
                        BtnCancelExit.Focus();
                }
                else if (XboxGamepadService.Current?.IsFocusNavigationMode == true)
                {
                    BtnStart.Focus();
                }
            });
        }
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.SetTitleScreenActive(IsVisible);

        if (IsVisible)
            Focus();

        UpdateVideoAudioVolume();
        UpdateVideoPlaybackState();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || _viewModel is null)
            return;

        if (_viewModel.IsOptionsOpen)
        {
            _viewModel.CloseOptionsCommand.Execute(null);
            e.Handled = true;
        }
        else if (_viewModel.IsExitConfirmOpen)
        {
            _viewModel.CancelExitCommand.Execute(null);
            e.Handled = true;
        }
        else
        {
            _viewModel.RequestExitCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnConfirmExitClick(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }

    private void OnTitleVideoOpened(object sender, RoutedEventArgs e)
    {
        UpdateVideoAudioVolume();

        if (_videoFadeShown)
            return;

        _videoFadeShown = true;
        var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(450))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        TitleBackgroundVideo.BeginAnimation(OpacityProperty, fadeIn);
    }

    private void OnTitleVideoEnded(object sender, RoutedEventArgs e)
    {
        if (!_hasVideoSource || !IsVisible)
            return;

        TitleBackgroundVideo.Position = TimeSpan.Zero;
        TitleBackgroundVideo.Play();
    }

    private void OnTitleVideoFailed(object sender, ExceptionRoutedEventArgs e)
    {
        _hasVideoSource = false;
        TitleBackgroundVideo.Visibility = Visibility.Collapsed;
    }

    private void UpdateVideoAudioVolume()
    {
        if (!_hasVideoSource)
            return;

        if (_viewModel is null || !_viewModel.SoundEffectsEnabled || _viewModel.MasterVolumePercent <= 0 || !IsVisible)
        {
            TitleBackgroundVideo.IsMuted = true;
            TitleBackgroundVideo.Volume = 0.0;
            return;
        }

        double master = Math.Clamp(_viewModel.MasterVolumePercent / 100.0, 0.0, 1.0);
        double factor = _viewModel.IsTestingVoice ? FireAudioDuckedFactor : FireAudioMixFactor;

        TitleBackgroundVideo.IsMuted = false;
        TitleBackgroundVideo.Volume = master * factor;
    }

    private void UpdateVideoPlaybackState()
    {
        if (!_hasVideoSource)
            return;

        if (IsVisible)
            TitleBackgroundVideo.Play();
        else
            TitleBackgroundVideo.Pause();
    }

    private void StopAndCloseVideo()
    {
        if (!_hasVideoSource)
            return;

        try
        {
            TitleBackgroundVideo.Stop();
            TitleBackgroundVideo.Close();
            TitleBackgroundVideo.Source = null;
        }
        catch
        {
            // Ignoruj przy zamykaniu widoku
        }
        finally
        {
            _hasVideoSource = false;
            _videoFadeShown = false;
            TitleBackgroundVideo.BeginAnimation(OpacityProperty, null);
            TitleBackgroundVideo.Opacity = 0;
        }
    }

    private void LoadTitleVideo()
    {
        string[] relativeFolders =
        [
            Path.Combine("Assets", "Video"),
            Path.Combine("Assets", "Images"),
            "Assets"
        ];

        string? videoPath = FindAssetFile(relativeFolders, "title_bg", VideoExtensions);
        if (videoPath is null)
            return;

        try
        {
            TitleBackgroundVideo.Source = new Uri(videoPath, UriKind.Absolute);
            _hasVideoSource = true;
        }
        catch
        {
            _hasVideoSource = false;
        }
    }

    private void LoadTitleArtwork()
    {
        string[] relativeFolders =
        [
            Path.Combine("Assets", "Images"),
            Path.Combine("Assets", "Textures"),
            "Assets"
        ];

        string? imagePath = FindAssetFile(relativeFolders, "title_bg", ImageExtensions);
        if (imagePath is null)
            return;

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(imagePath, UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            TitleArtworkImage.Source = bmp;
        }
        catch
        {
            // Zostaje domyślne tło CastleBackgroundBrush
        }
    }

    private static string? FindAssetFile(string[] relativeFolders, string baseName, string[] extensions)
    {
        string[] baseDirs =
        [
            AppContext.BaseDirectory,
            Directory.GetCurrentDirectory()
        ];

        foreach (string baseDir in baseDirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (string folder in relativeFolders)
            {
                foreach (string ext in extensions)
                {
                    string candidate = Path.Combine(baseDir, folder, $"{baseName}{ext}");
                    if (File.Exists(candidate))
                        return candidate;
                }
            }
        }

        return null;
    }
}