using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;
using MedievalChess.Audio;
using MedievalChess.Core.Models;
using MedievalChess.ViewModels;

namespace MedievalChess.Views;

internal sealed class BoardSetupAnimator
{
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

    private readonly ModelVisual3D _setupLayer;
    private readonly BoardMaterials _materials;
    private readonly PieceVisual3DFactory _pieceFactory;
    private readonly SetupDropAudioService _dropAudio;
    private readonly Func<bool> _isTopDown2D;
    private readonly Action _syncScene;
    private readonly Action<int, bool, bool> _syncSquare;
    private readonly HashSet<int> _pendingSquareIndices = [];

    private int _setupGeneration;
    private bool _isAnimating;
    private CancellationTokenSource? _setupCts;

    private readonly record struct SetupPieceItem(
        int SquareIndex,
        int VisualRow,
        int VisualCol,
        Piece Piece,
        int StartDelayMs);

    public bool IsAnimating => _isAnimating;

    public BoardSetupAnimator(
        ModelVisual3D setupLayer,
        BoardMaterials materials,
        PieceVisual3DFactory pieceFactory,
        SetupDropAudioService dropAudio,
        Func<bool> isTopDown2D,
        Action syncScene,
        Action<int, bool, bool> syncSquare)
    {
        _setupLayer = setupLayer;
        _materials = materials;
        _pieceFactory = pieceFactory;
        _dropAudio = dropAudio;
        _isTopDown2D = isTopDown2D;
        _syncScene = syncScene;
        _syncSquare = syncSquare;
    }

    public bool IsSquarePending(int squareIndex) => _pendingSquareIndices.Contains(squareIndex);

    public void Skip() => _setupCts?.Cancel();

    public void Cancel()
    {
        _setupGeneration++;
        _setupCts?.Cancel();
        _setupCts = null;
        _isAnimating = false;
        _pendingSquareIndices.Clear();
        _setupLayer.Children.Clear();
    }

    public async Task RunAsync(
        IReadOnlyList<BoardSquareViewModel> squares,
        bool isWhiteBottom,
        Func<(bool Enabled, int VolumePercent)> getAudioState,
        CancellationToken externalCt)
    {
        if (squares.Count != 64)
            return;

        int currentGen = ++_setupGeneration;
        _setupCts?.Cancel();

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
        _setupCts = linkedCts;
        var ct = linkedCts.Token;

        _setupLayer.Children.Clear();
        _pendingSquareIndices.Clear();

        var items = BuildDropSequence(squares);
        if (items.Count == 0)
            return;

        _isAnimating = true;
        _syncScene();

        var (soundEnabled, volumePercent) = getAudioState();
        if (soundEnabled && volumePercent > 0)
            _dropAudio.WarmUp();

        try
        {
            await Task.Delay(SetupInitialPauseMs, ct);

            int lastStart = 0;
            foreach (var item in items)
            {
                int waitMs = item.StartDelayMs - lastStart;
                if (waitMs > 0)
                    await Task.Delay(waitMs, ct);

                lastStart = item.StartDelayMs;
                SpawnFallingPiece(item, isWhiteBottom, currentGen, getAudioState, ct);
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
                _setupGeneration++;
                _setupCts = null;
                _setupLayer.Children.Clear();
                _pendingSquareIndices.Clear();

                // Odśwież planszę zanim zgaśnie _isAnimating (ViewModel zdejmuje IsSettingUpBoard dopiero po powrocie)
                if (!externalCt.IsCancellationRequested)
                    _syncScene();

                _isAnimating = false;
            }
        }
    }

    private List<SetupPieceItem> BuildDropSequence(IReadOnlyList<BoardSquareViewModel> squares)
    {
        var items = new List<SetupPieceItem>(32);
        int[] rowOrder = [7, 6, 0, 1];
        int delayCursor = 0;

        for (int rIdx = 0; rIdx < rowOrder.Length; rIdx++)
        {
            int vr = rowOrder[rIdx];
            int stepMs = vr is 6 or 1 ? SetupPawnStepMs : SetupBackRankStepMs;

            for (int vc = 0; vc < 8; vc++)
            {
                int sqIdx = vr * 8 + vc;
                if (squares[sqIdx].Piece is { } piece)
                {
                    _pendingSquareIndices.Add(sqIdx);
                    items.Add(new SetupPieceItem(sqIdx, vr, vc, piece, delayCursor));
                    delayCursor += stepMs;
                }
            }

            if (rIdx is 0 or 2)
                delayCursor += SetupBetweenRanksPauseMs;
            else if (rIdx == 1)
                delayCursor += SetupBetweenSidesPauseMs;
        }

        return items;
    }

