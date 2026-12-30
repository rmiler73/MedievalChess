using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MedievalChess.Core.Models;

namespace MedievalChess.Views.Styles;

public sealed class PieceSetProvider
{
    public const string MedievalSetName = "Średniowieczny";
    public const string ClassicSetName = "Klasyczny";

    private readonly string _pieceSetsRoot;
    private readonly Dictionary<string, ImageSource> _cache = new(StringComparer.OrdinalIgnoreCase);

    public PieceSetProvider()
    {
        _pieceSetsRoot = Path.Combine(AppContext.BaseDirectory, "Assets", "PieceSets");
    }

    public IReadOnlyList<string> GetAvailableSets()
    {
        var sets = new List<string> { MedievalSetName, ClassicSetName };

        if (Directory.Exists(_pieceSetsRoot))
        {
            foreach (string dir in Directory.GetDirectories(_pieceSetsRoot))
            {
                string folderName = Path.GetFileName(dir);
                if (folderName.Equals("Medieval", StringComparison.OrdinalIgnoreCase)
                    || folderName.Equals("Classic", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (Directory.EnumerateFiles(dir, "*.png").Any())
                    sets.Add(folderName);
            }
        }

        return sets;
    }

    public ImageSource GetPieceImage(Piece piece, string setName)
    {
        string cacheKey = $"{setName}:{piece.AssetKey}";
        if (_cache.TryGetValue(cacheKey, out var cached))
            return cached;

        ImageSource image = TryLoadPngFromDisk(piece, setName)
            ?? (setName == ClassicSetName
                ? RenderClassicVector(piece)
                : RenderMedievalVector(piece));

        if (image.CanFreeze)
            image.Freeze();

        _cache[cacheKey] = image;
        return image;
    }

    private ImageSource? TryLoadPngFromDisk(Piece piece, string setName)
    {
        string folder = setName switch
        {
            MedievalSetName => "Medieval",
            ClassicSetName => "Classic",
            _ => setName
        };

        string path = Path.Combine(_pieceSetsRoot, folder, $"{piece.AssetKey}.png");
        if (!File.Exists(path))
            return null;

        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.UriSource = new Uri(path, UriKind.Absolute);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    /// <summary>
    /// Styl Średniowieczny: herbowe tarcze ze złoceniami i wyrazistą figurą wewnątrz.
    /// </summary>
    private static ImageSource RenderMedievalVector(Piece piece)
    {
        var group = new DrawingGroup();

        // Niewidzialne tło 100x100 ustalające jednolity układ odniesienia
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 100, 100))));

        bool isWhite = piece.Color == PieceColor.White;

        // Kształt tarczy rycerskiej
        var shieldGeo = Geometry.Parse("M 18,12 L 82,12 L 82,56 C 82,76 64,88 50,94 C 36,88 18,76 18,56 Z");

