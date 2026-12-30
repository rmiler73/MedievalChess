using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using MedievalChess.Core.Models;
using MedievalChess.ViewModels;
using MedievalChess.Views.Styles;

namespace MedievalChess.Views;

public partial class GameBoardView : UserControl
{
    private const int MoveFlightDurationMs = 500;
    private const int ArrowVisibleDurationMs = 3000;
    private const int ArrowFadeOutDurationMs = 500;

    private const double MinCameraElevationDeg = 32.0;
    private const double MaxCameraElevationDeg = 87.0;
    private const double TopDown2DThresholdDeg = 68.0;

    private GameBoardViewModel? _viewModel;
    private bool _sceneBuilt;
    private bool? _lastCoordsWhiteBottom;
    private double _cameraElevationDeg = 42.2;

    private int _arrowGeneration;
    private int _flashGeneration;

    private bool IsTopDown2DMode => _cameraElevationDeg >= TopDown2DThresholdDeg;

    private readonly Dictionary<Visual3D, int> _visualToSquareIndex = [];
    private readonly Dictionary<ImageSource, Material> _piece2DMaterialCache = [];

    private readonly ModelVisual3D[] _tileVisuals = new ModelVisual3D[64];
    private readonly ModelVisual3D[] _highlightVisuals = new ModelVisual3D[64];
    private readonly ModelVisual3D[] _shadowVisuals = new ModelVisual3D[64];
    private readonly ModelVisual3D[] _pieceVisuals = new ModelVisual3D[64];
    private readonly ModelVisual3D[] _markerVisuals = new ModelVisual3D[64];

    private readonly ModelVisual3D _fileLabelsVisual = new();
    private readonly ModelVisual3D _rankLabelsVisual = new();
    private readonly ModelVisual3D _arrowLayerVisual = new();
    private readonly ModelVisual3D _flightLayerVisual = new();
    private readonly ModelVisual3D _flashLayerVisual = new();

    private readonly MeshGeometry3D _highlightQuadMesh = ChessPieceMeshFactory.CreateTexturedQuadXZ(-0.495, -0.495, 0.495, 0.495, 0.006);
    private readonly MeshGeometry3D _frameHighlightMesh = ChessPieceMeshFactory.CreateSquareFrame(0.49, 0.39, 0.008);
    private readonly MeshGeometry3D _shadowQuadMesh = ChessPieceMeshFactory.CreateTexturedQuadXZ(-0.46, -0.46, 0.46, 0.46, 0.011);
    private readonly MeshGeometry3D _piece2DQuadMesh = ChessPieceMeshFactory.CreateTexturedQuadXZ(-0.46, -0.46, 0.46, 0.46, 0.020);
    private readonly MeshGeometry3D _flying2DQuadMesh = ChessPieceMeshFactory.CreateTexturedQuadXZ(-0.46, -0.46, 0.46, 0.46, 0.038);
    private readonly MeshGeometry3D _safeMoveDiscMesh = ChessPieceMeshFactory.CreateFlatDisc(0.165, 0.028);
    private readonly MeshGeometry3D _riskyMoveDiscMesh = ChessPieceMeshFactory.CreateFlatDisc(0.185, 0.028);
    private readonly MeshGeometry3D _captureRingMesh = ChessPieceMeshFactory.CreateFlatRing(0.35, 0.45, 0.028);

    private Material[] _lightTileMats = null!;
    private Material[] _darkTileMats = null!;
    private Material _marquetryFrameTopMat = null!;
    private Material _frameSideWoodMat = null!;
    private Material _framePlinthWoodMat = null!;
    private Material _antiqueBrassMat = null!;
    private Material _manuscriptFloorMat = null!;
    private Material _shadowMat = null!;

    private Material _whiteMedievalMat = null!;
    private Material _blackMedievalMat = null!;
    private Material _whiteClassicMat = null!;
    private Material _blackClassicMat = null!;

    private Material _selectedHighlightMat = null!;
    private Material _lastMoveFromMat = null!;
    private Material _lastMoveToMat = null!;
    private Material _lastMoveToFrameMat = null!;
    private Material _hintHighlightMat = null!;
    private Material _checkHighlightMat = null!;
    private Material _threatenedFrameMat = null!;
    private Material _safeMoveMat = null!;
    private Material _riskyMoveMat = null!;

