using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using MedievalChess.Audio;
using MedievalChess.Core.Models;
using MedievalChess.ViewModels;
using MedievalChess.Views.Styles;

namespace MedievalChess.Views;

public partial class GameBoardView : UserControl
{
    private const int MoveFlightDurationMs = 500;
    private const int ArrowVisibleDurationMs = 3000;
    private const int ArrowFadeOutDurationMs = 500;

    // Rozmiar grafiki pergaminowej pod szachownicą (plecionka okala cokół, a wić roślinna wypełnia marginesy ekranu)
    private const double FloorHalfExtent = 11.4;

    // Parametry animacji początkowego rozstawiania bierek (wszystkie w jednym miejscu do łatwego strojenia)
    private const int SetupInitialPauseMs = 450;
    private const int SetupBackRankStepMs = 80;
    private const int SetupPawnStepMs = 60;
    private const int SetupBetweenRanksPauseMs = 110;
    private const int SetupBetweenSidesPauseMs = 180;
    private const double SetupDropStartHeight = 10.2;
    private const int SetupPieceFallMs = 280;
    private const int SetupPieceBounceUpMs = 65;
    private const int SetupPieceSettleMs = 55;
    private const int SetupPieceTotalDropMs = SetupPieceFallMs + SetupPieceBounceUpMs + SetupPieceSettleMs;

    private const double MinCameraElevationDeg = 32.0;
    private const double MaxCameraElevationDeg = 87.0;
    private const double TopDown2DThresholdDeg = 68.0;

    // Parametry cokołu kontrastowego pod każdą figurą 3D (powyżej podświetleń 0.006–0.011)
    private const double PlinthBottomY = 0.012;
    private const double PlinthHeight = 0.048;
    private const double PlinthTopY = PlinthBottomY + PlinthHeight;
    private const double PlinthRimMargin = 0.042;
    private const double MaxPlinthRadius = 0.405;

    private readonly SetupDropAudioService _setupDropAudio = new();

    private GameBoardViewModel? _viewModel;
    private bool _sceneBuilt;
    private bool? _lastCoordsWhiteBottom;
    private double _cameraElevationDeg = 50.0;

    private int _arrowGeneration;
    private int _flashGeneration;
    private int _setupGeneration;
    private bool _isSetupAnimating;
    private CancellationTokenSource? _setupCts;
    private readonly HashSet<int> _setupPendingSquareIndices = [];

    private bool IsTopDown2DMode => _cameraElevationDeg >= TopDown2DThresholdDeg;

    private readonly Dictionary<Visual3D, int> _visualToSquareIndex = [];
    private readonly Dictionary<(PieceColor Color, PieceType Type), Material> _piece2DMaterialCache = [];
    private readonly Dictionary<(PieceType Type, bool IsWhite), MeshGeometry3D?> _outlineMeshCache = [];
    private readonly Dictionary<PieceType, MeshGeometry3D?> _creaseMeshCache = [];
    private readonly Dictionary<PieceType, double> _baseRadiusCache = [];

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
    private readonly MeshGeometry3D _shadowQuadMesh = ChessPieceMeshFactory.CreateTexturedQuadXZ(-0.46, -0.46, 0.46, 0.46, 0.011);
    private readonly MeshGeometry3D _piece2DQuadMesh = ChessPieceMeshFactory.CreateTexturedQuadXZ(-0.47, -0.47, 0.47, 0.47, 0.020);
    private readonly MeshGeometry3D _flying2DQuadMesh = ChessPieceMeshFactory.CreateTexturedQuadXZ(-0.47, -0.47, 0.47, 0.47, 0.038);
    private readonly MeshGeometry3D _safeMoveDiscMesh = ChessPieceMeshFactory.CreateFlatDisc(0.165, 0.028);
    private readonly MeshGeometry3D _riskyMoveDiscMesh = ChessPieceMeshFactory.CreateFlatDisc(0.185, 0.028);
    private readonly MeshGeometry3D _captureRingMesh = ChessPieceMeshFactory.CreateFlatRing(0.410, 0.488, 0.028);
    private readonly MeshGeometry3D _unitPlinthCylinderMesh = CreateUnitCylinderMesh(segments: 32);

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
    private Material _whiteOutlineMat = null!;
    private Material _whiteCreaseMat = null!;
    private Material _blackOutlineMat = null!;
    private Material _whitePlinthMat = null!;
    private Material _blackPlinthMat = null!;

    private Material _selectedHighlightMat = null!;
    private Material _lastMoveFromMat = null!;
    private Material _lastMoveToMat = null!;
    private Material _lastMoveToFrameMat = null!;
    private Material _hintHighlightMat = null!;
    private Material _checkHighlightMat = null!;
    private Material _threatenedFrameMat = null!;
    private Material _safeMoveMat = null!;
    private Material _riskyMoveMat = null!;

    private readonly record struct SetupPieceItem(
        int SquareIndex,
        int VisualRow,
        int VisualCol,
        Piece Piece,
        int StartDelayMs);

    private readonly record struct MeshAnalysis(
        Dictionary<(int X, int Y, int Z), Vector3D> WeldedNormals,
        bool FlipWinding,
        bool HasIndices,
        int TriCount);

    private sealed class EdgeInfo
    {
        public Point3D A { get; }
        public Point3D B { get; }
        public List<Vector3D> Normals { get; } = [];

        public EdgeInfo(Point3D a, Point3D b)
        {
            A = a;
            B = b;
        }
    }

    public GameBoardView()
    {
        InitializeComponent();
        InitMaterials();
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
            _viewModel.EngineMoveAnimationRequested -= OnEngineMoveAnimationRequested;
            _viewModel.EngineMoveLandingFlashRequested -= OnEngineMoveLandingFlashRequested;
            _viewModel.LastMoveArrowChanged -= OnLastMoveArrowChanged;
            _viewModel.ClearVisualEffectsRequested -= OnClearVisualEffectsRequested;
        }

        CancelSetupAnimationVisuals();

        _viewModel = e.NewValue as GameBoardViewModel;

