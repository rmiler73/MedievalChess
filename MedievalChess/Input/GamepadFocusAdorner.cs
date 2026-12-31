using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace MedievalChess.Input;

/// <summary>
/// Rysuje wyraźną, złotą średniowieczną ramkę wokół elementu wybranego krzyżakiem pada
/// bez ingerowania w niestandardowe szablony kontrolek.
/// </summary>
internal sealed class GamepadFocusAdorner : Adorner
{
    private static readonly Pen OuterGlowPen;
    private static readonly Pen InnerGoldPen;

    static GamepadFocusAdorner()
    {
        var glowBrush = new SolidColorBrush(Color.FromArgb(135, 232, 198, 112));
        glowBrush.Freeze();
        OuterGlowPen = new Pen(glowBrush, 5.5) { LineJoin = PenLineJoin.Round };
        OuterGlowPen.Freeze();

        var goldBrush = new SolidColorBrush(Color.FromRgb(255, 240, 184));
        goldBrush.Freeze();
        InnerGoldPen = new Pen(goldBrush, 2.2) { LineJoin = PenLineJoin.Round };
        InnerGoldPen.Freeze();
    }

    public GamepadFocusAdorner(UIElement adornedElement)
        : base(adornedElement)
    {
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        Size size = AdornedElement.RenderSize;
        if (size.Width <= 1 || size.Height <= 1)
            return;

        var rect = new Rect(-2, -2, size.Width + 4, size.Height + 4);
        drawingContext.DrawRoundedRectangle(null, OuterGlowPen, rect, 5, 5);
        drawingContext.DrawRoundedRectangle(null, InnerGoldPen, rect, 5, 5);
    }
}