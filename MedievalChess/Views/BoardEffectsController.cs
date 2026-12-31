using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;
using MedievalChess.Core.Models;
using MedievalChess.ViewModels;

namespace MedievalChess.Views;

internal sealed class BoardEffectsController
{
    private const int MoveFlightDurationMs = 500;
    private const int ArrowVisibleDurationMs = 3000;
    private const int ArrowFadeOutDurationMs = 500;

    private readonly ModelVisual3D _arrowLayer;
    private readonly ModelVisual3D _flightLayer;
    private readonly ModelVisual3D _flashLayer;
    private readonly BoardMaterials _materials;
    private readonly PieceVisual3DFactory _pieceFactory;
    private readonly Func<bool> _isTopDown2D;
    private readonly Func<bool> _isWhiteBottom;

    private int _arrowGeneration;
    private int _flashGeneration;

    public BoardEffectsController(
        ModelVisual3D arrowLayer,
        ModelVisual3D flightLayer,
        ModelVisual3D flashLayer,
        BoardMaterials materials,
        PieceVisual3DFactory pieceFactory,
        Func<bool> isTopDown2D,
        Func<bool> isWhiteBottom)
    {
        _arrowLayer = arrowLayer;
        _flightLayer = flightLayer;
        _flashLayer = flashLayer;
        _materials = materials;
        _pieceFactory = pieceFactory;
        _isTopDown2D = isTopDown2D;
        _isWhiteBottom = isWhiteBottom;
    }

