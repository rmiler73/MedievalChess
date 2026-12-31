using System.IO;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace MedievalChess.Views;

public partial class SplashWindow : Window
{
    private const double FullBarWidth = 456.0;
    private static readonly string[] Extensions = [".jpg", ".png", ".jpeg"];

    public SplashWindow()
    {
        InitializeComponent();
        VersionText.Text = $"Wersja {AppVersionProvider.Current}";
        LoadSplashArtwork();
        Loaded += (_, _) => FadeIn();
    }

    public void SetStatus(string text, double progress01)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => SetStatus(text, progress01));
            return;
        }

        StatusText.Text = text;
        double targetWidth = Math.Clamp(progress01, 0.0, 1.0) * FullBarWidth;
        var anim = new DoubleAnimation(targetWidth, TimeSpan.FromMilliseconds(320))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        ProgressFill.BeginAnimation(WidthProperty, anim);
    }

    public Task FadeOutAndCloseAsync()
    {
        var tcs = new TaskCompletionSource();
        var fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(520))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };

        fadeOut.Completed += (_, _) =>
        {
            Close();
            tcs.TrySetResult();
        };

        RootContainer.BeginAnimation(OpacityProperty, fadeOut);
        return tcs.Task;
    }

    private void FadeIn()
    {
        var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        RootContainer.BeginAnimation(OpacityProperty, fadeIn);
    }

    private void LoadSplashArtwork()
    {
        string[] baseDirs =
        [
            AppContext.BaseDirectory,
            Directory.GetCurrentDirectory()
        ];

        string[] relativeFolders =
        [
            Path.Combine("Assets", "Images"),
            Path.Combine("Assets", "Textures"),
            "Assets"
        ];

        foreach (string baseDir in baseDirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (string folder in relativeFolders)
            {
                foreach (string ext in Extensions)
                {
                    string candidate = Path.Combine(baseDir, folder, $"splash_bg{ext}");
                    if (!File.Exists(candidate))
                        continue;

                    try
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.UriSource = new Uri(candidate, UriKind.Absolute);
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.EndInit();
                        bmp.Freeze();
                        SplashImage.Source = bmp;
                        return;
                    }
                    catch
                    {
                        // Jeśli plik jest uszkodzony, przejdź do kolejnego lub zostaw ciemne tło
                    }
                }
            }
        }
    }
}