    public GameBoardView()
    {
        InitializeComponent();
        InitMaterials();
        BuildSceneOnce();
        UpdateCameraTransform();

        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => SyncEntireScene();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.BoardStateVisualsUpdated -= OnBoardStateVisualsUpdated;
            _viewModel.EngineMoveAnimationRequested -= OnEngineMoveAnimationRequested;
            _viewModel.EngineMoveLandingFlashRequested -= OnEngineMoveLandingFlashRequested;
            _viewModel.LastMoveArrowChanged -= OnLastMoveArrowChanged;
            _viewModel.ClearVisualEffectsRequested -= OnClearVisualEffectsRequested;
        }

        _viewModel = e.NewValue as GameBoardViewModel;

        if (_viewModel is not null)
        {
            _viewModel.BoardStateVisualsUpdated += OnBoardStateVisualsUpdated;
            _viewModel.EngineMoveAnimationRequested += OnEngineMoveAnimationRequested;
            _viewModel.EngineMoveLandingFlashRequested += OnEngineMoveLandingFlashRequested;
            _viewModel.LastMoveArrowChanged += OnLastMoveArrowChanged;
            _viewModel.ClearVisualEffectsRequested += OnClearVisualEffectsRequested;
            SyncEntireScene();
        }
    }

    private void InitMaterials()
    {
        _lightTileMats = WoodTextureFactory.GetLightTileTextures()
            .Select(tex => CreateHighGlossLacquerMaterial(tex, specularOpacity: 165, specularPower: 115))
            .ToArray();

        _darkTileMats = WoodTextureFactory.GetDarkTileTextures()
            .Select(tex => CreateHighGlossLacquerMaterial(tex, specularOpacity: 205, specularPower: 128))
            .ToArray();

        _marquetryFrameTopMat = CreateHighGlossLacquerMaterial(
            WoodTextureFactory.GetMarquetryFrameTopTexture(),
            specularOpacity: 185,
            specularPower: 120);

        _frameSideWoodMat = CreateHighGlossLacquerMaterial(
            WoodTextureFactory.GetFrameSideWoodTexture(),
            specularOpacity: 115,
            specularPower: 85);

        _framePlinthWoodMat = CreateGlossMaterial(
            Color.FromRgb(38, 22, 13),
            Color.FromArgb(90, 255, 236, 205),
            65);

        _antiqueBrassMat = CreateGlossMaterial(
            Color.FromRgb(166, 128, 58),
            Color.FromArgb(185, 255, 242, 194),
            72);

        // Stonowane podłoże z ryciną rękopisu — bez połysku, żeby nie konkurowało z planszą
        var floorBrush = new ImageBrush(WoodTextureFactory.GetManuscriptFloorTexture())
        {
            Stretch = Stretch.Fill,
            TileMode = TileMode.None
        };
        RenderOptions.SetBitmapScalingMode(floorBrush, BitmapScalingMode.HighQuality);
        floorBrush.Freeze();
        _manuscriptFloorMat = new DiffuseMaterial(floorBrush);
        _manuscriptFloorMat.Freeze();

        _whiteMedievalMat = CreateGlossMaterial(Color.FromRgb(239, 226, 198), Color.FromArgb(150, 255, 250, 236), 54);
        _blackMedievalMat = CreateGlossMaterial(Color.FromRgb(44, 35, 30), Color.FromArgb(170, 200, 168, 128), 58);

        _whiteClassicMat = CreateGlossMaterial(Color.FromRgb(232, 204, 156), Color.FromArgb(145, 255, 246, 222), 50);
        _blackClassicMat = CreateGlossMaterial(Color.FromRgb(34, 28, 26), Color.FromArgb(165, 185, 176, 168), 62);

        var shadowBrush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        shadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(182, 8, 5, 3), 0.0));
        shadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(118, 8, 5, 3), 0.56));
        shadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 8, 5, 3), 1.0));
        shadowBrush.Freeze();
        _shadowMat = new DiffuseMaterial(shadowBrush);
        _shadowMat.Freeze();

        _selectedHighlightMat = CreateFlatMaterial(Color.FromArgb(125, 245, 194, 52));
        _lastMoveFromMat = CreateFlatMaterial(Color.FromArgb(80, 245, 186, 52));
        _lastMoveToMat = CreateFlatMaterial(Color.FromArgb(115, 245, 200, 68));
        _lastMoveToFrameMat = CreateFlatMaterial(Color.FromArgb(215, 255, 240, 162));
        _hintHighlightMat = CreateFlatMaterial(Color.FromArgb(120, 52, 211, 153));
        _checkHighlightMat = CreateFlatMaterial(Color.FromArgb(170, 215, 34, 34));
        _threatenedFrameMat = CreateFlatMaterial(Color.FromArgb(205, 232, 69, 69));
        _safeMoveMat = CreateFlatMaterial(Color.FromArgb(195, 46, 155, 95));
        _riskyMoveMat = CreateFlatMaterial(Color.FromArgb(210, 224, 64, 36));
    }

    private void BuildSceneOnce()
    {
        if (_sceneBuilt)
            return;
        _sceneBuilt = true;

        // 1. Oświetlenie sali zamkowej
        var lightsGroup = new Model3DGroup();
        lightsGroup.Children.Add(new AmbientLight(Color.FromRgb(82, 71, 60)));
        lightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(238, 220, 194), new Vector3D(-0.38, -1.0, -0.58)));
        lightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(126, 126, 144), new Vector3D(0.48, -0.78, 0.56)));
        lightsGroup.Children.Add(new PointLight(Color.FromRgb(215, 192, 156), new Point3D(-2.6, 6.4, -3.4)) { Range = 28, ConstantAttenuation = 0.7, LinearAttenuation = 0.04 });
        BoardViewport.Children.Add(new ModelVisual3D { Content = lightsGroup });

        // 1b. Podłoże z ryciną rękopisu pod stołem (przesuwa się i pochyla wraz z kamerą)
        BoardViewport.Children.Add(new ModelVisual3D
        {
            Content = new GeometryModel3D(
                ChessPieceMeshFactory.CreateTexturedQuadXZ(-13.5, -13.5, 13.5, 13.5, -0.58),
                _manuscriptFloorMat)
        });

        // 2. Schodkowy, masywny korpus szachownicy z lakierowanym intarsjowanym blatem
        double half = WoodTextureFactory.BoardHalfExtent;
        var frameGroup = new Model3DGroup();

        frameGroup.Children.Add(new GeometryModel3D(
            ChessPieceMeshFactory.CreateTexturedQuadXZ(-half, -half, half, half, -0.006),
            _marquetryFrameTopMat));

        frameGroup.Children.Add(new GeometryModel3D(
            ChessPieceMeshFactory.CreateBox(-half, -0.11, -half, half, -0.008, half),
            _frameSideWoodMat));

        frameGroup.Children.Add(new GeometryModel3D(
            ChessPieceMeshFactory.CreateBox(-(half + 0.03), -0.16, -(half + 0.03), half + 0.03, -0.11, half + 0.03),
            _antiqueBrassMat));

        frameGroup.Children.Add(new GeometryModel3D(
            ChessPieceMeshFactory.CreateBox(-(half + 0.08), -0.44, -(half + 0.08), half + 0.08, -0.16, half + 0.08),
            _frameSideWoodMat));

        frameGroup.Children.Add(new GeometryModel3D(
            ChessPieceMeshFactory.CreateBox(-(half + 0.15), -0.55, -(half + 0.15), half + 0.15, -0.44, half + 0.15),
            _framePlinthWoodMat));

        BoardViewport.Children.Add(new ModelVisual3D { Content = frameGroup });

        // 3. 64 pola z lakierowanego forniru (Y = 0)
        var tileMesh = ChessPieceMeshFactory.CreateBox(-0.5, -0.025, -0.5, 0.5, 0.0, 0.5);
        for (int i = 0; i < 64; i++)
        {
            int vr = i / 8;
            int vc = i % 8;
            var (x, z) = GetSquareCenter(vr, vc);

            int variant = (vr * 5 + vc * 3) & 3;
            Material mat = ((vr + vc) % 2 == 0) ? _lightTileMats[variant] : _darkTileMats[variant];

            var tileVis = new ModelVisual3D
            {
                Content = new GeometryModel3D(tileMesh, mat),
                Transform = new TranslateTransform3D(x, 0, z)
            };

            _tileVisuals[i] = tileVis;
            _visualToSquareIndex[tileVis] = i;
            BoardViewport.Children.Add(tileVis);
        }

        // 4. Inkrustowane współrzędne na szerokiej ramie orzechowej
        BoardViewport.Children.Add(_fileLabelsVisual);
        BoardViewport.Children.Add(_rankLabelsVisual);

        // 5. Podświetlenia pól
        for (int i = 0; i < 64; i++)
        {
            var (x, z) = GetSquareCenter(i / 8, i % 8);
            var hlVis = new ModelVisual3D { Transform = new TranslateTransform3D(x, 0, z) };
            _highlightVisuals[i] = hlVis;
            _visualToSquareIndex[hlVis] = i;
            BoardViewport.Children.Add(hlVis);
        }

        // 6. Cienie kontaktowe pod figurami 3D
        for (int i = 0; i < 64; i++)
        {
            var (x, z) = GetSquareCenter(i / 8, i % 8);
            var shVis = new ModelVisual3D { Transform = new TranslateTransform3D(x, 0, z) };
            _shadowVisuals[i] = shVis;
            _visualToSquareIndex[shVis] = i;
            BoardViewport.Children.Add(shVis);
        }

        // 7. Figury na polach
        for (int i = 0; i < 64; i++)
        {
            var (x, z) = GetSquareCenter(i / 8, i % 8);
            var pieceVis = new ModelVisual3D { Transform = new TranslateTransform3D(x, 0, z) };
            _pieceVisuals[i] = pieceVis;
            _visualToSquareIndex[pieceVis] = i;
            BoardViewport.Children.Add(pieceVis);
        }

        // 8. Znaczniki legalnych ruchów i bić
        for (int i = 0; i < 64; i++)
        {
            var (x, z) = GetSquareCenter(i / 8, i % 8);
            var mkVis = new ModelVisual3D { Transform = new TranslateTransform3D(x, 0, z) };
            _markerVisuals[i] = mkVis;
            _visualToSquareIndex[mkVis] = i;
            BoardViewport.Children.Add(mkVis);
        }

        // 9. Warstwy dynamicznych efektów ruchu komputera
        BoardViewport.Children.Add(_flightLayerVisual);
        BoardViewport.Children.Add(_flashLayerVisual);
        BoardViewport.Children.Add(_arrowLayerVisual);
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

        bool isWhiteBottom = _viewModel.PlayAsWhite;
        if (_lastCoordsWhiteBottom != isWhiteBottom)
        {
            _lastCoordsWhiteBottom = isWhiteBottom;
            RebuildCoordinateLabels(isWhiteBottom);
        }

        bool isClassicSet = _viewModel.SelectedPieceSet.Equals(PieceSetProvider.ClassicSetName, StringComparison.OrdinalIgnoreCase);
        bool isTopDown2D = IsTopDown2DMode;

        for (int i = 0; i < 64; i++)
        {
            var sqVm = _viewModel.Squares[i];

            if (_tileVisuals[i].Content is GeometryModel3D tileModel)
            {
                int variant = (sqVm.Position.Row * 5 + sqVm.Position.Col * 3) & 3;
                tileModel.Material = sqVm.IsLightSquare ? _lightTileMats[variant] : _darkTileMats[variant];
            }

            var hlGroup = new Model3DGroup();
            if (sqVm.IsLastMoveFrom)
                hlGroup.Children.Add(new GeometryModel3D(_highlightQuadMesh, _lastMoveFromMat));

            if (sqVm.IsLastMoveTo)
            {
                hlGroup.Children.Add(new GeometryModel3D(_highlightQuadMesh, _lastMoveToMat));
                hlGroup.Children.Add(new GeometryModel3D(_frameHighlightMesh, _lastMoveToFrameMat));
            }

            if (sqVm.IsSelected)
            {
                hlGroup.Children.Add(new GeometryModel3D(_highlightQuadMesh, _selectedHighlightMat));
                hlGroup.Children.Add(new GeometryModel3D(_frameHighlightMesh, _lastMoveToFrameMat));
            }

            if (sqVm.IsThreatened)
                hlGroup.Children.Add(new GeometryModel3D(_frameHighlightMesh, _threatenedFrameMat));

            if (sqVm.IsHintSquare)
                hlGroup.Children.Add(new GeometryModel3D(_highlightQuadMesh, _hintHighlightMat));

            if (sqVm.IsKingInCheck)
                hlGroup.Children.Add(new GeometryModel3D(_highlightQuadMesh, _checkHighlightMat));

            _highlightVisuals[i].Content = hlGroup.Children.Count > 0 ? hlGroup : null;

            if (sqVm.Piece is { } piece)
            {
                if (isTopDown2D && sqVm.PieceImage is not null)
                {
                    _shadowVisuals[i].Content = null;
                    _pieceVisuals[i].Content = new GeometryModel3D(
                        _piece2DQuadMesh,
                        GetOrCreate2DPieceMaterial(sqVm.PieceImage));
                }
                else
                {
                    _shadowVisuals[i].Content = new GeometryModel3D(_shadowQuadMesh, _shadowMat);
                    _pieceVisuals[i].Content = BuildPieceModel(piece, isClassicSet, isWhiteBottom);
                }
            }
            else
            {
                _shadowVisuals[i].Content = null;
                _pieceVisuals[i].Content = null;
            }

            if (sqVm.IsRiskyMoveMarker)
                _markerVisuals[i].Content = new GeometryModel3D(_riskyMoveDiscMesh, _riskyMoveMat);
            else if (sqVm.IsSafeCaptureMarker)
                _markerVisuals[i].Content = new GeometryModel3D(_captureRingMesh, _safeMoveMat);
            else if (sqVm.IsSafeMoveMarker)
                _markerVisuals[i].Content = new GeometryModel3D(_safeMoveDiscMesh, _safeMoveMat);
            else
                _markerVisuals[i].Content = null;
        }
    }

    private Material GetOrCreate2DPieceMaterial(ImageSource source)
    {
        if (_piece2DMaterialCache.TryGetValue(source, out var cached))
            return cached;

        const int texSize = 256;
        double sw = source.Width > 0 ? source.Width : texSize;
        double sh = source.Height > 0 ? source.Height : texSize;
        double scale = Math.Min(texSize / sw, texSize / sh);
        double dw = sw * scale;
        double dh = sh * scale;

        var dv = new DrawingVisual();
        using (DrawingContext dc = dv.RenderOpen())
        {
            dc.DrawImage(source, new Rect((texSize - dw) / 2.0, (texSize - dh) / 2.0, dw, dh));
        }

        var rtb = new RenderTargetBitmap(texSize, texSize, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();

        var brush = new ImageBrush(rtb) { Stretch = Stretch.Uniform };
        brush.Freeze();

        var mat = new DiffuseMaterial(brush);
        mat.Freeze();

        _piece2DMaterialCache[source] = mat;
        return mat;
    }

    private Model3D BuildPieceModel(Piece piece, bool isClassicSet, bool isWhiteBottom)
    {
        Material mat = (piece.Color, isClassicSet) switch
        {
            (PieceColor.White, true) => _whiteClassicMat,
            (PieceColor.White, false) => _whiteMedievalMat,
            (PieceColor.Black, true) => _blackClassicMat,
            _ => _blackMedievalMat
        };

        var model = new GeometryModel3D(ChessPieceMeshFactory.GetPieceMesh(piece.Type), mat);

        if (piece.Type == PieceType.Knight)
        {
            bool facesAwayFromPlayer = (piece.Color == PieceColor.White) == isWhiteBottom;
            if (!facesAwayFromPlayer)
                model.Transform = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), 180.0));
        }

        return model;
    }

    private void RebuildCoordinateLabels(bool isWhiteBottom)
    {
        string[] files = isWhiteBottom
            ? ["a", "b", "c", "d", "e", "f", "g", "h"]
            : ["h", "g", "f", "e", "d", "c", "b", "a"];

        string[] ranks = isWhiteBottom
            ? ["8", "7", "6", "5", "4", "3", "2", "1"]
            : ["1", "2", "3", "4", "5", "6", "7", "8"];

        var fileTex = RenderLabelStrip(files, horizontal: true);
        var rankTex = RenderLabelStrip(ranks, horizontal: false);

        var fileBrush = new ImageBrush(fileTex);
        fileBrush.Freeze();
        var fileMat = new DiffuseMaterial(fileBrush);
        fileMat.Freeze();

        var rankBrush = new ImageBrush(rankTex);
        rankBrush.Freeze();
        var rankMat = new DiffuseMaterial(rankBrush);
        rankMat.Freeze();

        _fileLabelsVisual.Content = new GeometryModel3D(
            ChessPieceMeshFactory.CreateTexturedQuadXZ(-4.0, 4.30, 4.0, 4.65, -0.002),
            fileMat);

        _rankLabelsVisual.Content = new GeometryModel3D(
            ChessPieceMeshFactory.CreateTexturedQuadXZ(-4.65, -4.0, -4.30, 4.0, -0.002),
            rankMat);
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
                var ftShadow = new FormattedText(
                    labels[i],
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    33,
                    engraveShadow,
                    dpiScale);

                var ftMain = new FormattedText(
                    labels[i],
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    33,
                    inlayBrush,
                    dpiScale);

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
        if (_viewModel is null)
            return;

        int sqIndex = HitTestSquareIndex(e.GetPosition(BoardViewport));
        if (sqIndex >= 0 && sqIndex < _viewModel.Squares.Count)
            _viewModel.SquareClickCommand.Execute(_viewModel.Squares[sqIndex]);
    }

    private void OnViewportMouseMove(object sender, MouseEventArgs e)
    {
        int sqIndex = HitTestSquareIndex(e.GetPosition(BoardViewport));
        BoardViewport.Cursor = sqIndex >= 0 ? Cursors.Hand : Cursors.Arrow;
    }

    private void OnViewportMouseWheel(object sender, MouseWheelEventArgs e)
    {
        bool wasTopDown2D = IsTopDown2DMode;

        _cameraElevationDeg = Math.Clamp(
            _cameraElevationDeg + (e.Delta > 0 ? 3.5 : -3.5),
            MinCameraElevationDeg,
            MaxCameraElevationDeg);

        UpdateCameraTransform();

        if (wasTopDown2D != IsTopDown2DMode)
            SyncEntireScene();
    }

    private void UpdateCameraTransform()
    {
        double rad = _cameraElevationDeg * Math.PI / 180.0;
        double tTop = Math.Clamp((_cameraElevationDeg - 42.0) / (MaxCameraElevationDeg - 42.0), 0.0, 1.0);
        double distance = 16.25 + 0.80 * tTop;
        double lookYOffset = -0.14 * (1.0 - tTop);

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

    private void OnLastMoveArrowChanged(MoveArrowVisual? arrow)
    {
        int currentGen = ++_arrowGeneration;
        _arrowLayerVisual.Children.Clear();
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

        _arrowLayerVisual.Children.Add(new ModelVisual3D { Content = group });

        outlineBrush.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(0.0, 0.85, TimeSpan.FromMilliseconds(200)));
        mainBrush.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(0.0, 0.90, TimeSpan.FromMilliseconds(200)));

        FadeOutAndClearArrowAsync(outlineBrush, mainBrush, currentGen);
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
            _arrowLayerVisual.Children.Clear();
    }

    private async Task OnEngineMoveAnimationRequested(EngineMoveVisual visual, CancellationToken ct)
    {
        _flightLayerVisual.Children.Clear();

        bool isClassicSet = _viewModel?.SelectedPieceSet.Equals(PieceSetProvider.ClassicSetName, StringComparison.OrdinalIgnoreCase) ?? false;
        bool isWhiteBottom = _viewModel?.PlayAsWhite ?? true;

        var arrow = visual.Arrow;
        AddFlyingPiece(visual.MovingPiece, visual.PieceImage, isClassicSet, isWhiteBottom,
            arrow.FromVisualRow, arrow.FromVisualCol, arrow.ToVisualRow, arrow.ToVisualCol);

        if (visual.RookPiece is { } rook && visual.RookImage is not null)
        {
            AddFlyingPiece(rook, visual.RookImage, isClassicSet, isWhiteBottom,
                visual.RookFromVisualRow, visual.RookFromVisualCol,
                visual.RookToVisualRow, visual.RookToVisualCol);
        }

        try
        {
            await Task.Delay(MoveFlightDurationMs, ct);
        }
        finally
        {
            _flightLayerVisual.Children.Clear();
        }
    }

    private void AddFlyingPiece(
        Piece piece,
        ImageSource pieceImage,
        bool isClassicSet,
        bool isWhiteBottom,
        int fromVr, int fromVc,
        int toVr, int toVc)
    {
        var (x1, z1) = GetSquareCenter(fromVr, fromVc);
        var (x2, z2) = GetSquareCenter(toVr, toVc);

        var slideEase = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var animX = new DoubleAnimation(x1, x2, TimeSpan.FromMilliseconds(MoveFlightDurationMs)) { EasingFunction = slideEase };
        var animZ = new DoubleAnimation(z1, z2, TimeSpan.FromMilliseconds(MoveFlightDurationMs)) { EasingFunction = slideEase };

        if (IsTopDown2DMode)
        {
            var scale = new ScaleTransform3D(1.0, 1.0, 1.0);
            var translate2D = new TranslateTransform3D(x1, 0, z1);
            var transformGroup = new Transform3DGroup();
            transformGroup.Children.Add(scale);
            transformGroup.Children.Add(translate2D);

            var piece2DVis = new ModelVisual3D
            {
                Content = new GeometryModel3D(_flying2DQuadMesh, GetOrCreate2DPieceMaterial(pieceImage)),
                Transform = transformGroup
            };
            _flightLayerVisual.Children.Add(piece2DVis);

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
            Content = BuildPieceModel(piece, isClassicSet, isWhiteBottom),
            Transform = translate
        };
        _flightLayerVisual.Children.Add(pieceVis);

        var shadowTranslate = new TranslateTransform3D(x1, 0, z1);
        var shadowVis = new ModelVisual3D
        {
            Content = new GeometryModel3D(_shadowQuadMesh, _shadowMat),
            Transform = shadowTranslate
        };
        _flightLayerVisual.Children.Add(shadowVis);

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

    private async void OnEngineMoveLandingFlashRequested(EngineMoveVisual visual)
    {
        int currentGen = ++_flashGeneration;
        _flashLayerVisual.Children.Clear();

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
        _flashLayerVisual.Children.Add(ringVis);

        var expandEase = new CubicEase { EasingMode = EasingMode.EaseOut };
        var scaleAnim = new DoubleAnimation(0.45, 1.65, TimeSpan.FromMilliseconds(480)) { EasingFunction = expandEase };
        var fadeAnim = new DoubleAnimation(0.95, 0.0, TimeSpan.FromMilliseconds(480)) { EasingFunction = expandEase };

        ringScale.BeginAnimation(ScaleTransform3D.ScaleXProperty, scaleAnim);
        ringScale.BeginAnimation(ScaleTransform3D.ScaleZProperty, scaleAnim);
        ringBrush.BeginAnimation(Brush.OpacityProperty, fadeAnim);

        await Task.Delay(520);
        if (_flashGeneration == currentGen)
            _flashLayerVisual.Children.Clear();
    }

    private void OnClearVisualEffectsRequested()
    {
        _arrowGeneration++;
        _flashGeneration++;
        _arrowLayerVisual.Children.Clear();
        _flightLayerVisual.Children.Clear();
        _flashLayerVisual.Children.Clear();
    }

    private static (double X, double Z) GetSquareCenter(int vr, int vc)
    {
        return (vc - 3.5, vr - 3.5);
    }

    private static Material CreateHighGlossLacquerMaterial(BitmapSource texture, byte specularOpacity, double specularPower)
    {
        var brush = new ImageBrush(texture)
        {
            Stretch = Stretch.Fill,
            TileMode = TileMode.None
        };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        brush.Freeze();

        var group = new MaterialGroup();
        group.Children.Add(new DiffuseMaterial(brush));
        group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb((byte)(specularOpacity / 3), 255, 240, 210)), 26));
        group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(specularOpacity, 255, 252, 244)), specularPower));
        group.Freeze();
        return group;
    }

    private static Material CreateGlossMaterial(Color baseColor, Color specularColor, double specularPower)
    {
        var group = new MaterialGroup();
        group.Children.Add(new DiffuseMaterial(new SolidColorBrush(baseColor)));
        group.Children.Add(new SpecularMaterial(new SolidColorBrush(specularColor), specularPower));
        group.Freeze();
        return group;
    }

    private static Material CreateFlatMaterial(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var mat = new DiffuseMaterial(brush);
        mat.Freeze();
        return mat;
    }
}