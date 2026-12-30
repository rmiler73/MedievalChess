using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MedievalChess.Views;

public static class WoodTextureFactory
{
    public const double BoardHalfExtent = 4.78;

    private static BitmapSource[]? _lightTileTextures;
    private static BitmapSource[]? _darkTileTextures;
    private static BitmapSource? _marquetryFrameTopTexture;
    private static BitmapSource? _frameSideWoodTexture;
    private static BitmapSource? _manuscriptFloorTexture;

    public static IReadOnlyList<BitmapSource> GetLightTileTextures()
    {
        if (_lightTileTextures is not null)
            return _lightTileTextures;

        _lightTileTextures =
        [
            CreateInlaidTileTexture(256, seed: 101, horizontalGrain: true,
                earlyR: 218, earlyG: 185, earlyB: 138,
                lateR: 210, lateG: 176, lateB: 128,
                poreR: 198, poreG: 162, poreB: 114),
            CreateInlaidTileTexture(256, seed: 217, horizontalGrain: true,
                earlyR: 215, earlyG: 182, earlyB: 135,
                lateR: 207, lateG: 173, lateB: 125,
                poreR: 195, poreG: 159, poreB: 111),
            CreateInlaidTileTexture(256, seed: 353, horizontalGrain: true,
                earlyR: 220, earlyG: 187, earlyB: 140,
                lateR: 212, lateG: 178, lateB: 130,
                poreR: 200, poreG: 164, poreB: 116),
            CreateInlaidTileTexture(256, seed: 487, horizontalGrain: true,
                earlyR: 213, earlyG: 180, earlyB: 133,
                lateR: 205, lateG: 171, lateB: 123,
                poreR: 193, poreG: 157, poreB: 109)
        ];

        return _lightTileTextures;
    }

    public static IReadOnlyList<BitmapSource> GetDarkTileTextures()
    {
        if (_darkTileTextures is not null)
            return _darkTileTextures;

        _darkTileTextures =
        [
            CreateInlaidTileTexture(256, seed: 613, horizontalGrain: false,
                earlyR: 92, earlyG: 54, earlyB: 31,
                lateR: 83, lateG: 48, lateB: 27,
                poreR: 72, poreG: 40, poreB: 22),
            CreateInlaidTileTexture(256, seed: 743, horizontalGrain: false,
                earlyR: 89, earlyG: 52, earlyB: 30,
                lateR: 80, lateG: 46, lateB: 26,
                poreR: 69, poreG: 38, poreB: 21),
            CreateInlaidTileTexture(256, seed: 881, horizontalGrain: false,
                earlyR: 95, earlyG: 56, earlyB: 32,
                lateR: 86, lateG: 50, lateB: 28,
                poreR: 74, poreG: 42, poreB: 23),
            CreateInlaidTileTexture(256, seed: 997, horizontalGrain: false,
                earlyR: 91, earlyG: 53, earlyB: 30,
                lateR: 82, lateG: 47, lateB: 26,
                poreR: 70, poreG: 39, poreB: 21)
        ];

        return _darkTileTextures;
    }

    public static BitmapSource GetMarquetryFrameTopTexture()
    {
        return _marquetryFrameTopTexture ??= CreateMarquetryFrameTopTexture(1024);
    }

    public static BitmapSource GetFrameSideWoodTexture()
    {
        return _frameSideWoodTexture ??= CreateSideWalnutTexture(512, 128, seed: 1451);
    }

    public static BitmapSource GetManuscriptFloorTexture()
    {
        return _manuscriptFloorTexture ??= CreateManuscriptFloorTexture(1536);
    }

