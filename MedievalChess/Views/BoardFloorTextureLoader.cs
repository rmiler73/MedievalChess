using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MedievalChess.Views;

internal static class BoardFloorTextureLoader
{
    private static readonly string[] FloorImageExtensions = [".png", ".jpg", ".jpeg"];
    private static BitmapSource? _manuscriptFloorTexture;

    public static BitmapSource GetManuscriptFloorTexture()
    {
        return _manuscriptFloorTexture ??= TryLoadCustomFloorTexture() ?? CreateFallbackManuscriptTexture(1536);
    }

    private static BitmapSource? TryLoadCustomFloorTexture()
    {
        string[] baseDirs =
        [
            AppContext.BaseDirectory,
            Directory.GetCurrentDirectory()
        ];

        string[] relativeFolders =
        [
            Path.Combine("Assets", "Textures"),
            Path.Combine("Assets", "Images"),
            "Assets"
        ];

        foreach (string baseDir in baseDirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (string folder in relativeFolders)
            {
                foreach (string ext in FloorImageExtensions)
                {
                    string candidate = Path.Combine(baseDir, folder, $"board_bg{ext}");
                    if (!File.Exists(candidate))
                        continue;

                    BitmapSource? loaded = LoadAndToneFloorTexture(candidate);
                    if (loaded is not null)
                        return loaded;
                }
            }
        }

        return null;
    }

    private static BitmapSource? LoadAndToneFloorTexture(string filePath)
    {
        try
        {
            var decoder = new BitmapImage();
            decoder.BeginInit();
            decoder.UriSource = new Uri(filePath, UriKind.Absolute);
            decoder.CacheOption = BitmapCacheOption.OnLoad;
            decoder.EndInit();
            decoder.Freeze();

            var bgra = new FormatConvertedBitmap(decoder, PixelFormats.Bgra32, null, 0);
            bgra.Freeze();

            int width = bgra.PixelWidth;
            int height = bgra.PixelHeight;
            if (width <= 0 || height <= 0)
                return null;

            int stride = width * 4;
            byte[] pixels = new byte[height * stride];
            bgra.CopyPixels(pixels, stride, 0);

            const double brightness = 0.62;
            const double featherSpan = 0.06;

            for (int py = 0; py < height; py++)
            {
                double ny = (py + 0.5) / height;
                double edgeY = Math.Min(ny, 1.0 - ny);

                for (int px = 0; px < width; px++)
                {
                    double nx = (px + 0.5) / width;
                    double edgeX = Math.Min(nx, 1.0 - nx);
                    double edgeDist = Math.Min(edgeX, edgeY);

                    double alphaFade = edgeDist < featherSpan
                        ? WoodTextureFactory.Smoothstep(0.0, featherSpan, edgeDist)
                        : 1.0;

                    int idx = py * stride + px * 4;
                    double finalA = (pixels[idx + 3] / 255.0) * alphaFade;
                    double mul = brightness * finalA;

                    pixels[idx] = WoodTextureFactory.ClampByte(pixels[idx] * mul);
                    pixels[idx + 1] = WoodTextureFactory.ClampByte(pixels[idx + 1] * mul);
                    pixels[idx + 2] = WoodTextureFactory.ClampByte(pixels[idx + 2] * mul);
                    pixels[idx + 3] = WoodTextureFactory.ClampByte(finalA * 255.0);
                }
            }

            var toned = BitmapSource.Create(width, height, 96.0, 96.0, PixelFormats.Pbgra32, null, pixels, stride);
            toned.Freeze();
            return toned;
        }
        catch
        {
            return null;
        }
    }

