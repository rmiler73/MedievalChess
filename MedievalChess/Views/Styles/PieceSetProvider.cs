using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MedievalChess.Core.Models;

namespace MedievalChess.Views.Styles;

public sealed class PieceSetProvider
{
    public const string MedievalSetName = "Średniowieczny";
    public const string ClassicSetName = "Klasyczny";

    private const int TextureSize = 256;

    private static readonly IReadOnlyList<string> AvailableSets = [MedievalSetName];
    private static readonly Dictionary<(PieceColor Color, PieceType Type), BitmapSource> PieceBitmapCache = [];

    public IReadOnlyList<string> GetAvailableSets() => AvailableSets;

    public ImageSource GetPieceImage(Piece piece, string? setName = null)
        => GetMedievalPieceBitmap(piece);

    public static BitmapSource GetMedievalPieceBitmap(Piece piece)
    {
        var key = (piece.Color, piece.Type);
        if (PieceBitmapCache.TryGetValue(key, out var cached))
            return cached;

        BitmapSource rendered = RenderPieceBitmap(piece);
        PieceBitmapCache[key] = rendered;
        return rendered;
    }

    private static BitmapSource RenderPieceBitmap(Piece piece)
    {
        bool isWhite = piece.Color == PieceColor.White;

        var shape = BuildPieceGeometry(piece.Type);
        var detailLines = BuildPieceDetailLines(piece.Type);
        var detailFills = BuildPieceDetailFills(piece.Type);

        // Wypełnienie korpusu: ciepła kość słoniowa vs głęboki obsydian
        var fillBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0.25, 0.0),
            EndPoint = new Point(0.75, 1.0)
        };

        if (isWhite)
        {
            fillBrush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 251, 238), 0.0));
            fillBrush.GradientStops.Add(new GradientStop(Color.FromRgb(244, 232, 204), 0.6));
            fillBrush.GradientStops.Add(new GradientStop(Color.FromRgb(218, 198, 160), 1.0));
        }
        else
        {
            fillBrush.GradientStops.Add(new GradientStop(Color.FromRgb(44, 36, 32), 0.0));
            fillBrush.GradientStops.Add(new GradientStop(Color.FromRgb(24, 19, 17), 0.55));
            fillBrush.GradientStops.Add(new GradientStop(Color.FromRgb(11, 9, 8), 1.0));
        }
        fillBrush.Freeze();

        var shadowBrush = new SolidColorBrush(Color.FromArgb(128, 0, 0, 0));
        shadowBrush.Freeze();

        var outerDarkHaloBrush = new SolidColorBrush(Color.FromArgb(225, 10, 6, 4));
        outerDarkHaloBrush.Freeze();
        var outerDarkHaloPen = new Pen(outerDarkHaloBrush, 19.0)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        outerDarkHaloPen.Freeze();

        var borderBrush = new SolidColorBrush(isWhite
            ? Color.FromRgb(36, 20, 11)
            : Color.FromRgb(242, 208, 128));
        borderBrush.Freeze();

        var outerBorderPen = new Pen(borderBrush, isWhite ? 13.0 : 12.0)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        outerBorderPen.Freeze();

        var detailBrush = new SolidColorBrush(isWhite
            ? Color.FromRgb(74, 46, 22)
            : Color.FromRgb(236, 198, 114));
        detailBrush.Freeze();

        var detailPen = new Pen(detailBrush, 4.4)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        detailPen.Freeze();

        var dv = new DrawingVisual();
        using (DrawingContext dc = dv.RenderOpen())
        {
            // 1. Miękki cień kontaktowy pod podstawą figury
            dc.DrawEllipse(shadowBrush, null, new Point(128, 224), 76, 14);

            // 2. Zewnętrzna kontrastowa obwódka (czarna bierka ma dodatkowy ciemny rant pod złotem)
            if (!isWhite)
                dc.DrawGeometry(null, outerDarkHaloPen, shape);

            dc.DrawGeometry(null, outerBorderPen, shape);

            // 3. Czyste wypełnienie korpusu
            dc.DrawGeometry(fillBrush, null, shape);

            // 4. Detale rysunkowe wewnątrz sylwetki
            if (detailLines is not null)
                dc.DrawGeometry(null, detailPen, detailLines);

            if (detailFills is not null)
                dc.DrawGeometry(detailBrush, null, detailFills);
        }

        var rtb = new RenderTargetBitmap(TextureSize, TextureSize, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private static Geometry BuildPieceGeometry(PieceType type) => type switch
    {
        PieceType.Pawn => BuildPawnGeometry(),
        PieceType.Rook => BuildRookGeometry(),
        PieceType.Knight => BuildKnightGeometry(),
        PieceType.Bishop => BuildBishopGeometry(),
        PieceType.Queen => BuildQueenGeometry(),
        PieceType.King => BuildKingGeometry(),
        _ => BuildPawnGeometry()
    };

    private static Geometry BuildPawnGeometry()
    {
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };

        var body = new PathGeometry();
        var fig = new PathFigure { StartPoint = new Point(72, 220), IsClosed = true };
        fig.Segments.Add(new LineSegment(new Point(184, 220), true));
        fig.Segments.Add(new LineSegment(new Point(184, 206), true));
        fig.Segments.Add(new BezierSegment(new Point(176, 192), new Point(156, 182), new Point(150, 152), true));
        fig.Segments.Add(new LineSegment(new Point(144, 118), true));
        fig.Segments.Add(new LineSegment(new Point(112, 118), true));
        fig.Segments.Add(new LineSegment(new Point(106, 152), true));
        fig.Segments.Add(new BezierSegment(new Point(100, 182), new Point(80, 192), new Point(72, 206), true));
        body.Figures.Add(fig);
        group.Children.Add(body);

        group.Children.Add(new RectangleGeometry(new Rect(96, 104, 64, 16), 7, 7));
        group.Children.Add(new EllipseGeometry(new Point(128, 76), 31, 31));

        group.Freeze();
        return group;
    }

    private static Geometry BuildRookGeometry()
    {
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };

        group.Children.Add(new RectangleGeometry(new Rect(64, 198, 128, 22), 5, 5));
        group.Children.Add(new RectangleGeometry(new Rect(78, 180, 100, 20), 4, 4));
        group.Children.Add(CreatePolygon(
            new Point(86, 182),
            new Point(170, 182),
            new Point(162, 92),
            new Point(94, 92)));
        group.Children.Add(CreatePolygon(
            new Point(76, 94),
            new Point(180, 94),
            new Point(184, 72),
            new Point(72, 72)));

        group.Children.Add(new RectangleGeometry(new Rect(72, 42, 27, 32), 2, 2));
        group.Children.Add(new RectangleGeometry(new Rect(114, 42, 28, 32), 2, 2));
        group.Children.Add(new RectangleGeometry(new Rect(157, 42, 27, 32), 2, 2));

        group.Freeze();
        return group;
    }

    private static Geometry BuildKnightGeometry()
    {
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };

        group.Children.Add(new RectangleGeometry(new Rect(64, 198, 128, 22), 5, 5));
        group.Children.Add(new RectangleGeometry(new Rect(78, 180, 100, 20), 4, 4));

        var horse = new PathGeometry();
        var fig = new PathFigure { StartPoint = new Point(176, 182), IsClosed = true };
        fig.Segments.Add(new BezierSegment(new Point(190, 128), new Point(180, 66), new Point(132, 48), true));
        fig.Segments.Add(new LineSegment(new Point(126, 28), true));
        fig.Segments.Add(new LineSegment(new Point(110, 48), true));
        fig.Segments.Add(new BezierSegment(new Point(96, 56), new Point(78, 86), new Point(62, 114), true));
        fig.Segments.Add(new BezierSegment(new Point(52, 126), new Point(56, 144), new Point(72, 146), true));
        fig.Segments.Add(new BezierSegment(new Point(92, 146), new Point(108, 128), new Point(120, 124), true));
        fig.Segments.Add(new BezierSegment(new Point(102, 144), new Point(84, 166), new Point(80, 182), true));
        horse.Figures.Add(fig);
        group.Children.Add(horse);

        group.Freeze();
        return group;
    }

    private static Geometry BuildBishopGeometry()
    {
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };

        group.Children.Add(new RectangleGeometry(new Rect(64, 198, 128, 22), 5, 5));
        group.Children.Add(new RectangleGeometry(new Rect(80, 180, 96, 20), 4, 4));
        group.Children.Add(CreatePolygon(
            new Point(88, 182),
            new Point(168, 182),
            new Point(148, 134),
            new Point(108, 134)));
        group.Children.Add(new RectangleGeometry(new Rect(94, 120, 68, 16), 6, 6));

        var mitre = new PathGeometry();
        var fig = new PathFigure { StartPoint = new Point(104, 122), IsClosed = true };
        fig.Segments.Add(new BezierSegment(new Point(84, 96), new Point(92, 64), new Point(128, 48), true));
        fig.Segments.Add(new BezierSegment(new Point(164, 64), new Point(172, 96), new Point(152, 122), true));
        mitre.Figures.Add(fig);
        group.Children.Add(mitre);

        group.Children.Add(new EllipseGeometry(new Point(128, 38), 10, 10));

        group.Freeze();
        return group;
    }

    private static Geometry BuildQueenGeometry()
    {
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };

        group.Children.Add(new RectangleGeometry(new Rect(60, 198, 136, 22), 5, 5));
        group.Children.Add(CreatePolygon(
            new Point(76, 198),
            new Point(180, 198),
            new Point(164, 146),
            new Point(92, 146)));

        group.Children.Add(CreatePolygon(
            new Point(88, 150),
            new Point(58, 86),
            new Point(96, 124),
            new Point(92, 66),
            new Point(116, 118),
            new Point(128, 52),
            new Point(140, 118),
            new Point(164, 66),
            new Point(160, 124),
            new Point(198, 86),
            new Point(168, 150)));

        group.Children.Add(new EllipseGeometry(new Point(56, 78), 9.5, 9.5));
        group.Children.Add(new EllipseGeometry(new Point(90, 58), 9.5, 9.5));
        group.Children.Add(new EllipseGeometry(new Point(128, 44), 10.5, 10.5));
        group.Children.Add(new EllipseGeometry(new Point(166, 58), 9.5, 9.5));
        group.Children.Add(new EllipseGeometry(new Point(200, 78), 9.5, 9.5));

        group.Freeze();
        return group;
    }

    private static Geometry BuildKingGeometry()
    {
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };

        group.Children.Add(new RectangleGeometry(new Rect(60, 198, 136, 22), 5, 5));
        group.Children.Add(CreatePolygon(
            new Point(76, 198),
            new Point(180, 198),
            new Point(166, 148),
            new Point(90, 148)));
        group.Children.Add(new RectangleGeometry(new Rect(84, 138, 88, 14), 6, 6));

        group.Children.Add(new EllipseGeometry(new Point(96, 110), 34, 32));
        group.Children.Add(new EllipseGeometry(new Point(160, 110), 34, 32));
        group.Children.Add(new EllipseGeometry(new Point(128, 102), 24, 28));
        group.Children.Add(new RectangleGeometry(new Rect(120, 24, 16, 62), 3, 3));
        group.Children.Add(new RectangleGeometry(new Rect(102, 38, 52, 15), 3, 3));

        group.Freeze();
        return group;
    }

    private static Geometry? BuildPieceDetailLines(PieceType type)
    {
        var geom = new PathGeometry();

        switch (type)
        {
            case PieceType.Pawn:
                AddLineFigure(geom, new Point(82, 202), new Point(174, 202));
                AddLineFigure(geom, new Point(106, 112), new Point(150, 112));
                break;

            case PieceType.Rook:
                AddLineFigure(geom, new Point(80, 90), new Point(176, 90));
                AddLineFigure(geom, new Point(84, 198), new Point(172, 198));
                AddLineFigure(geom, new Point(128, 122), new Point(128, 154));
                break;

            case PieceType.Knight:
                var mane = new PathFigure { StartPoint = new Point(164, 174), IsClosed = false };
                mane.Segments.Add(new BezierSegment(new Point(174, 126), new Point(166, 74), new Point(132, 58), true));
                geom.Figures.Add(mane);
                AddLineFigure(geom, new Point(84, 198), new Point(172, 198));
                AddLineFigure(geom, new Point(68, 134), new Point(80, 130));
                break;

            case PieceType.Bishop:
                AddLineFigure(geom, new Point(138, 70), new Point(158, 86));
                AddLineFigure(geom, new Point(120, 84), new Point(120, 108));
                AddLineFigure(geom, new Point(108, 96), new Point(132, 96));
                AddLineFigure(geom, new Point(100, 128), new Point(156, 128));
                AddLineFigure(geom, new Point(86, 198), new Point(170, 198));
                break;

            case PieceType.Queen:
                AddLineFigure(geom, new Point(90, 152), new Point(166, 152));
                AddLineFigure(geom, new Point(84, 174), new Point(172, 174));
                AddLineFigure(geom, new Point(78, 198), new Point(178, 198));
                break;

            case PieceType.King:
                AddLineFigure(geom, new Point(128, 86), new Point(128, 138));
                AddLineFigure(geom, new Point(90, 145), new Point(166, 145));
                AddLineFigure(geom, new Point(84, 172), new Point(172, 172));
                AddLineFigure(geom, new Point(78, 198), new Point(178, 198));
                break;

            default:
                return null;
        }

        geom.Freeze();
        return geom;
    }

    private static Geometry? BuildPieceDetailFills(PieceType type)
    {
        if (type == PieceType.Knight)
        {
            var eye = new EllipseGeometry(new Point(100, 84), 5.2, 4.2);
            eye.Freeze();
            return eye;
        }

        return null;
    }

    private static PathGeometry CreatePolygon(params Point[] points)
    {
        var geom = new PathGeometry();
        var fig = new PathFigure { StartPoint = points[0], IsClosed = true };
        for (int i = 1; i < points.Length; i++)
            fig.Segments.Add(new LineSegment(points[i], true));
        geom.Figures.Add(fig);
        return geom;
    }

    private static void AddLineFigure(PathGeometry geom, Point from, Point to)
    {
        var fig = new PathFigure { StartPoint = from, IsClosed = false };
        fig.Segments.Add(new LineSegment(to, true));
        geom.Figures.Add(fig);
    }
}