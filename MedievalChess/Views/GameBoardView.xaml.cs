using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using MedievalChess.Audio;
using MedievalChess.ViewModels;

namespace MedievalChess.Views;

public partial class GameBoardView : UserControl
{
    private const double FloorHalfExtent = 11.4;
    private const double MinCameraElevationDeg = 32.0;
    private const double MaxCameraElevationDeg = 87.0;
    private const double TopDown2DThresholdDeg = 68.0;

    private readonly SetupDropAudioService _setupDropAudio = new();
    private readonly BoardMaterials _materials;
    private readonly PieceVisual3DFactory _pieceFactory;
    private readonly BoardEffectsController _effects;
    private readonly BoardSetupAnimator _setupAnimator;

    private readonly Dictionary<Visual3D, int> _visualToSquareIndex = [];

    private readonly ModelVisual3D _boardRootVisual = new();
    private readonly ModelVisual3D[] _tileVisuals = new ModelVisual3D[64];
    private readonly ModelVisual3D[] _highlightVisuals = new ModelVisual3D[64];
    private readonly ModelVisual3D[] _shadowVisuals = new ModelVisual3D[64];
    private readonly ModelVisual3D[] _pieceVisuals = new ModelVisual3D[64];
    private readonly ModelVisual3D[] _markerVisuals = new ModelVisual3D[64];

    private readonly ModelVisual3D _fileLabelsVisual = new();
    private readonly ModelVisual3D _rankLabelsVisual = new();
    private readonly ModelVisual3D _setupLayerVisual = new();
    private readonly ModelVisual3D _arrowLayerVisual = new();
    private readonly ModelVisual3D _flightLayerVisual = new();
    private readonly ModelVisual3D _flashLayerVisual = new();

    private readonly MeshGeometry3D _highlightQuadMesh = ChessPieceMeshFactory.CreateTexturedQuadXZ(-0.495, -0.495, 0.495, 0.495, 0.006);
    private readonly MeshGeometry3D _frameHighlightMesh = ChessPieceMeshFactory.CreateSquareFrame(0.49, 0.39, 0.008);
    private readonly MeshGeometry3D _safeMoveDiscMesh = ChessPieceMeshFactory.CreateFlatDisc(0.165, 0.028);
    private readonly MeshGeometry3D _riskyMoveDiscMesh = ChessPieceMeshFactory.CreateFlatDisc(0.185, 0.028);
    private readonly MeshGeometry3D _captureRingMesh = ChessPieceMeshFactory.CreateFlatRing(0.410, 0.488, 0.028);

    private GameBoardViewModel? _viewModel;
    private bool _sceneBuilt;
    private bool? _lastCoordsWhiteBottom;
    private double _cameraElevationDeg = 50.0;

    private bool IsTopDown2DMode => _cameraElevationDeg >= TopDown2DThresholdDeg;