    private static BitmapSource CreateFallbackManuscriptTexture(int size)
    {
        var bgBrush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.46),
            GradientOrigin = new Point(0.5, 0.46),
            RadiusX = 0.56,
            RadiusY = 0.56
        };
        bgBrush.GradientStops.Add(new GradientStop(Color.FromRgb(82, 67, 50), 0.0));
        bgBrush.GradientStops.Add(new GradientStop(Color.FromRgb(48, 38, 29), 0.54));
        bgBrush.GradientStops.Add(new GradientStop(Color.FromRgb(14, 10, 8), 1.0));
        bgBrush.Freeze();

        var inkBrush = new SolidColorBrush(Color.FromArgb(72, 178, 152, 102));
        inkBrush.Freeze();
        var inkPen = new Pen(inkBrush, 2.4);
        inkPen.Freeze();

        var faintInkBrush = new SolidColorBrush(Color.FromArgb(44, 158, 134, 92));
        faintInkBrush.Freeze();
        var faintInkPen = new Pen(faintInkBrush, 1.3);
        faintInkPen.Freeze();

        var crimsonTint = new SolidColorBrush(Color.FromArgb(28, 132, 46, 38));
        crimsonTint.Freeze();
        var sageTint = new SolidColorBrush(Color.FromArgb(24, 74, 96, 72));
        sageTint.Freeze();
        var goldTint = new SolidColorBrush(Color.FromArgb(34, 186, 152, 88));
        goldTint.Freeze();

        var dv = new DrawingVisual();
        using (DrawingContext dc = dv.RenderOpen())
        {
            dc.DrawRectangle(bgBrush, null, new Rect(0, 0, size, size));

            double outer = size * 0.075;
            double inner = size * 0.115;
            dc.DrawRectangle(null, inkPen, new Rect(outer, outer, size - outer * 2, size - outer * 2));
            dc.DrawRectangle(null, faintInkPen, new Rect(inner, inner, size - inner * 2, size - inner * 2));

            double innerFrame = size * 0.22;
            dc.DrawRectangle(null, inkPen, new Rect(innerFrame, innerFrame, size - innerFrame * 2, size - innerFrame * 2));
            dc.DrawRectangle(null, faintInkPen, new Rect(innerFrame + 18, innerFrame + 18, size - (innerFrame + 18) * 2, size - (innerFrame + 18) * 2));

            double bandMid = (outer + inner) * 0.5;
            int lobes = 18;
            double span = (size - inner * 2) / lobes;

            for (int i = 0; i < lobes; i++)
            {
                double x0 = inner + i * span;
                double cx = x0 + span * 0.5;

                DrawScrollArc(dc, inkPen, x0, bandMid, cx, bandMid - 24, x0 + span, bandMid);
                DrawScrollArc(dc, inkPen, x0, size - bandMid, cx, size - bandMid + 24, x0 + span, size - bandMid);
                dc.DrawEllipse(i % 2 == 0 ? crimsonTint : sageTint, faintInkPen, new Point(cx, bandMid), 9, 5.5);
                dc.DrawEllipse(i % 2 == 0 ? sageTint : crimsonTint, faintInkPen, new Point(cx, size - bandMid), 9, 5.5);

                double y0 = inner + i * span;
                double cy = y0 + span * 0.5;
                DrawScrollArc(dc, inkPen, bandMid, y0, bandMid - 24, cy, bandMid, y0 + span);
                DrawScrollArc(dc, inkPen, size - bandMid, y0, size - bandMid + 24, cy, size - bandMid, y0 + span);
                dc.DrawEllipse(i % 2 == 0 ? sageTint : crimsonTint, faintInkPen, new Point(bandMid, cy), 5.5, 9);
                dc.DrawEllipse(i % 2 == 0 ? crimsonTint : sageTint, faintInkPen, new Point(size - bandMid, cy), 5.5, 9);
            }

            Point[] corners =
            [
                new(outer, outer),
                new(size - outer, outer),
                new(size - outer, size - outer),
                new(outer, size - outer)
            ];
            foreach (var c in corners)
                DrawGothicRosette(dc, inkPen, faintInkPen, goldTint, c, radius: 70);

            DrawHeraldicShield(dc, inkPen, faintInkPen, crimsonTint, new Point(size * 0.168, size * 0.50), 52);
            DrawHeraldicShield(dc, inkPen, faintInkPen, goldTint, new Point(size * 0.832, size * 0.50), 52);
            DrawHeraldicShield(dc, inkPen, faintInkPen, sageTint, new Point(size * 0.50, size * 0.168), 46);
            DrawHeraldicShield(dc, inkPen, faintInkPen, crimsonTint, new Point(size * 0.50, size * 0.832), 46);
        }

        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private static void DrawScrollArc(DrawingContext dc, Pen pen, double x0, double y0, double cx, double cy, double x1, double y1)
    {
        var geom = new PathGeometry();
        var fig = new PathFigure { StartPoint = new Point(x0, y0), IsClosed = false };
        fig.Segments.Add(new QuadraticBezierSegment(new Point(cx, cy), new Point(x1, y1), true));
        geom.Figures.Add(fig);
        dc.DrawGeometry(null, pen, geom);
    }

    private static void DrawGothicRosette(DrawingContext dc, Pen pen, Pen faintPen, Brush fill, Point center, double radius)
    {
        dc.DrawEllipse(fill, pen, center, radius, radius);
        dc.DrawEllipse(null, faintPen, center, radius * 0.62, radius * 0.62);

        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4.0;
            dc.DrawLine(faintPen, center, new Point(center.X + Math.Cos(a) * radius * 0.88, center.Y + Math.Sin(a) * radius * 0.88));
        }
    }

    private static void DrawHeraldicShield(DrawingContext dc, Pen pen, Pen faintPen, Brush fill, Point center, double size)
    {
        double hw = size * 0.72;
        double hh = size;
        var geom = new PathGeometry();
        var fig = new PathFigure { StartPoint = new Point(center.X - hw, center.Y - hh * 0.75), IsClosed = true };
        fig.Segments.Add(new LineSegment(new Point(center.X + hw, center.Y - hh * 0.75), true));
        fig.Segments.Add(new LineSegment(new Point(center.X + hw, center.Y + hh * 0.1), true));
        fig.Segments.Add(new QuadraticBezierSegment(new Point(center.X + hw * 0.45, center.Y + hh * 0.88), new Point(center.X, center.Y + hh), true));
        fig.Segments.Add(new QuadraticBezierSegment(new Point(center.X - hw * 0.45, center.Y + hh * 0.88), new Point(center.X - hw, center.Y + hh * 0.1), true));
        geom.Figures.Add(fig);

        dc.DrawGeometry(fill, pen, geom);
        dc.DrawLine(faintPen, new Point(center.X, center.Y - hh * 0.72), new Point(center.X, center.Y + hh * 0.94));
        dc.DrawLine(faintPen, new Point(center.X - hw * 0.95, center.Y - hh * 0.15), new Point(center.X + hw * 0.95, center.Y - hh * 0.15));
    }
}