    private void SpawnFallingPiece(
        SetupPieceItem item,
        bool isWhiteBottom,
        int currentGen,
        Func<(bool Enabled, int VolumePercent)> getAudioState,
        CancellationToken ct)
    {
        var (x, z) = (item.VisualCol - 3.5, item.VisualRow - 3.5);
        _ = PlayPieceDropSoundsAsync(item, currentGen, getAudioState, ct);

        if (_isTopDown2D())
        {
            var scale = new ScaleTransform3D(1.55, 1.0, 1.55);
            var transformGroup = new Transform3DGroup();
            transformGroup.Children.Add(scale);
            transformGroup.Children.Add(new TranslateTransform3D(x, 0.0, z));

            var piece2DVis = new ModelVisual3D
            {
                Content = new GeometryModel3D(_pieceFactory.Piece2DQuadMesh, _pieceFactory.GetOrCreate2DPieceMaterial(item.Piece)),
                Transform = transformGroup
            };

            var scaleAnimX = BuildBounceKeyFrames(1.55, 1.0, 1.07);
            var scaleAnimZ = BuildBounceKeyFrames(1.55, 1.0, 1.07);
            scaleAnimX.Completed += (_, _) => OnPieceLanded(item.SquareIndex, piece2DVis, null, isWhiteBottom, currentGen);

            _setupLayer.Children.Add(piece2DVis);
            scale.BeginAnimation(ScaleTransform3D.ScaleXProperty, scaleAnimX);
            scale.BeginAnimation(ScaleTransform3D.ScaleZProperty, scaleAnimZ);
            return;
        }

        var shadowScale = new ScaleTransform3D(0.06, 1.0, 0.06);
        var shadowTransform = new Transform3DGroup();
        shadowTransform.Children.Add(shadowScale);
        shadowTransform.Children.Add(new TranslateTransform3D(x, 0.0, z));

        var shadowVis = new ModelVisual3D
        {
            Content = new GeometryModel3D(_pieceFactory.ShadowQuadMesh, _materials.Shadow),
            Transform = shadowTransform
        };

        var pieceTranslate = new TranslateTransform3D(x, SetupDropStartHeight, z);
        var pieceVis = new ModelVisual3D
        {
            Content = _pieceFactory.BuildPieceModel(item.Piece, isWhiteBottom),
            Transform = pieceTranslate
        };

        var shadowAnim = BuildBounceKeyFrames(0.06, 1.0, 0.91);
        var dropAnim = BuildBounceKeyFrames(SetupDropStartHeight, 0.0, 0.18);
        dropAnim.Completed += (_, _) => OnPieceLanded(item.SquareIndex, pieceVis, shadowVis, isWhiteBottom, currentGen);

        _setupLayer.Children.Add(shadowVis);
        _setupLayer.Children.Add(pieceVis);

        shadowScale.BeginAnimation(ScaleTransform3D.ScaleXProperty, shadowAnim);
        shadowScale.BeginAnimation(ScaleTransform3D.ScaleZProperty, shadowAnim);
        pieceTranslate.BeginAnimation(TranslateTransform3D.OffsetYProperty, dropAnim);
    }

    private async Task PlayPieceDropSoundsAsync(
        SetupPieceItem item,
        int currentGen,
        Func<(bool Enabled, int VolumePercent)> getAudioState,
        CancellationToken ct)
    {
        try
        {
            await Task.Delay(SetupPieceFallMs, ct);
            if (_setupGeneration != currentGen || ct.IsCancellationRequested)
                return;

            PlayKnock(item.Piece.Type, item.VisualCol, isBounce: false, getAudioState);

            await Task.Delay(SetupPieceBounceUpMs + SetupPieceSettleMs, ct);
            if (_setupGeneration != currentGen || ct.IsCancellationRequested)
                return;

            PlayKnock(item.Piece.Type, item.VisualCol, isBounce: true, getAudioState);
        }
        catch (OperationCanceledException)
        {
            // Przerwanie przez kliknięcie lub powrót do menu
        }
    }

    private void PlayKnock(PieceType pieceType, int visualCol, bool isBounce, Func<(bool Enabled, int VolumePercent)> getAudioState)
    {
        var (enabled, volumePercent) = getAudioState();
        if (!enabled || volumePercent <= 0)
            return;

        float masterVolume = (float)Math.Clamp(volumePercent / 100.0, 0.0, 1.0);
        float pan = (float)(((visualCol - 3.5) / 3.5) * 0.45);
        _dropAudio.PlayPieceDrop(pieceType, masterVolume, pan, isBounce);
    }

    private void OnPieceLanded(
        int squareIndex,
        ModelVisual3D pieceVis,
        ModelVisual3D? shadowVis,
        bool isWhiteBottom,
        int currentGen)
    {
        if (_setupGeneration != currentGen)
            return;

        if (shadowVis is not null)
            _setupLayer.Children.Remove(shadowVis);
        _setupLayer.Children.Remove(pieceVis);

        _pendingSquareIndices.Remove(squareIndex);
        _syncSquare(squareIndex, isWhiteBottom, _isTopDown2D());
    }

    private static DoubleAnimationUsingKeyFrames BuildBounceKeyFrames(double start, double target, double bounce)
    {
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(
            target,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SetupPieceFallMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(
            bounce,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SetupPieceFallMs + SetupPieceBounceUpMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(
            target,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SetupPieceTotalDropMs)),
            new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        return anim;
    }
}