    private static BitmapSource CreateManuscriptFloorTexture(int size)
    {
        var bgBrush = new RadialGradientBrush
        {
            Center = new System.Windows.Point(0.5, 0.5),
            GradientOrigin = new System.Windows.Point(0.5, 0.5),
            RadiusX = 0.62,
            RadiusY = 0.62
        };
        bgBrush.GradientStops.Add(new GradientStop(Color.FromRgb(42, 34, 27), 0.0));
        bgBrush.GradientStops.Add(new GradientStop(Color.FromRgb(30, 24, 19), 0.58));
        bgBrush.GradientStops.Add(new GradientStop(Color.FromRgb(17, 13, 10), 1.0));
        bgBrush.Freeze();



        var inkBrush = new SolidColorBrush(Color.FromArgb(62, 164, 138, 92));
        inkBrush.Freeze();
        var inkPen = new Pen(inkBrush, 2.2);
        inkPen.Freeze();

        var faintInkBrush = new SolidColorBrush(Color.FromArgb(34, 148, 124, 84));
        faintInkBrush.Freeze();
        var faintInkPen = new Pen(faintInkBrush, 1.3);
        faintInkPen.Freeze();

        var crimsonTint = new SolidColorBrush(Color.FromArgb(24, 132, 46, 38));
        crimsonTint.Freeze();

        var sageTint = new SolidColorBrush(Color.FromArgb(20, 74, 96, 72));
        sageTint.Freeze();

        var goldTint = new SolidColorBrush(Color.FromArgb(32, 186, 152, 88));
        goldTint.Freeze();






        //var inkPen = new Pen(new SolidColorBrush(Color.FromArgb(62, 164, 138, 92)), 2.2) { Freeze = true };
        //var faintInkPen = new Pen(new SolidColorBrush(Color.FromArgb(34, 148, 124, 84)), 1.3) { Freeze = true };
        //var crimsonTint = new SolidColorBrush(Color.FromArgb(24, 132, 46, 38)) { Freeze = true };
        //var sageTint = new SolidColorBrush(Color.FromArgb(20, 74, 96, 72)) { Freeze = true };
        //var goldTint = new SolidColorBrush(Color.FromArgb(32, 186, 152, 88)) { Freeze = true };

        var dv = new DrawingVisual();
        using (DrawingContext dc = dv.RenderOpen())
        {
            dc.DrawRectangle(bgBrush, null, new System.Windows.Rect(0, 0, size, size));

            // Subtelna, nieregularna pergaminowa siatka (inspirowana kartami iluminowanymi)
            double step = size / 24.0;
            for (int i = 1; i < 24; i++)
            {
                double p = i * step;
                dc.DrawLine(faintInkPen, new System.Windows.Point(p, 0), new System.Windows.Point(p, size));
                dc.DrawLine(faintInkPen, new System.Windows.Point(0, p), new System.Windows.Point(size, p));
            }

            // Podwójna bordiura rękopisu wokół pola stołu
            double outer = size * 0.075;
            double inner = size * 0.105;
            dc.DrawRectangle(null, inkPen, new System.Windows.Rect(outer, outer, size - outer * 2, size - outer * 2));
            dc.DrawRectangle(null, faintInkPen, new System.Windows.Rect(inner, inner, size - inner * 2, size - inner * 2));

            // Ornament wici roślinnej (akant / winorośl) wzdłuż 4 boków
            double bandMid = (outer + inner) * 0.5;
            int lobes = 18;
            double span = (size - inner * 2) / lobes;

            for (int i = 0; i < lobes; i++)
            {
                double x0 = inner + i * span;
                double cx = x0 + span * 0.5;

                // Górna i dolna wić
                DrawScrollArc(dc, inkPen, x0, bandMid, cx, bandMid - 22, x0 + span, bandMid);
                DrawScrollArc(dc, inkPen, x0, size - bandMid, cx, size - bandMid + 22, x0 + span, size - bandMid);
                dc.DrawEllipse(i % 2 == 0 ? crimsonTint : sageTint, faintInkPen, new System.Windows.Point(cx, bandMid), 8, 5);
                dc.DrawEllipse(i % 2 == 0 ? sageTint : crimsonTint, faintInkPen, new System.Windows.Point(cx, size - bandMid), 8, 5);

                // Lewa i prawa wić
                double y0 = inner + i * span;
                double cy = y0 + span * 0.5;
                DrawScrollArc(dc, inkPen, bandMid, y0, bandMid - 22, cy, bandMid, y0 + span);
                DrawScrollArc(dc, inkPen, size - bandMid, y0, size - bandMid + 22, cy, size - bandMid, y0 + span);
                dc.DrawEllipse(i % 2 == 0 ? sageTint : crimsonTint, faintInkPen, new System.Windows.Point(bandMid, cy), 5, 8);
                dc.DrawEllipse(i % 2 == 0 ? crimsonTint : sageTint, faintInkPen, new System.Windows.Point(size - bandMid, cy), 5, 8);
            }

            // 4 gotyckie rozety w narożnikach ryciny
            System.Windows.Point[] corners =
            [
                new(outer, outer),
                new(size - outer, outer),
                new(size - outer, size - outer),
                new(outer, size - outer)
            ];
            foreach (var c in corners)
                DrawGothicRosette(dc, inkPen, faintInkPen, goldTint, c, radius: 68);

            // Stonowane tarcze heraldyczne po bokach (poza samym blatem szachownicy)
            DrawHeraldicShield(dc, inkPen, faintInkPen, crimsonTint, new System.Windows.Point(size * 0.165, size * 0.50), 54);
            DrawHeraldicShield(dc, inkPen, faintInkPen, goldTint, new System.Windows.Point(size * 0.835, size * 0.50), 54);
            DrawHeraldicShield(dc, inkPen, faintInkPen, sageTint, new System.Windows.Point(size * 0.50, size * 0.165), 48);
            DrawHeraldicShield(dc, inkPen, faintInkPen, crimsonTint, new System.Windows.Point(size * 0.50, size * 0.835), 48);
        }

        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private static void DrawScrollArc(
        DrawingContext dc,
        Pen pen,
        double x0, double y0,
        double cx, double cy,
        double x1, double y1)
    {
        var geom = new PathGeometry();
        var fig = new PathFigure { StartPoint = new System.Windows.Point(x0, y0), IsClosed = false };
        fig.Segments.Add(new QuadraticBezierSegment(new System.Windows.Point(cx, cy), new System.Windows.Point(x1, y1), true));
        geom.Figures.Add(fig);
        dc.DrawGeometry(null, pen, geom);
    }

    private static void DrawGothicRosette(
        DrawingContext dc,
        Pen pen,
        Pen faintPen,
        Brush fill,
        System.Windows.Point center,
        double radius)
    {
        dc.DrawEllipse(fill, pen, center, radius, radius);
        dc.DrawEllipse(null, faintPen, center, radius * 0.62, radius * 0.62);

        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4.0;
            var tip = new System.Windows.Point(center.X + Math.Cos(a) * radius * 0.88, center.Y + Math.Sin(a) * radius * 0.88);
            dc.DrawLine(faintPen, center, tip);
        }
    }