    public void ShowMoveArrow(MoveArrowVisual? arrow)
    {
        int currentGen = ++_arrowGeneration;
        _arrowLayer.Children.Clear();
        if (arrow is null)
            return;

        var (x1, z1) = GetSquareCenter(arrow.FromVisualRow, arrow.FromVisualCol);
        var (x2, z2) = GetSquareCenter(arrow.ToVisualRow, arrow.ToVisualCol);

        Color mainColor = arrow.IsCapture
            ? Color.FromRgb(236, 76, 52)
            : Color.FromRgb(246, 206, 74);

        var outlineBrush = new SolidColorBrush(Color.FromArgb(200, 22, 13, 8)) { Opacity = 0.0 };
        var mainBrush = new SolidColorBrush(mainColor) { Opacity = 0.0 };

        var group = new Model3DGroup();
        group.Children.Add(new GeometryModel3D(
            ChessPieceMeshFactory.CreateFlatArrow(x1, z1, x2, z2, 0.044, 0.10, 0.25, 0.42),
            new DiffuseMaterial(outlineBrush)));
        group.Children.Add(new GeometryModel3D(
            ChessPieceMeshFactory.CreateFlatArrow(x1, z1, x2, z2, 0.049, 0.065, 0.20, 0.36),
            new DiffuseMaterial(mainBrush)));

        _arrowLayer.Children.Add(new ModelVisual3D { Content = group });

        outlineBrush.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(0.0, 0.85, TimeSpan.FromMilliseconds(200)));
        mainBrush.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(0.0, 0.90, TimeSpan.FromMilliseconds(200)));

        FadeOutAndClearArrowAsync(outlineBrush, mainBrush, currentGen);
    }

    public async Task AnimateEngineMoveAsync(EngineMoveVisual visual, CancellationToken ct)
    {
        _flightLayer.Children.Clear();

        bool whiteBottom = _isWhiteBottom();
        var arrow = visual.Arrow;
        AddFlyingPiece(visual.MovingPiece, whiteBottom,
            arrow.FromVisualRow, arrow.FromVisualCol, arrow.ToVisualRow, arrow.ToVisualCol);

        if (visual.RookPiece is { } rook)
        {
            AddFlyingPiece(rook, whiteBottom,
                visual.RookFromVisualRow, visual.RookFromVisualCol,
                visual.RookToVisualRow, visual.RookToVisualCol);
        }

        try
        {
            await Task.Delay(MoveFlightDurationMs, ct);
        }
        finally
        {
            _flightLayer.Children.Clear();
        }
    }

    public async void ShowLandingFlash(EngineMoveVisual visual)
    {
        int currentGen = ++_flashGeneration;
        _flashLayer.Children.Clear();

        var arrow = visual.Arrow;
        var (tx, tz) = GetSquareCenter(arrow.ToVisualRow, arrow.ToVisualCol);

        Color accentColor = arrow.IsCapture
            ? Color.FromRgb(239, 68, 68)
            : Color.FromRgb(245, 206, 78);

        var ringBrush = new SolidColorBrush(accentColor) { Opacity = 0.95 };
        var ringScale = new ScaleTransform3D(0.45, 1.0, 0.45);
        var transformGroup = new Transform3DGroup();
        transformGroup.Children.Add(ringScale);
        transformGroup.Children.Add(new TranslateTransform3D(tx, 0, tz));

        var ringVis = new ModelVisual3D
        {
            Content = new GeometryModel3D(
                ChessPieceMeshFactory.CreateFlatRing(0.32, 0.48, 0.034),
                new DiffuseMaterial(ringBrush)),
            Transform = transformGroup
        };
        _flashLayer.Children.Add(ringVis);

        var expandEase = new CubicEase { EasingMode = EasingMode.EaseOut };
        var scaleAnim = new DoubleAnimation(0.45, 1.65, TimeSpan.FromMilliseconds(480)) { EasingFunction = expandEase };
        var fadeAnim = new DoubleAnimation(0.95, 0.0, TimeSpan.FromMilliseconds(480)) { EasingFunction = expandEase };

        ringScale.BeginAnimation(ScaleTransform3D.ScaleXProperty, scaleAnim);
        ringScale.BeginAnimation(ScaleTransform3D.ScaleZProperty, scaleAnim);
        ringBrush.BeginAnimation(Brush.OpacityProperty, fadeAnim);

        await Task.Delay(520);
        if (_flashGeneration == currentGen)
            _flashLayer.Children.Clear();
    }

    public void ClearAll()
    {
        _arrowGeneration++;
        _flashGeneration++;
        _arrowLayer.Children.Clear();
        _flightLayer.Children.Clear();
        _flashLayer.Children.Clear();
    }

    private async void FadeOutAndClearArrowAsync(SolidColorBrush outlineBrush, SolidColorBrush mainBrush, int currentGen)
    {
        await Task.Delay(ArrowVisibleDurationMs);
        if (_arrowGeneration != currentGen)
            return;

        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(ArrowFadeOutDurationMs))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        outlineBrush.BeginAnimation(Brush.OpacityProperty, fade);
        mainBrush.BeginAnimation(Brush.OpacityProperty, fade);

        await Task.Delay(ArrowFadeOutDurationMs + 50);
        if (_arrowGeneration == currentGen)
            _arrowLayer.Children.Clear();
    }

    private void AddFlyingPiece(Piece piece, bool isWhiteBottom, int fromVr, int fromVc, int toVr, int toVc)
    {
        var (x1, z1) = GetSquareCenter(fromVr, fromVc);
        var (x2, z2) = GetSquareCenter(toVr, toVc);

        var slideEase = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var animX = new DoubleAnimation(x1, x2, TimeSpan.FromMilliseconds(MoveFlightDurationMs)) { EasingFunction = slideEase };
        var animZ = new DoubleAnimation(z1, z2, TimeSpan.FromMilliseconds(MoveFlightDurationMs)) { EasingFunction = slideEase };

        if (_isTopDown2D())
        {
            var scale = new ScaleTransform3D(1.0, 1.0, 1.0);
            var translate2D = new TranslateTransform3D(x1, 0, z1);
            var transformGroup = new Transform3DGroup();
            transformGroup.Children.Add(scale);
            transformGroup.Children.Add(translate2D);

            var piece2DVis = new ModelVisual3D
            {
                Content = new GeometryModel3D(_pieceFactory.Flying2DQuadMesh, _pieceFactory.GetOrCreate2DPieceMaterial(piece)),
                Transform = transformGroup
            };
            _flightLayer.Children.Add(piece2DVis);

            translate2D.BeginAnimation(TranslateTransform3D.OffsetXProperty, animX);
            translate2D.BeginAnimation(TranslateTransform3D.OffsetZProperty, animZ);

            var scalePulse = new DoubleAnimationUsingKeyFrames();
            scalePulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            scalePulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.20, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(MoveFlightDurationMs * 0.5)),
                new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            scalePulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(MoveFlightDurationMs)),
                new QuadraticEase { EasingMode = EasingMode.EaseIn }));

            scale.BeginAnimation(ScaleTransform3D.ScaleXProperty, scalePulse);
            scale.BeginAnimation(ScaleTransform3D.ScaleZProperty, scalePulse);
            return;
        }

        var translate = new TranslateTransform3D(x1, 0, z1);
        var pieceVis = new ModelVisual3D
        {
            Content = _pieceFactory.BuildPieceModel(piece, isWhiteBottom),
            Transform = translate
        };
        _flightLayer.Children.Add(pieceVis);

        var shadowTranslate = new TranslateTransform3D(x1, 0, z1);
        var shadowVis = new ModelVisual3D
        {
            Content = new GeometryModel3D(_pieceFactory.ShadowQuadMesh, _materials.Shadow),
            Transform = shadowTranslate
        };
        _flightLayer.Children.Add(shadowVis);

        translate.BeginAnimation(TranslateTransform3D.OffsetXProperty, animX);
        translate.BeginAnimation(TranslateTransform3D.OffsetZProperty, animZ);
        shadowTranslate.BeginAnimation(TranslateTransform3D.OffsetXProperty, animX);
        shadowTranslate.BeginAnimation(TranslateTransform3D.OffsetZProperty, animZ);

        var liftAnim = new DoubleAnimationUsingKeyFrames();
        liftAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        liftAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.82, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(MoveFlightDurationMs * 0.5)),
            new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        liftAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(MoveFlightDurationMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseIn }));

        translate.BeginAnimation(TranslateTransform3D.OffsetYProperty, liftAnim);
    }

    private static (double X, double Z) GetSquareCenter(int vr, int vc) => (vc - 3.5, vr - 3.5);
}