        if (_viewModel is not null)
        {
            _viewModel.BoardStateVisualsUpdated += OnBoardStateVisualsUpdated;
            _viewModel.BoardSetupAnimationRequested += OnBoardSetupAnimationRequested;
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
            .Select(tex => CreateHighGlossLacquerMaterial(tex, specularOpacity: 155, specularPower: 115))
            .ToArray();

        _darkTileMats = WoodTextureFactory.GetDarkTileTextures()
            .Select(tex => CreateHighGlossLacquerMaterial(tex, specularOpacity: 195, specularPower: 128))
            .ToArray();

        _marquetryFrameTopMat = CreateHighGlossLacquerMaterial(
            WoodTextureFactory.GetMarquetryFrameTopTexture(),
            specularOpacity: 175,
            specularPower: 120);

        _frameSideWoodMat = CreateHighGlossLacquerMaterial(
            WoodTextureFactory.GetFrameSideWoodTexture(),
            specularOpacity: 110,
            specularPower: 85);

        _framePlinthWoodMat = CreateGlossMaterial(
            Color.FromRgb(38, 22, 13),
            Color.FromArgb(90, 255, 236, 205),
            65);

        _antiqueBrassMat = CreateGlossMaterial(
            Color.FromRgb(166, 128, 58),
            Color.FromArgb(185, 255, 242, 194),
            72);

        var floorBrush = new ImageBrush(WoodTextureFactory.GetManuscriptFloorTexture())
        {
            Stretch = Stretch.Fill,
            TileMode = TileMode.None
        };
        RenderOptions.SetBitmapScalingMode(floorBrush, BitmapScalingMode.HighQuality);
        floorBrush.Freeze();
        _manuscriptFloorMat = new DiffuseMaterial(floorBrush);
        _manuscriptFloorMat.Freeze();

        // Białe bierki: chłodniejsza alabastrowa kość słoniowa (czysty Diffuse + wąski Specular, bez Emissive)
        _whiteMedievalMat = CreatePieceBodyMaterial(
            baseColor: Color.FromRgb(228, 224, 216),
            specularColor: Color.FromArgb(55, 255, 255, 255),
            specularPower: 76,
            emissiveColor: Color.FromRgb(0, 0, 0));

        // Czarne bierki: ciepłe, ciemne drewno (orzech / palisander), wyraźnie ciemniejsze od ciemnych pól
        _blackMedievalMat = CreatePieceBodyMaterial(
            baseColor: Color.FromRgb(54, 35, 24),
            specularColor: Color.FromArgb(168, 218, 182, 136),
            specularPower: 42,
            emissiveColor: Color.FromRgb(10, 6, 4));

        // Subtelny ciemny obrys białych bierek (czysty DiffuseMaterial — bez rozświetlania)
        var whiteOutlineBrush = new SolidColorBrush(Color.FromRgb(42, 26, 16));
        whiteOutlineBrush.Freeze();
        _whiteOutlineMat = new DiffuseMaterial(whiteOutlineBrush);
        _whiteOutlineMat.Freeze();

        // Delikatne kreski wewnętrznych krawędzi białych bierek w kolorze łagodnej sepii
        var whiteCreaseBrush = new SolidColorBrush(Color.FromRgb(86, 64, 46));
        whiteCreaseBrush.Freeze();
        _whiteCreaseMat = new DiffuseMaterial(whiteCreaseBrush);
        _whiteCreaseMat.Freeze();

        // Obrys czarnych bierek: czysta, lekko złamana biel (odcina ciemne drewno od tła i sąsiednich figur)
        var blackOutlineDiffBrush = new SolidColorBrush(Color.FromRgb(242, 238, 230));
        blackOutlineDiffBrush.Freeze();
        var blackOutlineGroup = new MaterialGroup();
        blackOutlineGroup.Children.Add(new DiffuseMaterial(blackOutlineDiffBrush));
        blackOutlineGroup.Children.Add(new EmissiveMaterial(Brushes.White) { Color = Color.FromRgb(118, 114, 108) });
        blackOutlineGroup.Freeze();
        _blackOutlineMat = blackOutlineGroup;

        // Kontrastowe pierścienie cokołów: ciemne drewno pod białymi, stonowana kość pod czarnymi
        _whitePlinthMat = CreatePieceBodyMaterial(
            baseColor: Color.FromRgb(54, 34, 22),
            specularColor: Color.FromArgb(110, 214, 174, 108),
            specularPower: 40,
            emissiveColor: Color.FromRgb(6, 4, 2));

        _blackPlinthMat = CreatePieceBodyMaterial(
            baseColor: Color.FromRgb(198, 190, 176),
            specularColor: Color.FromArgb(135, 255, 250, 240),
            specularPower: 48,
            emissiveColor: Color.FromRgb(22, 20, 17));

        var shadowBrush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        shadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(190, 8, 5, 3), 0.0));
        shadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(124, 8, 5, 3), 0.56));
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

        // 1. Oświetlenie studyjne (zawsze aktywne — oświetla również samo tło pod oknem wyboru koloru)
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

        // 1b. Podłoże z grafiką średniowiecznego manuskryptu (zawsze widoczne, także przed wyborem koloru)
        BoardViewport.Children.Add(new ModelVisual3D
        {
            Content = new GeometryModel3D(
                ChessPieceMeshFactory.CreateTexturedQuadXZ(-FloorHalfExtent, -FloorHalfExtent, FloorHalfExtent, FloorHalfExtent, -0.58),
                _manuscriptFloorMat)
        });

        // 2. Schodkowy korpus szachownicy i wszystkie jej warstwy wewnątrz _boardRootVisual
        //    (podpinane dopiero po wybraniu koloru przez gracza)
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

        _boardRootVisual.Children.Add(new ModelVisual3D { Content = frameGroup });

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
            _boardRootVisual.Children.Add(tileVis);
        }

        // 4. Inkrustowane współrzędne na szerokiej ramie orzechowej
        _boardRootVisual.Children.Add(_fileLabelsVisual);
        _boardRootVisual.Children.Add(_rankLabelsVisual);

        // 5. Podświetlenia pól
        for (int i = 0; i < 64; i++)
        {
            var (x, z) = GetSquareCenter(i / 8, i % 8);
            var hlVis = new ModelVisual3D { Transform = new TranslateTransform3D(x, 0, z) };
            _highlightVisuals[i] = hlVis;
            _visualToSquareIndex[hlVis] = i;
            _boardRootVisual.Children.Add(hlVis);
        }

        // 6. Cienie kontaktowe pod figurami 3D
        for (int i = 0; i < 64; i++)
        {
            var (x, z) = GetSquareCenter(i / 8, i % 8);
            var shVis = new ModelVisual3D { Transform = new TranslateTransform3D(x, 0, z) };
            _shadowVisuals[i] = shVis;
            _visualToSquareIndex[shVis] = i;
            _boardRootVisual.Children.Add(shVis);
        }

        // 7. Figury na polach
        for (int i = 0; i < 64; i++)
        {
            var (x, z) = GetSquareCenter(i / 8, i % 8);
            var pieceVis = new ModelVisual3D { Transform = new TranslateTransform3D(x, 0, z) };
            _pieceVisuals[i] = pieceVis;
            _visualToSquareIndex[pieceVis] = i;
            _boardRootVisual.Children.Add(pieceVis);
        }

        // 8. Znaczniki legalnych ruchów i bić
        for (int i = 0; i < 64; i++)
        {
            var (x, z) = GetSquareCenter(i / 8, i % 8);
            var mkVis = new ModelVisual3D { Transform = new TranslateTransform3D(x, 0, z) };
            _markerVisuals[i] = mkVis;
            _visualToSquareIndex[mkVis] = i;
            _boardRootVisual.Children.Add(mkVis);
        }

        // 9. Warstwy dynamicznych efektów (rozstawianie bierek, ruch komputera, rozbłysk, strzałka)
        _boardRootVisual.Children.Add(_setupLayerVisual);
        _boardRootVisual.Children.Add(_flightLayerVisual);
        _boardRootVisual.Children.Add(_flashLayerVisual);
        _boardRootVisual.Children.Add(_arrowLayerVisual);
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

        // Przed wyborem koloru widoczne jest samo tło pergaminowe bez szachownicy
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

            ApplySquarePieceVisual(i, isWhiteBottom, isTopDown2D);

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

    private void ApplySquarePieceVisual(int i, bool isWhiteBottom, bool isTopDown2D)
    {
        if (_viewModel is null || i < 0 || i >= _viewModel.Squares.Count)
            return;

        // Ukryj bierki, dopóki nie wylądują w animacji początkowego rozstawiania (brak mignięcia na starcie)
        if ((_viewModel.IsSettingUpBoard && !_isSetupAnimating) || _setupPendingSquareIndices.Contains(i))
        {
            _shadowVisuals[i].Content = null;
            _pieceVisuals[i].Content = null;
            return;
        }

        var sqVm = _viewModel.Squares[i];
        if (sqVm.Piece is { } piece)
        {
            if (isTopDown2D)
            {
                _shadowVisuals[i].Content = null;
                _pieceVisuals[i].Content = new GeometryModel3D(
                    _piece2DQuadMesh,
                    GetOrCreate2DPieceMaterial(piece));
            }
            else
            {
                _shadowVisuals[i].Content = new GeometryModel3D(_shadowQuadMesh, _shadowMat);
                _pieceVisuals[i].Content = BuildPieceModel(piece, isWhiteBottom);
            }
        }
        else
        {
            _shadowVisuals[i].Content = null;
            _pieceVisuals[i].Content = null;
        }
    }

    private async Task OnBoardSetupAnimationRequested(CancellationToken externalCt)
    {
        if (_viewModel is null || _viewModel.Squares.Count != 64)
            return;

        int currentGen = ++_setupGeneration;
        _setupCts?.Cancel();

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
        _setupCts = linkedCts;
        var ct = linkedCts.Token;

        _setupLayerVisual.Children.Clear();
        _setupPendingSquareIndices.Clear();

        var items = new List<SetupPieceItem>(32);

        // Kolejność rozstawiania: najpierw rząd figur gracza, potem jego piony, następnie figury i piony przeciwnika
        int[] rowOrder = [7, 6, 0, 1];
        int delayCursor = 0;

        for (int rIdx = 0; rIdx < rowOrder.Length; rIdx++)
        {
            int vr = rowOrder[rIdx];
            bool isPawnRow = vr is 6 or 1;
            int stepMs = isPawnRow ? SetupPawnStepMs : SetupBackRankStepMs;

            for (int vc = 0; vc < 8; vc++)
            {
                int sqIdx = vr * 8 + vc;
                if (_viewModel.Squares[sqIdx].Piece is { } piece)
                {
                    _setupPendingSquareIndices.Add(sqIdx);
                    items.Add(new SetupPieceItem(sqIdx, vr, vc, piece, delayCursor));
                    delayCursor += stepMs;
                }
            }

            if (rIdx is 0 or 2)
                delayCursor += SetupBetweenRanksPauseMs;
            else if (rIdx == 1)
                delayCursor += SetupBetweenSidesPauseMs;
        }

        if (items.Count == 0)
            return;

        bool isWhiteBottom = _viewModel.PlayAsWhite;
        _isSetupAnimating = true;
        SyncEntireScene();

        if (_viewModel.SoundEffectsEnabled && _viewModel.MasterVolumePercent > 0)
            _setupDropAudio.WarmUp();

        try
        {
            // Chwila na pokazanie całkowicie pustej szachownicy
            await Task.Delay(SetupInitialPauseMs, ct);

            int lastStart = 0;
            foreach (var item in items)
            {
                int waitMs = item.StartDelayMs - lastStart;
                if (waitMs > 0)
                    await Task.Delay(waitMs, ct);

                lastStart = item.StartDelayMs;
                SpawnFallingPiece(item, isWhiteBottom, currentGen, ct);
            }

            await Task.Delay(SetupPieceTotalDropMs + 50, ct);
        }
        catch (OperationCanceledException)
        {
            // Przerwanie przez kliknięcie (pominięcie animacji) lub powrót do menu
        }
        finally
        {
            if (_setupGeneration == currentGen)
            {
                // Unieważnij ewentualne spóźnione zdarzenia Completed ze spadających animacji
                _setupGeneration++;
                _setupCts = null;
                _setupLayerVisual.Children.Clear();
                _setupPendingSquareIndices.Clear();

                // Odśwież planszę zanim zgaśnie _isSetupAnimating, bo IsSettingUpBoard w ViewModelu
                // zostaje przestawione na false dopiero po powrocie z tej metody
                if (!externalCt.IsCancellationRequested)
                    SyncEntireScene();

                _isSetupAnimating = false;
            }
        }
    }

    private void SpawnFallingPiece(SetupPieceItem item, bool isWhiteBottom, int currentGen, CancellationToken ct)
    {
        var (x, z) = GetSquareCenter(item.VisualRow, item.VisualCol);
        bool isTopDown2D = IsTopDown2DMode;

        // Zsynchronizowane stuknięcia drewna w obu widokach (3D i 2D z góry)
        _ = PlayPieceDropSoundsAsync(item, currentGen, ct);

        ModelVisual3D pieceVis;
        ModelVisual3D? shadowVis = null;

        if (isTopDown2D)
        {
            var scale = new ScaleTransform3D(1.55, 1.0, 1.55);
            var translate = new TranslateTransform3D(x, 0.0, z);
            var transformGroup = new Transform3DGroup();
            transformGroup.Children.Add(scale);
            transformGroup.Children.Add(translate);

            pieceVis = new ModelVisual3D
            {
                Content = new GeometryModel3D(_piece2DQuadMesh, GetOrCreate2DPieceMaterial(item.Piece)),
                Transform = transformGroup
            };

            var scaleAnimX = Build2DDropScaleAnimation();
            var scaleAnimZ = Build2DDropScaleAnimation();

            scaleAnimX.Completed += (_, _) => OnSetupPieceLanded(item.SquareIndex, pieceVis, shadowVis, isWhiteBottom, currentGen);

            _setupLayerVisual.Children.Add(pieceVis);
            scale.BeginAnimation(ScaleTransform3D.ScaleXProperty, scaleAnimX);
            scale.BeginAnimation(ScaleTransform3D.ScaleZProperty, scaleAnimZ);
            return;
        }

        var shadowScale = new ScaleTransform3D(0.06, 1.0, 0.06);
        var shadowTransform = new Transform3DGroup();
        shadowTransform.Children.Add(shadowScale);
        shadowTransform.Children.Add(new TranslateTransform3D(x, 0.0, z));

        shadowVis = new ModelVisual3D
        {
            Content = new GeometryModel3D(_shadowQuadMesh, _shadowMat),
            Transform = shadowTransform
        };

        var pieceTranslate = new TranslateTransform3D(x, SetupDropStartHeight, z);
        pieceVis = new ModelVisual3D
        {
            Content = BuildPieceModel(item.Piece, isWhiteBottom),
            Transform = pieceTranslate
        };

        var shadowAnim = new DoubleAnimationUsingKeyFrames();
        shadowAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.06, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        shadowAnim.KeyFrames.Add(new EasingDoubleKeyFrame(
            1.0,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SetupPieceFallMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        shadowAnim.KeyFrames.Add(new EasingDoubleKeyFrame(
            0.91,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SetupPieceFallMs + SetupPieceBounceUpMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        shadowAnim.KeyFrames.Add(new EasingDoubleKeyFrame(
            1.0,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SetupPieceTotalDropMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseIn }));

        var dropAnim = new DoubleAnimationUsingKeyFrames();
        dropAnim.KeyFrames.Add(new EasingDoubleKeyFrame(SetupDropStartHeight, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        dropAnim.KeyFrames.Add(new EasingDoubleKeyFrame(
            0.0,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SetupPieceFallMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        dropAnim.KeyFrames.Add(new EasingDoubleKeyFrame(
            0.18,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SetupPieceFallMs + SetupPieceBounceUpMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        dropAnim.KeyFrames.Add(new EasingDoubleKeyFrame(
            0.0,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SetupPieceTotalDropMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseIn }));

        dropAnim.Completed += (_, _) => OnSetupPieceLanded(item.SquareIndex, pieceVis, shadowVis, isWhiteBottom, currentGen);

        _setupLayerVisual.Children.Add(shadowVis);
        _setupLayerVisual.Children.Add(pieceVis);

        shadowScale.BeginAnimation(ScaleTransform3D.ScaleXProperty, shadowAnim);
        shadowScale.BeginAnimation(ScaleTransform3D.ScaleZProperty, shadowAnim);
        pieceTranslate.BeginAnimation(TranslateTransform3D.OffsetYProperty, dropAnim);
    }

    private async Task PlayPieceDropSoundsAsync(SetupPieceItem item, int currentGen, CancellationToken ct)
    {
        try
        {
            // Pierwsze stuknięcie w momencie zetknięcia z szachownicą (koniec fazy spadania)
            await Task.Delay(SetupPieceFallMs, ct);
            if (_setupGeneration != currentGen || ct.IsCancellationRequested)
                return;

            PlaySetupKnock(item.Piece.Type, item.VisualCol, isBounce: false);

            // Cichsze, nieco wyższe stuknięcie po krótkim odbiciu
            await Task.Delay(SetupPieceBounceUpMs + SetupPieceSettleMs, ct);
            if (_setupGeneration != currentGen || ct.IsCancellationRequested)
                return;

            PlaySetupKnock(item.Piece.Type, item.VisualCol, isBounce: true);
        }
        catch (OperationCanceledException)
        {
            // Przerwanie przez kliknięcie (pominięcie animacji) lub powrót do menu
        }
    }

    private void PlaySetupKnock(PieceType pieceType, int visualCol, bool isBounce)
    {
        if (_viewModel is null || !_viewModel.SoundEffectsEnabled || _viewModel.MasterVolumePercent <= 0)
            return;

        float masterVolume = (float)Math.Clamp(_viewModel.MasterVolumePercent / 100.0, 0.0, 1.0);
        float pan = (float)(((visualCol - 3.5) / 3.5) * 0.45);
        _setupDropAudio.PlayPieceDrop(pieceType, masterVolume, pan, isBounce);
    }

    private void OnSetupPieceLanded(
        int squareIndex,
        ModelVisual3D pieceVis,
        ModelVisual3D? shadowVis,
        bool isWhiteBottom,
        int currentGen)
    {
        if (_setupGeneration != currentGen)
            return;

        if (shadowVis is not null)
            _setupLayerVisual.Children.Remove(shadowVis);
        _setupLayerVisual.Children.Remove(pieceVis);

        _setupPendingSquareIndices.Remove(squareIndex);
        ApplySquarePieceVisual(squareIndex, isWhiteBottom, IsTopDown2DMode);
    }

    private static DoubleAnimationUsingKeyFrames Build2DDropScaleAnimation()
    {
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.55, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(
            1.0,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SetupPieceFallMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(
            1.07,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SetupPieceFallMs + SetupPieceBounceUpMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(
            1.0,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SetupPieceTotalDropMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        return anim;
    }

    private void CancelSetupAnimationVisuals()
    {
        _setupGeneration++;
        _setupCts?.Cancel();
        _setupCts = null;
        _isSetupAnimating = false;
        _setupPendingSquareIndices.Clear();
        _setupLayerVisual.Children.Clear();
    }

    private Material GetOrCreate2DPieceMaterial(Piece piece)
    {
        var key = (piece.Color, piece.Type);
        if (_piece2DMaterialCache.TryGetValue(key, out var cached))
            return cached;

        BitmapSource bitmap = PieceSetProvider.GetMedievalPieceBitmap(piece);
        var brush = new ImageBrush(bitmap) { Stretch = Stretch.Uniform };
        brush.Freeze();

        var mat = new DiffuseMaterial(brush);
        mat.Freeze();

        _piece2DMaterialCache[key] = mat;
        return mat;
    }

    private Model3D BuildPieceModel(Piece piece, bool isWhiteBottom)
    {
        bool isWhite = piece.Color == PieceColor.White;
        Material bodyMat = isWhite ? _whiteMedievalMat : _blackMedievalMat;
        Material outlineMat = isWhite ? _whiteOutlineMat : _blackOutlineMat;
        Material plinthMat = isWhite ? _whitePlinthMat : _blackPlinthMat;

        MeshGeometry3D pieceMesh = ChessPieceMeshFactory.GetPieceMesh(piece.Type);
        Rect3D bounds = pieceMesh.Bounds;

        if (bounds.IsEmpty || bounds.SizeY <= 0.001)
            return new GeometryModel3D(pieceMesh, bodyMat);

        var (scaleXZ, scaleY) = GetPieceScale(piece.Type);

        // Rzeczywisty promień podstawy (łącznie z konturem), aby każda figura miała równą, czytelną otoczkę jak piony
        double baseRadius = GetOrCreateBaseRadius(piece.Type, pieceMesh, bounds);
        double outlineThickness = GetOutlineThickness(isWhite, bounds);
        double rawOuterFootRadius = baseRadius + outlineThickness;

        // Jeśli szeroka podstawa z konturem przekraczałaby MaxPlinthRadius, delikatnie zwężamy scaleXZ (wysokość bez zmian)
        double maxScaleForFoot = rawOuterFootRadius > 1e-4
            ? (MaxPlinthRadius - PlinthRimMargin) / rawOuterFootRadius
            : scaleXZ;
        double effectiveScaleXZ = Math.Min(scaleXZ, maxScaleForFoot);

        double visualFootRadius = rawOuterFootRadius * effectiveScaleXZ;
        double plinthRadius = Math.Clamp(visualFootRadius + PlinthRimMargin, 0.22, MaxPlinthRadius);

        var plinthTransform = new Transform3DGroup();
        plinthTransform.Children.Add(new ScaleTransform3D(plinthRadius, PlinthHeight, plinthRadius));
        plinthTransform.Children.Add(new TranslateTransform3D(0.0, PlinthBottomY, 0.0));

        var plinthModel = new GeometryModel3D(_unitPlinthCylinderMesh, plinthMat)
        {
            Transform = plinthTransform
        };

        // Właściwa bryła figury + subtelny odwrócony kadłub konturu + delikatne kreski krawędzi dla białych
        var bodyGroup = new Model3DGroup();
        bodyGroup.Children.Add(new GeometryModel3D(pieceMesh, bodyMat));

        MeshGeometry3D? outlineMesh = GetOrCreateOutlineMesh(piece.Type, isWhite, pieceMesh, bounds);
        if (outlineMesh is not null)
        {
            bodyGroup.Children.Add(new GeometryModel3D
            {
                Geometry = outlineMesh,
                Material = outlineMat,
                BackMaterial = null
            });
        }

        if (isWhite)
        {
            MeshGeometry3D? creaseMesh = GetOrCreateCreaseMesh(piece.Type, pieceMesh, bounds);
            if (creaseMesh is not null)
            {
                bodyGroup.Children.Add(new GeometryModel3D
                {
                    Geometry = creaseMesh,
                    Material = _whiteCreaseMat,
                    BackMaterial = _whiteCreaseMat
                });
            }
        }

        var bodyTransform = new Transform3DGroup();
        bodyTransform.Children.Add(new ScaleTransform3D(effectiveScaleXZ, scaleY, effectiveScaleXZ));
        bodyTransform.Children.Add(new TranslateTransform3D(0.0, PlinthTopY - bounds.Y * scaleY - 0.004, 0.0));

        if (piece.Type == PieceType.Knight)
        {
            bool facesAwayFromPlayer = (piece.Color == PieceColor.White) == isWhiteBottom;
            if (!facesAwayFromPlayer)
                bodyTransform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), 180.0)));
        }

        bodyGroup.Transform = bodyTransform;

        var root = new Model3DGroup();
        root.Children.Add(plinthModel);
        root.Children.Add(bodyGroup);
        return root;
    }

    private double GetOrCreateBaseRadius(PieceType type, MeshGeometry3D pieceMesh, Rect3D bounds)
    {
        if (_baseRadiusCache.TryGetValue(type, out double cached))
            return cached;

        double maxDistSq = 0.0;
        double yCutoff = bounds.Y + Math.Max(0.03, bounds.SizeY * 0.10);
        var positions = pieceMesh.Positions;

        if (positions is not null)
        {
            for (int i = 0; i < positions.Count; i++)
            {
                Point3D p = positions[i];
                if (p.Y <= yCutoff)
                {
                    double dSq = p.X * p.X + p.Z * p.Z;
                    if (dSq > maxDistSq)
                        maxDistSq = dSq;
                }
            }
        }

        double radius = maxDistSq > 1e-6
            ? Math.Sqrt(maxDistSq)
            : Math.Max(bounds.SizeX, bounds.SizeZ) * 0.5;

        _baseRadiusCache[type] = radius;
        return radius;
    }

    private static double GetOutlineThickness(bool isWhite, Rect3D bounds)
    {
        double maxHoriz = Math.Max(bounds.SizeX, bounds.SizeZ);
        return isWhite
            ? Math.Clamp(maxHoriz * 0.026, 0.012, 0.018)
            : Math.Clamp(maxHoriz * 0.022, 0.010, 0.015);
    }

    private MeshGeometry3D? GetOrCreateOutlineMesh(PieceType type, bool isWhite, MeshGeometry3D source, Rect3D bounds)
    {
        var key = (type, isWhite);
        if (_outlineMeshCache.TryGetValue(key, out var cached))
            return cached;

        double thickness = GetOutlineThickness(isWhite, bounds);
        MeshGeometry3D? built = BuildOutlineMesh(source, bounds, thickness);
        _outlineMeshCache[key] = built;
        return built;
    }

    private MeshGeometry3D? GetOrCreateCreaseMesh(PieceType type, MeshGeometry3D source, Rect3D bounds)
    {
        if (_creaseMeshCache.TryGetValue(type, out var cached))
            return cached;

        MeshGeometry3D? built = BuildCreaseRibbonMesh(source, bounds);
        _creaseMeshCache[type] = built;
        return built;
    }

    private static MeshAnalysis? AnalyzeMesh(MeshGeometry3D source, Rect3D bounds)
    {
        var srcPositions = source.Positions;
        if (srcPositions is null || srcPositions.Count < 3)
            return null;

        bool hasIndices = source.TriangleIndices is not null && source.TriangleIndices.Count >= 3;
        int indexCount = hasIndices ? source.TriangleIndices!.Count : srcPositions.Count;
        int triCount = indexCount / 3;
        if (triCount == 0)
            return null;

        int GetIndex(int k) => hasIndices ? source.TriangleIndices![k] : k;

        var weldedNormals = new Dictionary<(int X, int Y, int Z), Vector3D>(srcPositions.Count);
        for (int t = 0; t < triCount; t++)
        {
            Point3D p0 = srcPositions[GetIndex(t * 3)];
            Point3D p1 = srcPositions[GetIndex(t * 3 + 1)];
            Point3D p2 = srcPositions[GetIndex(t * 3 + 2)];

            Vector3D faceNormal = Vector3D.CrossProduct(p1 - p0, p2 - p0);
            if (faceNormal.LengthSquared < 1e-12)
                continue;

            AccumulateNormal(weldedNormals, p0, faceNormal);
            AccumulateNormal(weldedNormals, p1, faceNormal);
            AccumulateNormal(weldedNormals, p2, faceNormal);
        }

        var center = new Point3D(
            bounds.X + bounds.SizeX * 0.5,
            bounds.Y + bounds.SizeY * 0.5,
            bounds.Z + bounds.SizeZ * 0.5);

        double orientationScore = 0.0;
        for (int i = 0; i < srcPositions.Count; i++)
        {
            Point3D p = srcPositions[i];
            if (weldedNormals.TryGetValue(QuantizePoint(p), out Vector3D n))
                orientationScore += Vector3D.DotProduct(n, p - center);
        }

        return new MeshAnalysis(weldedNormals, orientationScore < 0.0, hasIndices, triCount);
    }

    private static MeshGeometry3D? BuildOutlineMesh(MeshGeometry3D source, Rect3D bounds, double thickness)
    {
        MeshAnalysis? maybeAnalysis = AnalyzeMesh(source, bounds);
        if (maybeAnalysis is not { } analysis)
            return null;

        var srcPositions = source.Positions;
        int GetIndex(int k) => analysis.HasIndices ? source.TriangleIndices![k] : k;

        double cx = bounds.X + bounds.SizeX * 0.5;
        double cz = bounds.Z + bounds.SizeZ * 0.5;

        var outPositions = new Point3DCollection(srcPositions.Count);
        var outNormals = new Vector3DCollection(srcPositions.Count);
        var outTexCoords = new PointCollection(srcPositions.Count);

        for (int i = 0; i < srcPositions.Count; i++)
        {
            Point3D p = srcPositions[i];
            Vector3D dir;

            if (analysis.WeldedNormals.TryGetValue(QuantizePoint(p), out Vector3D n) && n.LengthSquared > 1e-12)
            {
                dir = analysis.FlipWinding ? -n : n;
            }
            else
            {
                dir = new Vector3D(p.X - cx, 0.0, p.Z - cz);
                if (dir.LengthSquared < 1e-12)
                    dir = new Vector3D(0.0, 1.0, 0.0);
            }

            if (p.Y <= bounds.Y + 0.010 && dir.Y < 0.0)
                dir.Y = 0.0;

            if (dir.LengthSquared > 1e-12)
                dir.Normalize();

            outPositions.Add(p + dir * thickness);
            outNormals.Add(-dir);
            outTexCoords.Add(new Point(0.5, 0.5));
        }

        // Odwrócona kolejność trójkątów (inverted hull): przednia ściana znika, a tylna powłoka skierowana do kamery rysuje obrys
        var outIndices = new Int32Collection(analysis.TriCount * 3);
        for (int t = 0; t < analysis.TriCount; t++)
        {
            int i0 = GetIndex(t * 3);
            int i1 = GetIndex(t * 3 + 1);
            int i2 = GetIndex(t * 3 + 2);

            if (analysis.FlipWinding)
            {
                outIndices.Add(i0);
                outIndices.Add(i1);
                outIndices.Add(i2);
            }
            else
            {
                outIndices.Add(i0);
                outIndices.Add(i2);
                outIndices.Add(i1);
            }
        }

        var outline = new MeshGeometry3D
        {
            Positions = outPositions,
            Normals = outNormals,
            TextureCoordinates = outTexCoords,
            TriangleIndices = outIndices
        };
        outline.Freeze();
        return outline;
    }

    private static MeshGeometry3D? BuildCreaseRibbonMesh(MeshGeometry3D source, Rect3D bounds)
    {
        MeshAnalysis? maybeAnalysis = AnalyzeMesh(source, bounds);
        if (maybeAnalysis is not { } analysis)
            return null;

        var srcPositions = source.Positions;
        int GetIndex(int k) => analysis.HasIndices ? source.TriangleIndices![k] : k;

        var edges = new Dictionary<((int, int, int), (int, int, int)), EdgeInfo>(analysis.TriCount * 2);

        for (int t = 0; t < analysis.TriCount; t++)
        {
            Point3D p0 = srcPositions[GetIndex(t * 3)];
            Point3D p1 = srcPositions[GetIndex(t * 3 + 1)];
            Point3D p2 = srcPositions[GetIndex(t * 3 + 2)];

            Vector3D faceNormal = Vector3D.CrossProduct(p1 - p0, p2 - p0);
            if (faceNormal.LengthSquared < 1e-12)
                continue;

            if (analysis.FlipWinding)
                faceNormal = -faceNormal;

            faceNormal.Normalize();

            RegisterEdge(edges, p0, p1, faceNormal);
            RegisterEdge(edges, p1, p2, faceNormal);
            RegisterEdge(edges, p2, p0, faceNormal);
        }

        double maxHoriz = Math.Max(bounds.SizeX, bounds.SizeZ);
        double halfWidth = Math.Clamp(maxHoriz * 0.006, 0.0035, 0.0055);
        double offsetDist = Math.Clamp(maxHoriz * 0.005, 0.003, 0.005);

        var positions = new Point3DCollection();
        var normals = new Vector3DCollection();
        var texCoords = new PointCollection();
        var indices = new Int32Collection();

        foreach (EdgeInfo edge in edges.Values)
        {
            if (edge.Normals.Count != 2)
                continue;

            // Pomiń krawędź styku spodu figury z cokołem
            if (edge.A.Y <= bounds.Y + 0.012 && edge.B.Y <= bounds.Y + 0.012)
                continue;

            Vector3D n0 = edge.Normals[0];
            Vector3D n1 = edge.Normals[1];

            // Rysuj wyłącznie ostre krawędzie (powyżej ~63°), bez zbędnych linii na łagodnych powierzchniach
            if (Vector3D.DotProduct(n0, n1) > 0.45)
                continue;

            Vector3D nAvg = n0 + n1;
            if (nAvg.LengthSquared < 0.05)
                continue;
            nAvg.Normalize();

            Vector3D edgeDir = edge.B - edge.A;
            if (edgeDir.LengthSquared < 1e-10)
                continue;
            edgeDir.Normalize();

            Vector3D side = Vector3D.CrossProduct(edgeDir, nAvg);
            if (side.LengthSquared < 1e-6)
                continue;
            side.Normalize();

            Vector3D lift = nAvg * offsetDist;
            Point3D aOff = edge.A + lift;
            Point3D bOff = edge.B + lift;

            int baseIdx = positions.Count;
            positions.Add(aOff - side * halfWidth);
            positions.Add(aOff + side * halfWidth);
            positions.Add(bOff + side * halfWidth);
            positions.Add(bOff - side * halfWidth);

            for (int k = 0; k < 4; k++)
            {
                normals.Add(nAvg);
                texCoords.Add(new Point(0.5, 0.5));
            }

            indices.Add(baseIdx);
            indices.Add(baseIdx + 1);
            indices.Add(baseIdx + 2);

            indices.Add(baseIdx);
            indices.Add(baseIdx + 2);
            indices.Add(baseIdx + 3);
        }

        if (positions.Count == 0)
            return null;

        var crease = new MeshGeometry3D
        {
            Positions = positions,
            Normals = normals,
            TextureCoordinates = texCoords,
            TriangleIndices = indices
        };
        crease.Freeze();
        return crease;
    }

    private static void RegisterEdge(
        Dictionary<((int, int, int), (int, int, int)), EdgeInfo> edges,
        Point3D pA,
        Point3D pB,
        Vector3D unitNormal)
    {
        var kA = QuantizePoint(pA);
        var kB = QuantizePoint(pB);

        int cmp = CompareKeys(kA, kB);
        if (cmp == 0)
            return;

        if (cmp > 0)
        {
            (kA, kB) = (kB, kA);
            (pA, pB) = (pB, pA);
        }

        var edgeKey = (kA, kB);
        if (!edges.TryGetValue(edgeKey, out EdgeInfo? info))
        {
            info = new EdgeInfo(pA, pB);
            edges[edgeKey] = info;
        }

        info.Normals.Add(unitNormal);
    }

    private static void AccumulateNormal(Dictionary<(int X, int Y, int Z), Vector3D> map, Point3D p, Vector3D normal)
    {
        var key = QuantizePoint(p);
        map[key] = map.TryGetValue(key, out Vector3D acc) ? acc + normal : normal;
    }

    private static (int X, int Y, int Z) QuantizePoint(Point3D p) => (
        (int)Math.Round(p.X * 10000.0),
        (int)Math.Round(p.Y * 10000.0),
        (int)Math.Round(p.Z * 10000.0));

    private static int CompareKeys((int X, int Y, int Z) a, (int X, int Y, int Z) b)
    {
        int cmp = a.X.CompareTo(b.X);
        if (cmp != 0)
            return cmp;

        cmp = a.Y.CompareTo(b.Y);
        return cmp != 0 ? cmp : a.Z.CompareTo(b.Z);
    }

    private static (double ScaleXZ, double ScaleY) GetPieceScale(PieceType type) => type switch
    {
        PieceType.Pawn => (0.88, 0.86),
        PieceType.Rook => (0.98, 0.98),
        PieceType.Knight => (0.98, 1.05),
        PieceType.Bishop => (0.94, 1.08),
        PieceType.Queen => (1.00, 1.12),
        PieceType.King => (1.02, 1.18),
        _ => (1.0, 1.0)
    };

    private static MeshGeometry3D CreateUnitCylinderMesh(int segments)
    {
        var positions = new Point3DCollection();
        var normals = new Vector3DCollection();
        var indices = new Int32Collection();

        for (int i = 0; i <= segments; i++)
        {
            double angle = (2.0 * Math.PI * i) / segments;
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);

            positions.Add(new Point3D(cos, 0.0, sin));
            normals.Add(new Vector3D(cos, 0.0, sin));

            positions.Add(new Point3D(cos, 1.0, sin));
            normals.Add(new Vector3D(cos, 0.0, sin));
        }

        for (int i = 0; i < segments; i++)
        {
            int b0 = i * 2;
            int t0 = b0 + 1;
            int b1 = b0 + 2;
            int t1 = b0 + 3;

            indices.Add(b0);
            indices.Add(t0);
            indices.Add(b1);

            indices.Add(t0);
            indices.Add(t1);
            indices.Add(b1);
        }

        int topCenterIdx = positions.Count;
        positions.Add(new Point3D(0.0, 1.0, 0.0));
        normals.Add(new Vector3D(0.0, 1.0, 0.0));

        int topRingStart = positions.Count;
        for (int i = 0; i <= segments; i++)
        {
            double angle = (2.0 * Math.PI * i) / segments;
            positions.Add(new Point3D(Math.Cos(angle), 1.0, Math.Sin(angle)));
            normals.Add(new Vector3D(0.0, 1.0, 0.0));
        }

        for (int i = 0; i < segments; i++)
        {
            indices.Add(topCenterIdx);
            indices.Add(topRingStart + i + 1);
            indices.Add(topRingStart + i);
        }

        var mesh = new MeshGeometry3D
        {
            Positions = positions,
            Normals = normals,
            TriangleIndices = indices
        };
        mesh.Freeze();
        return mesh;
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
        if (_viewModel is null || _viewModel.IsColorSelectionPending)
            return;

        if (_isSetupAnimating || _viewModel.IsSettingUpBoard)
        {
            _setupCts?.Cancel();
            return;
        }

        int sqIndex = HitTestSquareIndex(e.GetPosition(BoardViewport));
        if (sqIndex >= 0 && sqIndex < _viewModel.Squares.Count)
            _viewModel.SquareClickCommand.Execute(_viewModel.Squares[sqIndex]);
    }

    private void OnViewportMouseMove(object sender, MouseEventArgs e)
    {
        if (_viewModel is null || _viewModel.IsColorSelectionPending || _isSetupAnimating || _viewModel.IsSettingUpBoard)
        {
            BoardViewport.Cursor = Cursors.Arrow;
            return;
        }

        int sqIndex = HitTestSquareIndex(e.GetPosition(BoardViewport));
        BoardViewport.Cursor = sqIndex >= 0 ? Cursors.Hand : Cursors.Arrow;
    }

    private void OnViewportMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_viewModel?.IsColorSelectionPending == true)
            return;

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

        bool isWhiteBottom = _viewModel?.PlayAsWhite ?? true;

        var arrow = visual.Arrow;
        AddFlyingPiece(visual.MovingPiece, isWhiteBottom,
            arrow.FromVisualRow, arrow.FromVisualCol, arrow.ToVisualRow, arrow.ToVisualCol);

        if (visual.RookPiece is { } rook)
        {
            AddFlyingPiece(rook, isWhiteBottom,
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
                Content = new GeometryModel3D(_flying2DQuadMesh, GetOrCreate2DPieceMaterial(piece)),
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
            Content = BuildPieceModel(piece, isWhiteBottom),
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
        CancelSetupAnimationVisuals();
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

    private static Material CreatePieceBodyMaterial(Color baseColor, Color specularColor, double specularPower, Color emissiveColor)
    {
        var diffBrush = new SolidColorBrush(baseColor);
        diffBrush.Freeze();

        var specBrush = new SolidColorBrush(specularColor);
        specBrush.Freeze();

        var group = new MaterialGroup();
        group.Children.Add(new DiffuseMaterial(diffBrush));
        group.Children.Add(new SpecularMaterial(specBrush, specularPower));

        if (emissiveColor.R > 0 || emissiveColor.G > 0 || emissiveColor.B > 0)
        {
            var emissiveMat = new EmissiveMaterial(Brushes.White) { Color = emissiveColor };
            emissiveMat.Freeze();
            group.Children.Add(emissiveMat);
        }

        group.Freeze();
        return group;
    }

    private static Material CreateGlossMaterial(Color baseColor, Color specularColor, double specularPower)
    {
        var diffBrush = new SolidColorBrush(baseColor);
        diffBrush.Freeze();

        var specBrush = new SolidColorBrush(specularColor);
        specBrush.Freeze();

        var group = new MaterialGroup();
        group.Children.Add(new DiffuseMaterial(diffBrush));
        group.Children.Add(new SpecularMaterial(specBrush, specularPower));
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