    private static void DrawHeraldicShield(
        DrawingContext dc,
        Pen pen,
        Pen faintPen,
        Brush fill,
        System.Windows.Point center,
        double size)
    {
        double hw = size * 0.72;
        double hh = size;
        var geom = new PathGeometry();
        var fig = new PathFigure
        {
            StartPoint = new System.Windows.Point(center.X - hw, center.Y - hh * 0.75),
            IsClosed = true
        };
        fig.Segments.Add(new LineSegment(new System.Windows.Point(center.X + hw, center.Y - hh * 0.75), true));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(center.X + hw, center.Y + hh * 0.1), true));
        fig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(center.X + hw * 0.45, center.Y + hh * 0.88),
            new System.Windows.Point(center.X, center.Y + hh), true));
        fig.Segments.Add(new QuadraticBezierSegment(
            new System.Windows.Point(center.X - hw * 0.45, center.Y + hh * 0.88),
            new System.Windows.Point(center.X - hw, center.Y + hh * 0.1), true));
        geom.Figures.Add(fig);

        dc.DrawGeometry(fill, pen, geom);
        dc.DrawLine(faintPen, new System.Windows.Point(center.X, center.Y - hh * 0.72), new System.Windows.Point(center.X, center.Y + hh * 0.94));
        dc.DrawLine(faintPen, new System.Windows.Point(center.X - hw * 0.95, center.Y - hh * 0.15), new System.Windows.Point(center.X + hw * 0.95, center.Y - hh * 0.15));
    }

    private static BitmapSource CreateInlaidTileTexture(
        int size,
        int seed,
        bool horizontalGrain,
        double earlyR, double earlyG, double earlyB,
        double lateR, double lateG, double lateB,
        double poreR, double poreG, double poreB)
    {
        byte[] pixels = new byte[size * size * 4];
        double invSize = 1.0 / size;

        for (int py = 0; py < size; py++)
        {
            double ny = (py + 0.5) * invSize;
            double edgeY = Math.Min(ny, 1.0 - ny);

            for (int px = 0; px < size; px++)
            {
                double nx = (px + 0.5) * invSize;
                double edgeX = Math.Min(nx, 1.0 - nx);
                double edgeDist = Math.Min(edgeX, edgeY) * size;

                double u = horizontalGrain ? nx : ny;
                double v = horizontalGrain ? ny : nx;

                double warp = Fbm(u * 1.4, v * 1.6, seed) * 0.45;
                double wave = Math.Sin(u * Math.PI * 1.2 + seed * 0.3) * 0.14;
                double ringPos = v * 5.2 + warp + wave;
                double frac = ringPos - Math.Floor(ringPos);

                double ring = frac < 0.65
                    ? Smoothstep(0.0, 0.65, frac)
                    : 1.0 - Smoothstep(0.65, 1.0, frac);

                double broadTone = Fbm(u * 1.2, v * 1.4, seed + 37) * 0.04 - 0.02;
                double fineFiber = ValueNoise(u * 5.0, v * 48.0, seed + 91);
                double poreMask = fineFiber > 0.84 ? (fineFiber - 0.84) * 0.55 : 0.0;

                double r = Lerp(earlyR, lateR, ring) + broadTone * 16.0;
                double g = Lerp(earlyG, lateG, ring) + broadTone * 12.0;
                double b = Lerp(earlyB, lateB, ring) + broadTone * 9.0;

                if (poreMask > 0.0)
                {
                    double p = Math.Min(poreMask, 0.08);
                    r = Lerp(r, poreR, p);
                    g = Lerp(g, poreG, p);
                    b = Lerp(b, poreB, p);
                }

                double shade = 1.0;
                if (edgeDist < 1.8)
                {
                    shade = 0.78 + 0.22 * (edgeDist / 1.8);
                }
                else if (edgeDist < 5.0)
                {
                    double bevel = (edgeDist - 1.8) / 3.2;
                    shade = 0.98 + 0.02 * bevel;
                }

                double dx = nx - 0.5;
                double dy = ny - 0.5;
                double vignette = 1.0 - (dx * dx + dy * dy) * 0.05;
                double mul = shade * vignette;

                int idx = (py * size + px) * 4;
                pixels[idx] = ClampByte(b * mul);
                pixels[idx + 1] = ClampByte(g * mul);
                pixels[idx + 2] = ClampByte(r * mul);
                pixels[idx + 3] = 255;
            }
        }

        return CreateFrozenBitmap(size, size, pixels);
    }

    private static BitmapSource CreateMarquetryFrameTopTexture(int size)
    {
        byte[] pixels = new byte[size * size * 4];
        double invSize = 1.0 / size;

        for (int py = 0; py < size; py++)
        {
            double wz = ((py + 0.5) * invSize * 2.0 - 1.0) * BoardHalfExtent;
            double az = Math.Abs(wz);

            for (int px = 0; px < size; px++)
            {
                double wx = ((px + 0.5) * invSize * 2.0 - 1.0) * BoardHalfExtent;
                double ax = Math.Abs(wx);
                double d = Math.Max(ax, az);

                int idx = (py * size + px) * 4;

                if (d < 3.96)
                {
                    pixels[idx] = 16;
                    pixels[idx + 1] = 26;
                    pixels[idx + 2] = 44;
                    pixels[idx + 3] = 255;
                    continue;
                }

                bool isVerticalRail = ax > az;
                double along = isVerticalRail ? wz : wx;
                double acrossRail = isVerticalRail ? wx : wz;
                double miterDist = Math.Abs(ax - az);

                double r, g, b;

                if (d < 4.042)
                {
                    SampleEbony(along, d, out r, out g, out b);
                }
                else if (d < 4.082)
                {
                    SampleInlayMaple(along * 1.4, d * 4.0, 201, out r, out g, out b);
                }
                else if (d < 4.212)
                {
                    SampleIntarsiaBand(along, (d - 4.082) / 0.130, miterDist, out r, out g, out b);
                }
                else if (d < 4.248)
                {
                    SampleInlayMaple(along * 1.4, d * 4.0, 241, out r, out g, out b);
                }
                else if (d < 4.282)
                {
                    SampleEbony(along, d, out r, out g, out b);
                }
                else if (d < 4.668)
                {
                    SampleWalnutRail(along, acrossRail, isVerticalRail ? 311 : 419, out r, out g, out b);

                    if (ax > 4.285 && az > 4.285)
                    {
                        double rx = ax - 4.475;
                        double rz = az - 4.475;
                        double rad = Math.Sqrt(rx * rx + rz * rz);
                        if (rad < 0.155)
                            ApplyCornerRosette(rx, rz, rad, ref r, ref g, ref b);
                    }
                    else if (miterDist < 0.015)
                    {
                        double m = 0.84 + 0.16 * (miterDist / 0.015);
                        r *= m;
                        g *= m;
                        b *= m;
                    }
                }
                else if (d < 4.696)
                {
                    SampleInlayMaple(along * 1.2, d * 3.0, 521, out r, out g, out b);
                    r *= 0.94;
                    g *= 0.90;
                    b *= 0.78;
                }
                else
                {
                    SampleWalnutRail(along, acrossRail, 607, out r, out g, out b);
                    double bevelT = Math.Clamp((d - 4.696) / (BoardHalfExtent - 4.696), 0.0, 1.0);
                    double dark = 0.80 - 0.30 * bevelT;
                    r *= dark;
                    g *= dark;
                    b *= dark;
                }

                double seamShade = 1.0;
                if (Math.Abs(d - 4.042) < 0.008 || Math.Abs(d - 4.082) < 0.007 ||
                    Math.Abs(d - 4.212) < 0.007 || Math.Abs(d - 4.248) < 0.007 ||
                    Math.Abs(d - 4.282) < 0.008 || Math.Abs(d - 4.668) < 0.008)
                {
                    seamShade = 0.85;
                }

                pixels[idx] = ClampByte(b * seamShade);
                pixels[idx + 1] = ClampByte(g * seamShade);
                pixels[idx + 2] = ClampByte(r * seamShade);
                pixels[idx + 3] = 255;
            }
        }

        return CreateFrozenBitmap(size, size, pixels);
    }

    private static BitmapSource CreateSideWalnutTexture(int width, int height, int seed)
    {
        byte[] pixels = new byte[width * height * 4];

        for (int py = 0; py < height; py++)
        {
            double ny = (py + 0.5) / height;
            double verticalShade = 1.03 - ny * 0.32;

            for (int px = 0; px < width; px++)
            {
                double nx = (px + 0.5) / width;
                SampleWalnutRail(nx * 6.0, ny * 1.1, seed, out double r, out double g, out double b);

                int idx = (py * width + px) * 4;
                pixels[idx] = ClampByte(b * verticalShade * 0.84);
                pixels[idx + 1] = ClampByte(g * verticalShade * 0.84);
                pixels[idx + 2] = ClampByte(r * verticalShade * 0.84);
                pixels[idx + 3] = 255;
            }
        }

        return CreateFrozenBitmap(width, height, pixels);
    }

    private static void SampleIntarsiaBand(double along, double across, double miterDist, out double r, out double g, out double b)
    {
        if (miterDist < 0.011)
        {
            SampleEbony(along, across, out r, out g, out b);
            return;
        }

        const double period = 0.25;
        double scaled = along / period;
        int cellIdx = (int)Math.Floor(scaled);
        double t = scaled - cellIdx;

        double manhattan = Math.Abs(t - 0.5) * 2.0 + Math.Abs(across - 0.5) * 2.0;

        if (manhattan < 0.84)
        {
            SampleInlayMaple(along * 2.2, across * 2.2, 701 + (cellIdx & 7) * 13, out r, out g, out b);
            double inner = 1.01 - manhattan * 0.08;
            r *= inner;
            g *= inner;
            b *= inner;
        }
        else if (manhattan < 0.98)
        {
            SampleEbony(along, across, out r, out g, out b);
        }
        else
        {
            SampleMahogany(along * 2.4, across * 2.4, 809 + (cellIdx & 7) * 17, out r, out g, out b);
        }
    }

    private static void ApplyCornerRosette(double rx, double rz, double rad, ref double r, ref double g, ref double b)
    {
        if (rad > 0.142)
        {
            SampleEbony(rx * 8.0, rz * 8.0, out r, out g, out b);
            return;
        }

        if (rad > 0.128)
        {
            SampleInlayMaple(rx * 8.0, rz * 8.0, 911, out r, out g, out b);
            return;
        }

        if (rad > 0.118)
        {
            SampleEbony(rx * 8.0, rz * 8.0, out r, out g, out b);
            return;
        }

        double ang = Math.Atan2(rz, rx);
        if (ang < 0) ang += Math.PI * 2.0;

        double sectorSize = Math.PI * 0.25;
        int sector = (int)(ang / sectorSize) % 8;
        double localAng = (ang - sector * sectorSize) / sectorSize;

        double distFromAxis = Math.Min(localAng, 1.0 - localAng) * 2.0;
        double maxRadius = (sector % 2 == 0)
            ? Lerp(0.116, 0.036, distFromAxis)
            : Lerp(0.088, 0.032, distFromAxis);

        if (rad <= maxRadius)
        {
            bool lightHalf = localAng < 0.5;
            if (lightHalf)
                SampleInlayMaple(rx * 12.0, rz * 12.0, 947, out r, out g, out b);
            else
                SampleMahogany(rx * 12.0, rz * 12.0, 967, out r, out g, out b);
        }
        else
        {
            r = 46;
            g = 27;
            b = 16;
        }

        if (rad < 0.018)
        {
            r = 224;
            g = 186;
            b = 114;
        }
    }

    private static void SampleWalnutRail(double along, double across, int seed, out double r, out double g, out double b)
    {
        double warp = Fbm(along * 0.40, across * 1.5, seed) * 0.55;
        double ringPos = across * 4.5 + warp;
        double frac = ringPos - Math.Floor(ringPos);
        double ring = frac < 0.68
            ? Smoothstep(0.0, 0.68, frac)
            : 1.0 - Smoothstep(0.68, 1.0, frac);

        double tone = Fbm(along * 0.25, across * 0.7, seed + 53) * 0.06 - 0.03;

        r = Lerp(68.0, 59.0, ring) + tone * 12.0;
        g = Lerp(40.0, 34.0, ring) + tone * 8.0;
        b = Lerp(23.0, 19.0, ring) + tone * 6.0;
    }

    private static void SampleInlayMaple(double u, double v, int seed, out double r, out double g, out double b)
    {
        double n = Fbm(u * 1.2, v * 3.5, seed);
        r = Lerp(220.0, 210.0, n);
        g = Lerp(185.0, 174.0, n);
        b = Lerp(128.0, 118.0, n);
    }

    private static void SampleMahogany(double u, double v, int seed, out double r, out double g, out double b)
    {
        double n = Fbm(u * 1.3, v * 3.6, seed);
        r = Lerp(108.0, 94.0, n);
        g = Lerp(47.0, 39.0, n);
        b = Lerp(26.0, 22.0, n);
    }

    private static void SampleEbony(double u, double v, out double r, out double g, out double b)
    {
        double n = ValueNoise(u * 3.0, v * 9.0, 1117);
        r = 33.0 + n * 4.0;
        g = 21.0 + n * 3.0;
        b = 14.0 + n * 2.0;
    }

    private static double Fbm(double x, double y, int seed)
    {
        double sum = 0.0;
        double amp = 0.55;
        double freq = 1.0;

        for (int i = 0; i < 3; i++)
        {
            sum += ValueNoise(x * freq, y * freq, seed + i * 79) * amp;
            freq *= 2.07;
            amp *= 0.48;
        }

        return sum;
    }

    private static double ValueNoise(double x, double y, int seed)
    {
        int x0 = (int)Math.Floor(x);
        int y0 = (int)Math.Floor(y);
        double tx = x - x0;
        double ty = y - y0;

        double sx = tx * tx * (3.0 - 2.0 * tx);
        double sy = ty * ty * (3.0 - 2.0 * ty);

        double n00 = Hash01(x0, y0, seed);
        double n10 = Hash01(x0 + 1, y0, seed);
        double n01 = Hash01(x0, y0 + 1, seed);
        double n11 = Hash01(x0 + 1, y0 + 1, seed);

        double nx0 = n00 + (n10 - n00) * sx;
        double nx1 = n01 + (n11 - n01) * sx;
        return nx0 + (nx1 - nx0) * sy;
    }

    private static double Hash01(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 1442695041u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0x00FFFFFFu) / 16777215.0;
        }
    }

    private static double Smoothstep(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static byte ClampByte(double value) => (byte)Math.Clamp((int)Math.Round(value), 0, 255);

    private static BitmapSource CreateFrozenBitmap(int width, int height, byte[] pixels)
    {
        var bmp = BitmapSource.Create(width, height, 96.0, 96.0, PixelFormats.Bgr32, null, pixels, width * 4);
        bmp.Freeze();
        return bmp;
    }
}