    public GameBoardView()
    {
        InitializeComponent();

        _materials = new BoardMaterials();
        _pieceFactory = new PieceVisual3DFactory(_materials);
        _effects = new BoardEffectsController(
            _arrowLayerVisual,
            _flightLayerVisual,
            _flashLayerVisual,
            _materials,
            _pieceFactory,
            () => IsTopDown2DMode,
            () => _viewModel?.PlayAsWhite ?? true);
        _setupAnimator = new BoardSetupAnimator(
            _setupLayerVisual,
            _materials,
            _pieceFactory,
            _setupDropAudio,
            () => IsTopDown2DMode,
            SyncEntireScene,
            ApplySquarePieceVisual);

        BuildSceneOnce();
        UpdateCameraTransform();

        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => SyncEntireScene();
        Unloaded += (_, _) => _setupDropAudio.StopAndRelease();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
                _setupDropAudio.StopAndRelease();
        };
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.BoardStateVisualsUpdated -= OnBoardStateVisualsUpdated;
            _viewModel.BoardSetupAnimationRequested -= OnBoardSetupAnimationRequested;
            _viewModel.EngineMoveAnimationRequested -= _effects.AnimateEngineMoveAsync;
            _viewModel.EngineMoveLandingFlashRequested -= _effects.ShowLandingFlash;
            _viewModel.LastMoveArrowChanged -= _effects.ShowMoveArrow;
            _viewModel.ClearVisualEffectsRequested -= OnClearVisualEffectsRequested;
        }

        _setupAnimator.Cancel();

        _viewModel = e.NewValue as GameBoardViewModel;

        if (_viewModel is not null)
        {
            _viewModel.BoardStateVisualsUpdated += OnBoardStateVisualsUpdated;
            _viewModel.BoardSetupAnimationRequested += OnBoardSetupAnimationRequested;
            _viewModel.EngineMoveAnimationRequested += _effects.AnimateEngineMoveAsync;
            _viewModel.EngineMoveLandingFlashRequested += _effects.ShowLandingFlash;
            _viewModel.LastMoveArrowChanged += _effects.ShowMoveArrow;
            _viewModel.ClearVisualEffectsRequested += OnClearVisualEffectsRequested;
            SyncEntireScene();
        }
    }

    private void BuildSceneOnce()
    {
        if (_sceneBuilt)
            return;
        _sceneBuilt = true;

        // Oświetlenie studyjne (zawsze aktywne, także pod oknem wyboru koloru)
        var lightsGroup = new Model3DGroup();
        lightsGroup.Children.Add(new AmbientLight(Color.FromRgb(82, 78, 70)));
        lightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(238, 224, 200), new Vector3D(-0.68, -0.82, -0.44)));
        lightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(104, 114, 134), new Vector3D(0.66, -0.54, -0.34)));
        lightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(168, 150, 116), new Vector3D(0.08, -0.28, 0.96)));
        lightsGroup.Children.Add(new PointLight(Color.FromRgb(135, 122, 102), new Point3D(-4.8, 9.2, -5.8))
        {
            Range = 30,
            ConstantAttenuation = 0.85,
            LinearAttenuation = 0.045
        });
        BoardViewport.Children.Add(new ModelVisual3D { Content = lightsGroup });

        // Podłoże z grafiką średniowiecznego manuskryptu
        BoardViewport.Children.Add(new ModelVisual3D
        {
            Content = new GeometryModel3D(
                ChessPieceMeshFactory.CreateTexturedQuadXZ(-FloorHalfExtent, -FloorHalfExtent, FloorHalfExtent, FloorHalfExtent, -0.58),
                _materials.ManuscriptFloor)
        });

        // Korpus szachownicy (podpinany dopiero po wyborze koloru)
        double half = WoodTextureFactory.BoardHalfExtent;
        var frameGroup = new Model3DGroup();
        frameGroup.Children.Add(new GeometryModel3D(
            ChessPieceMeshFactory.CreateTexturedQuadXZ(-half, -half, half, half, -0.006),
            _materials.MarquetryFrameTop));
        frameGroup.Children.Add(new GeometryModel3D(
            ChessPieceMeshFactory.CreateBox(-half, -0.11, -half, half, -0.008, half),
            _materials.FrameSideWood));
        frameGroup.Children.Add(new GeometryModel3D(
            ChessPieceMeshFactory.CreateBox(-(half + 0.03), -0.16, -(half + 0.03), half + 0.03, -0.11, half + 0.03),
            _materials.AntiqueBrass));
        frameGroup.Children.Add(new GeometryModel3D(
            ChessPieceMeshFactory.CreateBox(-(half + 0.08), -0.44, -(half + 0.08), half + 0.08, -0.16, half + 0.08),
            _materials.FrameSideWood));
        frameGroup.Children.Add(new GeometryModel3D(
            ChessPieceMeshFactory.CreateBox(-(half + 0.15), -0.55, -(half + 0.15), half + 0.15, -0.44, half + 0.15),
            _materials.FramePlinthWood));
        _boardRootVisual.Children.Add(new ModelVisual3D { Content = frameGroup });

        var tileMesh = ChessPieceMeshFactory.CreateBox(-0.5, -0.025, -0.5, 0.5, 0.0, 0.5);
        InitSquareLayer(_tileVisuals, i =>
        {
            int vr = i / 8;
            int vc = i % 8;
            int variant = (vr * 5 + vc * 3) & 3;
            Material mat = ((vr + vc) % 2 == 0) ? _materials.LightTiles[variant] : _materials.DarkTiles[variant];
            return new GeometryModel3D(tileMesh, mat);
        });

        _boardRootVisual.Children.Add(_fileLabelsVisual);
        _boardRootVisual.Children.Add(_rankLabelsVisual);

        InitSquareLayer(_highlightVisuals);
        InitSquareLayer(_shadowVisuals);
        InitSquareLayer(_pieceVisuals);
        InitSquareLayer(_markerVisuals);

        _boardRootVisual.Children.Add(_setupLayerVisual);
        _boardRootVisual.Children.Add(_flightLayerVisual);
        _boardRootVisual.Children.Add(_flashLayerVisual);
        _boardRootVisual.Children.Add(_arrowLayerVisual);
    }

    private void InitSquareLayer(ModelVisual3D[] layer, Func<int, Model3D>? contentFactory = null)
    {
        for (int i = 0; i < 64; i++)
        {
            double x = (i % 8) - 3.5;
            double z = (i / 8) - 3.5;
            var vis = new ModelVisual3D
            {
                Content = contentFactory?.Invoke(i),
                Transform = new TranslateTransform3D(x, 0, z)
            };

            layer[i] = vis;
            _visualToSquareIndex[vis] = i;
            _boardRootVisual.Children.Add(vis);
        }
    }

    private void SetBoardVisible(bool visible)
    {
        bool isAttached = BoardViewport.Children.Contains(_boardRootVisual);
        if (visible && !isAttached)
            BoardViewport.Children.Add(_boardRootVisual);
        else if (!visible && isAttached)
            BoardViewport.Children.Remove(_boardRootVisual);
    }

    private void OnBoardStateVisualsUpdated()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(SyncEntireScene);
            return;
        }

        SyncEntireScene();
    }

    private void SyncEntireScene()
    {
        if (_viewModel is null || _viewModel.Squares.Count != 64)
            return;

        bool showBoard = !_viewModel.IsColorSelectionPending;
        SetBoardVisible(showBoard);
        if (!showBoard)
            return;

        bool isWhiteBottom = _viewModel.PlayAsWhite;
        if (_lastCoordsWhiteBottom != isWhiteBottom)
        {
            _lastCoordsWhiteBottom = isWhiteBottom;
            RebuildCoordinateLabels(isWhiteBottom);
        }

        bool isTopDown2D = IsTopDown2DMode;

        for (int i = 0; i < 64; i++)
        {
            var sqVm = _viewModel.Squares[i];

            if (_tileVisuals[i].Content is GeometryModel3D tileModel)
            {
                int variant = (sqVm.Position.Row * 5 + sqVm.Position.Col * 3) & 3;
                tileModel.Material = sqVm.IsLightSquare ? _materials.LightTiles[variant] : _materials.DarkTiles[variant];
            }

            var hlGroup = new Model3DGroup();
            if (sqVm.IsLastMoveFrom)
                hlGroup.Children.Add(new GeometryModel3D(_highlightQuadMesh, _materials.LastMoveFrom));

            if (sqVm.IsLastMoveTo)
            {
                hlGroup.Children.Add(new GeometryModel3D(_highlightQuadMesh, _materials.LastMoveTo));
                hlGroup.Children.Add(new GeometryModel3D(_frameHighlightMesh, _materials.LastMoveToFrame));
            }

            if (sqVm.IsSelected)
            {
                hlGroup.Children.Add(new GeometryModel3D(_highlightQuadMesh, _materials.SelectedHighlight));
                hlGroup.Children.Add(new GeometryModel3D(_frameHighlightMesh, _materials.LastMoveToFrame));
            }

            if (sqVm.IsThreatened)
                hlGroup.Children.Add(new GeometryModel3D(_frameHighlightMesh, _materials.ThreatenedFrame));

            if (sqVm.IsHintSquare)
                hlGroup.Children.Add(new GeometryModel3D(_highlightQuadMesh, _materials.HintHighlight));

            if (sqVm.IsKingInCheck)
                hlGroup.Children.Add(new GeometryModel3D(_highlightQuadMesh, _materials.CheckHighlight));

            _highlightVisuals[i].Content = hlGroup.Children.Count > 0 ? hlGroup : null;

            ApplySquarePieceVisual(i, isWhiteBottom, isTopDown2D);

            if (sqVm.IsRiskyMoveMarker)
                _markerVisuals[i].Content = new GeometryModel3D(_riskyMoveDiscMesh, _materials.RiskyMove);
            else if (sqVm.IsSafeCaptureMarker)
                _markerVisuals[i].Content = new GeometryModel3D(_captureRingMesh, _materials.SafeMove);
            else if (sqVm.IsSafeMoveMarker)
                _markerVisuals[i].Content = new GeometryModel3D(_safeMoveDiscMesh, _materials.SafeMove);
            else
                _markerVisuals[i].Content = null;
        }
    }

    private void ApplySquarePieceVisual(int i, bool isWhiteBottom, bool isTopDown2D)
    {
        if (_viewModel is null || i < 0 || i >= _viewModel.Squares.Count)
            return;

        if ((_viewModel.IsSettingUpBoard && !_setupAnimator.IsAnimating) || _setupAnimator.IsSquarePending(i))
        {
            _shadowVisuals[i].Content = null;
            _pieceVisuals[i].Content = null;
            return;
        }

        if (_viewModel.Squares[i].Piece is { } piece)
        {
            if (isTopDown2D)
            {
                _shadowVisuals[i].Content = null;
                _pieceVisuals[i].Content = new GeometryModel3D(
                    _pieceFactory.Piece2DQuadMesh,
                    _pieceFactory.GetOrCreate2DPieceMaterial(piece));
            }
            else
            {
                _shadowVisuals[i].Content = new GeometryModel3D(_pieceFactory.ShadowQuadMesh, _materials.Shadow);
                _pieceVisuals[i].Content = _pieceFactory.BuildPieceModel(piece, isWhiteBottom);
            }
        }
        else
        {
            _shadowVisuals[i].Content = null;
            _pieceVisuals[i].Content = null;
        }
    }

    private Task OnBoardSetupAnimationRequested(CancellationToken externalCt)
    {
        if (_viewModel is null || _viewModel.Squares.Count != 64)
            return Task.CompletedTask;

        return _setupAnimator.RunAsync(
            _viewModel.Squares,
            _viewModel.PlayAsWhite,
            () => _viewModel is { } vm ? (vm.SoundEffectsEnabled, vm.MasterVolumePercent) : (false, 0),
            externalCt);
    }

    private void OnClearVisualEffectsRequested()
    {
        _setupAnimator.Cancel();
        _effects.ClearAll();
    }

    private void RebuildCoordinateLabels(bool isWhiteBottom)
    {
        string[] files = isWhiteBottom
            ? ["a", "b", "c", "d", "e", "f", "g", "h"]
            : ["h", "g", "f", "e", "d", "c", "b", "a"];

        string[] ranks = isWhiteBottom
            ? ["8", "7", "6", "5", "4", "3", "2", "1"]
            : ["1", "2", "3", "4", "5", "6", "7", "8"];

        var fileBrush = new ImageBrush(RenderLabelStrip(files, horizontal: true));
        fileBrush.Freeze();
        var fileMat = new DiffuseMaterial(fileBrush);
        fileMat.Freeze();

        var rankBrush = new ImageBrush(RenderLabelStrip(ranks, horizontal: false));
        rankBrush.Freeze();
        var rankMat = new DiffuseMaterial(rankBrush);
        rankMat.Freeze();

        _fileLabelsVisual.Content = new GeometryModel3D(
            ChessPieceMeshFactory.CreateTexturedQuadXZ(-4.0, 4.30, 4.0, 4.65, -0.002), fileMat);
        _rankLabelsVisual.Content = new GeometryModel3D(
            ChessPieceMeshFactory.CreateTexturedQuadXZ(-4.65, -4.0, -4.30, 4.0, -0.002), rankMat);
    }

    private RenderTargetBitmap RenderLabelStrip(string[] labels, bool horizontal)
    {
        int width = horizontal ? 800 : 64;
        int height = horizontal ? 64 : 800;

        var dv = new DrawingVisual();
        double dpiScale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface(new FontFamily("Georgia"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var inlayBrush = new SolidColorBrush(Color.FromRgb(234, 203, 140));
        var engraveShadow = new SolidColorBrush(Color.FromArgb(200, 18, 10, 5));
        inlayBrush.Freeze();
        engraveShadow.Freeze();

        using (DrawingContext dc = dv.RenderOpen())
        {
            for (int i = 0; i < 8; i++)
            {
                var ftShadow = new FormattedText(labels[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 33, engraveShadow, dpiScale);
                var ftMain = new FormattedText(labels[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 33, inlayBrush, dpiScale);

                double cellX = horizontal ? i * 100.0 + (100.0 - ftMain.Width) / 2.0 : (64.0 - ftMain.Width) / 2.0;
                double cellY = horizontal ? (64.0 - ftMain.Height) / 2.0 : i * 100.0 + (100.0 - ftMain.Height) / 2.0;

                dc.DrawText(ftShadow, new Point(cellX + 1.5, cellY + 1.5));
                dc.DrawText(ftMain, new Point(cellX, cellY));
            }
        }

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private void OnViewportMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel is null || _viewModel.IsColorSelectionPending)
            return;

        if (_setupAnimator.IsAnimating || _viewModel.IsSettingUpBoard)
        {
            _setupAnimator.Skip();
            return;
        }

        int sqIndex = HitTestSquareIndex(e.GetPosition(BoardViewport));
        if (sqIndex >= 0 && sqIndex < _viewModel.Squares.Count)
            _viewModel.SquareClickCommand.Execute(_viewModel.Squares[sqIndex]);
    }

    private void OnViewportMouseMove(object sender, MouseEventArgs e)
    {
        if (_viewModel is null || _viewModel.IsColorSelectionPending || _setupAnimator.IsAnimating || _viewModel.IsSettingUpBoard)
        {
            BoardViewport.Cursor = Cursors.Arrow;
            return;
        }

        BoardViewport.Cursor = HitTestSquareIndex(e.GetPosition(BoardViewport)) >= 0 ? Cursors.Hand : Cursors.Arrow;
    }

    private void OnViewportMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_viewModel?.IsColorSelectionPending == true)
            return;

        bool wasTopDown2D = IsTopDown2DMode;
        _cameraElevationDeg = Math.Clamp(_cameraElevationDeg + (e.Delta > 0 ? 3.5 : -3.5), MinCameraElevationDeg, MaxCameraElevationDeg);
        UpdateCameraTransform();

        if (wasTopDown2D != IsTopDown2DMode)
            SyncEntireScene();
    }

    private void UpdateCameraTransform()
    {
        double rad = _cameraElevationDeg * Math.PI / 180.0;
        double tTop = Math.Clamp((_cameraElevationDeg - 42.0) / (MaxCameraElevationDeg - 42.0), 0.0, 1.0);
        double distance = 16.25 + 0.85 * tTop;
        double lookYOffset = -0.10 * (1.0 - tTop);

        double y = Math.Sin(rad) * distance;
        double z = Math.Cos(rad) * distance;

        BoardCamera.Position = new Point3D(0, y, z);
        BoardCamera.LookDirection = new Vector3D(0, -y + lookYOffset, -z);
    }

    private int HitTestSquareIndex(Point mousePos)
    {
        int foundIndex = -1;
        VisualTreeHelper.HitTest(
            BoardViewport,
            null,
            result =>
            {
                if (result is RayMeshGeometry3DHitTestResult rayHit &&
                    _visualToSquareIndex.TryGetValue(rayHit.VisualHit, out int idx))
                {
                    foundIndex = idx;
                    return HitTestResultBehavior.Stop;
                }
                return HitTestResultBehavior.Continue;
            },
            new PointHitTestParameters(mousePos));

        return foundIndex;
    }
}