        // Cień pod tarczą
        var shadowGeo = shieldGeo.Clone();
        shadowGeo.Transform = new TranslateTransform(2.5, 3.5);
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), null, shadowGeo));

        // Wypełnienie tarczy
        Brush shieldFill = isWhite
            ? new LinearGradientBrush(
                Color.FromRgb(249, 238, 210),
                Color.FromRgb(217, 193, 146),
                new Point(0, 0), new Point(1, 1))
            : new LinearGradientBrush(
                Color.FromRgb(58, 36, 32),
                Color.FromRgb(22, 14, 12),
                new Point(0, 0), new Point(1, 1));

        Brush goldRim = isWhite
            ? new LinearGradientBrush(Color.FromRgb(176, 132, 42), Color.FromRgb(110, 78, 18), 45)
            : new LinearGradientBrush(Color.FromRgb(235, 198, 98), Color.FromRgb(150, 108, 28), 45);

        group.Children.Add(new GeometryDrawing(shieldFill, new Pen(goldRim, 4.2), shieldGeo));

        // Wewnętrzna ramka zdobnicza tarczy
        var innerShield = shieldGeo.Clone();
        innerShield.Transform = new TransformGroup
        {
            Children =
            {
                new ScaleTransform(0.86, 0.86, 50, 52)
            }
        };
        group.Children.Add(new GeometryDrawing(
            null,
            new Pen(new SolidColorBrush(isWhite ? Color.FromArgb(110, 135, 95, 25) : Color.FromArgb(120, 224, 184, 84)), 1.4),
            innerShield));

        // Sylwetka figury (używamy pełnego glifu szachowego, żeby biała figura była równie wyraźna jak czarna)
        Geometry glyphGeo = BuildCenteredGlyphGeometry(GetSolidGlyph(piece.Type), fontSize: 58, centerX: 50, centerY: 50);

        Brush glyphFill = isWhite
            ? new LinearGradientBrush(Color.FromRgb(74, 42, 18), Color.FromRgb(38, 20, 8), 90)
            : new LinearGradientBrush(Color.FromRgb(245, 214, 128), Color.FromRgb(196, 152, 54), 90);

        Pen glyphPen = isWhite
            ? new Pen(new SolidColorBrush(Color.FromRgb(255, 245, 220)), 1.0)
            : new Pen(new SolidColorBrush(Color.FromRgb(15, 8, 5)), 1.6);

        group.Children.Add(new GeometryDrawing(glyphFill, glyphPen, glyphGeo));

        return new DrawingImage(group);
    }

    /// <summary>
    /// Styl Klasyczny: bardzo czytelne, kontrastowe figury idealne do nauki i szybkiej gry.
    /// </summary>
    private static ImageSource RenderClassicVector(Piece piece)
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 100, 100))));

        bool isWhite = piece.Color == PieceColor.White;
        Geometry glyphGeo = BuildCenteredGlyphGeometry(GetSolidGlyph(piece.Type), fontSize: 78, centerX: 50, centerY: 50);

        // Delikatny cień
        var shadowGeo = glyphGeo.Clone();
        shadowGeo.Transform = new TranslateTransform(2.5, 3.0);
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(115, 0, 0, 0)), null, shadowGeo));

        Brush fill = isWhite
            ? new LinearGradientBrush(Color.FromRgb(255, 252, 240), Color.FromRgb(230, 214, 180), 90)
            : new LinearGradientBrush(Color.FromRgb(56, 48, 44), Color.FromRgb(18, 14, 12), 90);

        Pen outline = isWhite
            ? new Pen(new SolidColorBrush(Color.FromRgb(42, 28, 16)), 2.8)
            : new Pen(new SolidColorBrush(Color.FromRgb(232, 204, 134)), 2.2);

        outline.LineJoin = PenLineJoin.Round;
        group.Children.Add(new GeometryDrawing(fill, outline, glyphGeo));

        return new DrawingImage(group);
    }

    private static string GetSolidGlyph(PieceType type) => type switch
    {
        PieceType.King => "♚",
        PieceType.Queen => "♛",
        PieceType.Rook => "♜",
        PieceType.Bishop => "♝",
        PieceType.Knight => "♞",
        PieceType.Pawn => "♟",
        _ => "♟"
    };

    private static Geometry BuildCenteredGlyphGeometry(string glyph, double fontSize, double centerX, double centerY)
    {
        var formatted = new FormattedText(
            glyph,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI Symbol, Cambria, Georgia"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            fontSize,
            Brushes.Black,
            pixelsPerDip: 1.0);

        Geometry geo = formatted.BuildGeometry(new Point(0, 0));
        Rect bounds = geo.Bounds;

        if (!bounds.IsEmpty)
        {
            double dx = centerX - (bounds.X + bounds.Width / 2.0);
            double dy = centerY - (bounds.Y + bounds.Height / 2.0);
            geo.Transform = new TranslateTransform(dx, dy);
        }

        return geo;
    }
}