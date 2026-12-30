using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Microsoft.Win32;
using MedievalChess.ViewModels;

namespace MedievalChess.Views;

public partial class ReplayView : UserControl
{
    private const double TileSize = 680.0 / 8.0;
    private const int SlideDurationMs = 280;

    private ReplayViewModel? _viewModel;
    private int _animGeneration;

    public ReplayView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.MoveAnimationRequested -= OnMoveAnimationRequested;
            _viewModel.MoveArrowChanged -= OnMoveArrowChanged;
            _viewModel.ClearVisualEffectsRequested -= OnClearVisualEffectsRequested;
            _viewModel.CurrentMovePairChanged -= OnCurrentMovePairChanged;
        }

        _viewModel = e.NewValue as ReplayViewModel;

        if (_viewModel is not null)
        {
            _viewModel.MoveAnimationRequested += OnMoveAnimationRequested;
            _viewModel.MoveArrowChanged += OnMoveArrowChanged;
            _viewModel.ClearVisualEffectsRequested += OnClearVisualEffectsRequested;
            _viewModel.CurrentMovePairChanged += OnCurrentMovePairChanged;
        }
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
            Dispatcher.BeginInvoke(() => Focus());
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_viewModel is null)
            return;

        if (_viewModel.IsDeleteConfirmVisible)
        {
            if (e.Key == Key.Escape)
            {
                _viewModel.CancelDeleteGameCommand.Execute(null);
                e.Handled = true;
            }
            return;
        }

        if (Keyboard.FocusedElement is ComboBox)
            return;

        switch (e.Key)
        {
            case Key.Left:
                _viewModel.PreviousMoveCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Right:
                _viewModel.NextMoveCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Home:
                _viewModel.GoToStartCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.End:
                _viewModel.GoToEndCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Space:
                _viewModel.ToggleAutoPlayCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Escape:
                _viewModel.CloseCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void OnExportPgnClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel?.SelectedGame is not { } item)
            return;

        var dialog = new SaveFileDialog
        {
            Title = "Eksportuj partię do pliku PGN",
            Filter = "Plik szachowy PGN (*.pgn)|*.pgn|Wszystkie pliki (*.*)|*.*",
            DefaultExt = ".pgn",
            FileName = $"partia_{item.Record.PlayedAt:yyyy-MM-dd_HH-mm}_{item.DifficultyTitle}.pgn"
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
            return;

        try
        {
            File.WriteAllText(dialog.FileName, item.Record.Pgn, Encoding.UTF8);
            _viewModel.NotifyExportSuccess(System.IO.Path.GetFileName(dialog.FileName));
        }
        catch (Exception ex)
        {
            _viewModel.NotifyExportError(ex.Message);
        }
    }

    private void OnCurrentMovePairChanged(ReplayMovePairItem pair)
    {
        MovesListBox.ScrollIntoView(pair);
    }

    private void OnMoveArrowChanged(MoveArrowVisual? arrow)
    {
        ArrowCanvas.Children.Clear();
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

        double headLen = 26.0;
        double headHalfWidth = 13.0;
        double shaftEndX = tipX - ux * (headLen - 5.0);
        double shaftEndY = tipY - uy * (headLen - 5.0);

        Color mainColor = arrow.IsCapture
            ? Color.FromArgb(200, 232, 78, 54)
            : Color.FromArgb(200, 245, 204, 72);

        Color outlineColor = Color.FromArgb(165, 24, 14, 8);

        ArrowCanvas.Children.Add(new Line
        {
            X1 = startX,
            Y1 = startY,
            X2 = shaftEndX,
            Y2 = shaftEndY,
            Stroke = new SolidColorBrush(outlineColor),
            StrokeThickness = 11.5,
            StrokeStartLineCap = PenLineCap.Round
        });

        ArrowCanvas.Children.Add(BuildArrowHead(
            tipX + ux * 2.0, tipY + uy * 2.0,
            ux, uy, px, py,
            headLen + 3.5, headHalfWidth + 2.5,
            outlineColor));

        ArrowCanvas.Children.Add(new Line
        {
            X1 = startX,
            Y1 = startY,
            X2 = shaftEndX,
            Y2 = shaftEndY,
            Stroke = new SolidColorBrush(mainColor),
            StrokeThickness = 6.5,
            StrokeStartLineCap = PenLineCap.Round
        });

        ArrowCanvas.Children.Add(BuildArrowHead(
            tipX, tipY,
            ux, uy, px, py,
            headLen, headHalfWidth,
            mainColor));
    }

    private async Task OnMoveAnimationRequested(ReplayMoveAnimationVisual visual, CancellationToken ct)
    {
        int myGen = ++_animGeneration;
        AnimationCanvas.Children.Clear();

        var arrow = visual.Arrow;
        AddSlidingPiece(visual.PieceImage, arrow.FromVisualRow, arrow.FromVisualCol, arrow.ToVisualRow, arrow.ToVisualCol);

        if (visual.HasRookMove && visual.RookImage is not null)
        {
            AddSlidingPiece(
                visual.RookImage,
                visual.RookFromVisualRow, visual.RookFromVisualCol,
                visual.RookToVisualRow, visual.RookToVisualCol);
        }

        try
        {
            await Task.Delay(SlideDurationMs, ct);
        }
        finally
        {
            if (_animGeneration == myGen)
                AnimationCanvas.Children.Clear();
        }
    }

    private void OnClearVisualEffectsRequested()
    {
        _animGeneration++;
        AnimationCanvas.Children.Clear();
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
                BlurRadius = 14,
                ShadowDepth = 6,
                Opacity = 0.65
            }
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

        Canvas.SetLeft(img, startX);
        Canvas.SetTop(img, startY);
        AnimationCanvas.Children.Add(img);

        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        img.BeginAnimation(Canvas.LeftProperty,
            new DoubleAnimation(startX, endX, TimeSpan.FromMilliseconds(SlideDurationMs)) { EasingFunction = ease });
        img.BeginAnimation(Canvas.TopProperty,
            new DoubleAnimation(startY, endY, TimeSpan.FromMilliseconds(SlideDurationMs)) { EasingFunction = ease });

        var liftAnim = new DoubleAnimationUsingKeyFrames();
        liftAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        liftAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.18, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SlideDurationMs / 2.0)),
            new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        liftAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(SlideDurationMs)),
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