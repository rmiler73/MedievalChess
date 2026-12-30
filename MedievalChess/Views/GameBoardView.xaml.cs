using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using MedievalChess.ViewModels;

namespace MedievalChess.Views;

public partial class GameBoardView : UserControl
{
    private const double TileSize = 680.0 / 8.0;
    private const int ArrowVisibleDurationMs = 3000;
    private const int ArrowFadeOutDurationMs = 500;

    private GameBoardViewModel? _viewModel;
    private int _flashGeneration;
    private int _arrowGeneration;

    public GameBoardView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.EngineMoveAnimationRequested -= OnEngineMoveAnimationRequested;
            _viewModel.EngineMoveLandingFlashRequested -= OnEngineMoveLandingFlashRequested;
            _viewModel.LastMoveArrowChanged -= OnLastMoveArrowChanged;
            _viewModel.ClearVisualEffectsRequested -= OnClearVisualEffectsRequested;
        }

        _viewModel = e.NewValue as GameBoardViewModel;

        if (_viewModel is not null)
        {
            _viewModel.EngineMoveAnimationRequested += OnEngineMoveAnimationRequested;
            _viewModel.EngineMoveLandingFlashRequested += OnEngineMoveLandingFlashRequested;
            _viewModel.LastMoveArrowChanged += OnLastMoveArrowChanged;
            _viewModel.ClearVisualEffectsRequested += OnClearVisualEffectsRequested;
        }
    }

    private void OnLastMoveArrowChanged(MoveArrowVisual? arrow)
    {
        int currentGen = ++_arrowGeneration;
        PersistentArrowCanvas.Children.Clear();
        if (arrow is null)
            return;

        double x1 = arrow.FromVisualCol * TileSize + TileSize / 2.0;
        double y1 = arrow.FromVisualRow * TileSize + TileSize / 2.0;
        double x2 = arrow.ToVisualCol * TileSize + TileSize / 2.0;
        double y2 = arrow.ToVisualRow * TileSize + TileSize / 2.0;

        double dx = x2 - x1;
        double dy = y2 - y1;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1.0)
            return;

        double ux = dx / len;
        double uy = dy / len;
        double px = -uy;
        double py = ux;

        double startX = x1 + ux * 16.0;
        double startY = y1 + uy * 16.0;
        double tipX = x2 - ux * 10.0;
        double tipY = y2 - uy * 10.0;

        double headLen = 28.0;
        double headHalfWidth = 14.0;
        double shaftEndX = tipX - ux * (headLen - 5.0);
        double shaftEndY = tipY - uy * (headLen - 5.0);

        var layer = new Canvas { Opacity = 0.0 };

        Color mainColor = arrow.IsCapture
            ? Color.FromArgb(230, 232, 78, 54)
            : Color.FromArgb(230, 245, 204, 72);

        Color outlineColor = Color.FromArgb(185, 24, 14, 8);

        // Ciemna obwódka gwarantuje czytelność zarówno na jasnych, jak i ciemnych polach
        layer.Children.Add(new Line
        {
            X1 = startX,
            Y1 = startY,
            X2 = shaftEndX,
            Y2 = shaftEndY,
            Stroke = new SolidColorBrush(outlineColor),
            StrokeThickness = 13.0,
            StrokeStartLineCap = PenLineCap.Round
        });

        layer.Children.Add(BuildArrowHead(
            tipX + ux * 2.5, tipY + uy * 2.5,
            ux, uy, px, py,
            headLen + 4.0, headHalfWidth + 3.0,
            outlineColor));

        // Główny złoty / karmazynowy trzon i grot strzałki
        layer.Children.Add(new Line
        {
            X1 = startX,
            Y1 = startY,
            X2 = shaftEndX,
            Y2 = shaftEndY,
            Stroke = new SolidColorBrush(mainColor),
            StrokeThickness = 7.5,
            StrokeStartLineCap = PenLineCap.Round
        });

        layer.Children.Add(BuildArrowHead(
            tipX, tipY,
            ux, uy, px, py,
            headLen, headHalfWidth,
            mainColor));

        PersistentArrowCanvas.Children.Add(layer);

        layer.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 0.88, TimeSpan.FromMilliseconds(220)));
        FadeOutAndClearArrowAsync(layer, currentGen);
    }

    private async void FadeOutAndClearArrowAsync(Canvas layer, int currentGen)
    {
        await Task.Delay(ArrowVisibleDurationMs);
        if (_arrowGeneration != currentGen)
            return;

        layer.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(ArrowFadeOutDurationMs))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
            });

        await Task.Delay(ArrowFadeOutDurationMs + 40);
        if (_arrowGeneration == currentGen)
            PersistentArrowCanvas.Children.Clear();
    }

    private async Task OnEngineMoveAnimationRequested(EngineMoveVisual visual, CancellationToken ct)
    {
        AnimationCanvas.Children.Clear();

        var arrow = visual.Arrow;
        AddOriginHalo(arrow.FromVisualRow, arrow.FromVisualCol, arrow.IsCapture);
        AddSlidingPiece(visual.PieceImage, arrow.FromVisualRow, arrow.FromVisualCol, arrow.ToVisualRow, arrow.ToVisualCol);

        if (visual.RookImage is not null)
        {
            AddSlidingPiece(
                visual.RookImage,
                visual.RookFromVisualRow, visual.RookFromVisualCol,
                visual.RookToVisualRow, visual.RookToVisualCol);
        }

        try
        {
            await Task.Delay(500, ct);
        }
        finally
        {
            AnimationCanvas.Children.Clear();
        }
    }

    private async void OnEngineMoveLandingFlashRequested(EngineMoveVisual visual)
    {
        int currentGen = ++_flashGeneration;
        ImpactFlashCanvas.Children.Clear();

        var arrow = visual.Arrow;
        double tileX = arrow.ToVisualCol * TileSize;
        double tileY = arrow.ToVisualRow * TileSize;
        double centerX = tileX + TileSize / 2.0;
        double centerY = tileY + TileSize / 2.0;

        Color accentColor = arrow.IsCapture
            ? Color.FromRgb(239, 68, 68)
            : Color.FromRgb(245, 206, 78);

        // 1. Krótki błysk całego pola docelowego
        var squareFlash = new Rectangle
        {
            Width = TileSize,
            Height = TileSize,
            Fill = new SolidColorBrush(Color.FromArgb(145, accentColor.R, accentColor.G, accentColor.B)),
            Opacity = 0.85
        };
        Canvas.SetLeft(squareFlash, tileX);
        Canvas.SetTop(squareFlash, tileY);
        ImpactFlashCanvas.Children.Add(squareFlash);

        squareFlash.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.85, 0.0, TimeSpan.FromMilliseconds(420))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });

        // 2. Rozchodzący się pierścień uderzenia
        const double ringBaseSize = 84.0;
        var ringScale = new ScaleTransform(0.45, 0.45);
        var ring = new Ellipse
        {
            Width = ringBaseSize,
            Height = ringBaseSize,
            Stroke = new SolidColorBrush(accentColor),
            StrokeThickness = arrow.IsCapture ? 7.0 : 5.5,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = ringScale,
            Opacity = 0.95
        };
        Canvas.SetLeft(ring, centerX - ringBaseSize / 2.0);
        Canvas.SetTop(ring, centerY - ringBaseSize / 2.0);
        ImpactFlashCanvas.Children.Add(ring);

        var expandEase = new CubicEase { EasingMode = EasingMode.EaseOut };
        ringScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.45, 1.55, TimeSpan.FromMilliseconds(480)) { EasingFunction = expandEase });
        ringScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.45, 1.55, TimeSpan.FromMilliseconds(480)) { EasingFunction = expandEase });
        ring.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.95, 0.0, TimeSpan.FromMilliseconds(480)) { EasingFunction = expandEase });

        await Task.Delay(520);
        if (_flashGeneration == currentGen)
            ImpactFlashCanvas.Children.Clear();
    }

    private void OnClearVisualEffectsRequested()
    {
        _flashGeneration++;
        _arrowGeneration++;
        AnimationCanvas.Children.Clear();
        ImpactFlashCanvas.Children.Clear();
        PersistentArrowCanvas.Children.Clear();
    }

    private void AddOriginHalo(int vr, int vc, bool isCapture)
    {
        double size = TileSize - 10.0;
        Color color = isCapture ? Color.FromRgb(235, 110, 80) : Color.FromRgb(245, 206, 78);

        var halo = new Ellipse
        {
            Width = size,
            Height = size,
            Stroke = new SolidColorBrush(color),
            StrokeThickness = 4.0,
            Opacity = 0.9
        };
        Canvas.SetLeft(halo, vc * TileSize + 5.0);
        Canvas.SetTop(halo, vr * TileSize + 5.0);
        AnimationCanvas.Children.Add(halo);

        halo.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.9, 0.0, TimeSpan.FromMilliseconds(460)));
    }

    private void AddSlidingPiece(ImageSource pieceImage, int fromVr, int fromVc, int toVr, int toVc)
    {
        double startX = fromVc * TileSize + 4.0;
        double startY = fromVr * TileSize + 4.0;
        double endX = toVc * TileSize + 4.0;
        double endY = toVr * TileSize + 4.0;

        var scale = new ScaleTransform(1.0, 1.0);
        var img = new Image
        {
            Source = pieceImage,
            Width = TileSize - 8.0,
            Height = TileSize - 8.0,
            Stretch = Stretch.Uniform,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = scale,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 8,
                Opacity = 0.72
            }
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

        Canvas.SetLeft(img, startX);
        Canvas.SetTop(img, startY);
        AnimationCanvas.Children.Add(img);

        var slideEase = new CubicEase { EasingMode = EasingMode.EaseInOut };
        img.BeginAnimation(Canvas.LeftProperty,
            new DoubleAnimation(startX, endX, TimeSpan.FromMilliseconds(500)) { EasingFunction = slideEase });
        img.BeginAnimation(Canvas.TopProperty,
            new DoubleAnimation(startY, endY, TimeSpan.FromMilliseconds(500)) { EasingFunction = slideEase });

        var liftAnim = new DoubleAnimationUsingKeyFrames();
        liftAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        liftAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.24, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(250)),
            new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        liftAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(500)),
            new QuadraticEase { EasingMode = EasingMode.EaseIn }));

        scale.BeginAnimation(ScaleTransform.ScaleXProperty, liftAnim);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, liftAnim);
    }

    private static Polygon BuildArrowHead(
        double tipX, double tipY,
        double ux, double uy,
        double px, double py,
        double headLen, double headHalfWidth,
        Color color)
    {
        return new Polygon
        {
            Fill = new SolidColorBrush(color),
            Points = new PointCollection
            {
                new Point(tipX, tipY),
                new Point(tipX - ux * headLen + px * headHalfWidth, tipY - uy * headLen + py * headHalfWidth),
                new Point(tipX - ux * headLen - px * headHalfWidth, tipY - uy * headLen - py * headHalfWidth)
            }
        };
    }
}