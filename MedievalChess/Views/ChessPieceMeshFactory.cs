using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using MedievalChess.Core.Models;

namespace MedievalChess.Views;

public static class ChessPieceMeshFactory
{
    private const int LatheSegments = 28;
    private static readonly Dictionary<PieceType, MeshGeometry3D> PieceMeshes = [];

    public static MeshGeometry3D GetPieceMesh(PieceType type)
    {
        if (PieceMeshes.TryGetValue(type, out var cached))
            return cached;

        MeshGeometry3D mesh = type switch
        {
            PieceType.Pawn => BuildPawnMesh(),
            PieceType.Rook => BuildRookMesh(),
            PieceType.Knight => BuildKnightMesh(),
            PieceType.Bishop => BuildBishopMesh(),
            PieceType.Queen => BuildQueenMesh(),
            PieceType.King => BuildKingMesh(),
            _ => BuildPawnMesh()
        };

        mesh.Freeze();
        PieceMeshes[type] = mesh;
        return mesh;
    }

    public static MeshGeometry3D CreateBox(double x0, double y0, double z0, double x1, double y1, double z1)
    {
        var mesh = new MeshGeometry3D();
        AddBox(mesh, x0, y0, z0, x1, y1, z1);
        mesh.Freeze();
        return mesh;
    }

    public static MeshGeometry3D CreateTexturedQuadXZ(double x0, double z0, double x1, double z1, double y)
    {
        var mesh = new MeshGeometry3D();
        mesh.Positions.Add(new Point3D(x0, y, z0));
        mesh.Positions.Add(new Point3D(x0, y, z1));
        mesh.Positions.Add(new Point3D(x1, y, z1));
        mesh.Positions.Add(new Point3D(x1, y, z0));

        mesh.TextureCoordinates.Add(new Point(0, 0));
        mesh.TextureCoordinates.Add(new Point(0, 1));
        mesh.TextureCoordinates.Add(new Point(1, 1));
        mesh.TextureCoordinates.Add(new Point(1, 0));

        mesh.TriangleIndices.Add(0);
        mesh.TriangleIndices.Add(1);
        mesh.TriangleIndices.Add(2);
        mesh.TriangleIndices.Add(0);
        mesh.TriangleIndices.Add(2);
        mesh.TriangleIndices.Add(3);

        mesh.Freeze();
        return mesh;
    }

    public static MeshGeometry3D CreateFlatDisc(double radius, double y, int segments = 28)
    {
        var mesh = new MeshGeometry3D();
        mesh.Positions.Add(new Point3D(0, y, 0));

        for (int s = 0; s < segments; s++)
        {
            double a = 2.0 * Math.PI * s / segments;
            mesh.Positions.Add(new Point3D(radius * Math.Cos(a), y, radius * Math.Sin(a)));
        }

        for (int s = 0; s < segments; s++)
        {
            int cur = 1 + s;
            int next = 1 + (s + 1) % segments;
            mesh.TriangleIndices.Add(0);
            mesh.TriangleIndices.Add(next);
            mesh.TriangleIndices.Add(cur);
        }

        mesh.Freeze();
        return mesh;
    }

    public static MeshGeometry3D CreateFlatRing(double innerRadius, double outerRadius, double y, int segments = 32)
    {
        var mesh = new MeshGeometry3D();
        for (int s = 0; s < segments; s++)
        {
            double a0 = 2.0 * Math.PI * s / segments;
            double a1 = 2.0 * Math.PI * (s + 1) / segments;

            var i0 = new Point3D(innerRadius * Math.Cos(a0), y, innerRadius * Math.Sin(a0));
            var i1 = new Point3D(innerRadius * Math.Cos(a1), y, innerRadius * Math.Sin(a1));
            var o1 = new Point3D(outerRadius * Math.Cos(a1), y, outerRadius * Math.Sin(a1));
            var o0 = new Point3D(outerRadius * Math.Cos(a0), y, outerRadius * Math.Sin(a0));

            AddQuad(mesh, i0, i1, o1, o0);
        }

        mesh.Freeze();
        return mesh;
    }

    public static MeshGeometry3D CreateSquareFrame(double outerHalf, double innerHalf, double y)
    {
        var mesh = new MeshGeometry3D();
        // Górna, dolna, lewa i prawa krawędź ramki pola
        AddQuad(mesh, new Point3D(-outerHalf, y, -outerHalf), new Point3D(-outerHalf, y, -innerHalf), new Point3D(outerHalf, y, -innerHalf), new Point3D(outerHalf, y, -outerHalf));
        AddQuad(mesh, new Point3D(-outerHalf, y, innerHalf), new Point3D(-outerHalf, y, outerHalf), new Point3D(outerHalf, y, outerHalf), new Point3D(outerHalf, y, innerHalf));
        AddQuad(mesh, new Point3D(-outerHalf, y, -innerHalf), new Point3D(-outerHalf, y, innerHalf), new Point3D(-innerHalf, y, innerHalf), new Point3D(-innerHalf, y, -innerHalf));
        AddQuad(mesh, new Point3D(innerHalf, y, -innerHalf), new Point3D(innerHalf, y, innerHalf), new Point3D(outerHalf, y, innerHalf), new Point3D(outerHalf, y, -innerHalf));
        mesh.Freeze();
        return mesh;
    }

    public static MeshGeometry3D CreateFlatArrow(
        double x1, double z1,
        double x2, double z2,
        double y,
        double shaftHalfWidth,
        double headHalfWidth,
        double headLength)
    {
        var mesh = new MeshGeometry3D();
        double dx = x2 - x1;
        double dz = z2 - z1;
        double len = Math.Sqrt(dx * dx + dz * dz);
        if (len < 0.05)
        {
            mesh.Freeze();
            return mesh;
        }

        double ux = dx / len;
        double uz = dz / len;
        double px = -uz;
        double pz = ux;

        double startX = x1 + ux * 0.16;
        double startZ = z1 + uz * 0.16;
        double tipX = x2 - ux * 0.08;
        double tipZ = z2 - uz * 0.08;

        double usableHead = Math.Min(headLength, Math.Max(0.18, len * 0.42));
        double shaftEndX = tipX - ux * (usableHead * 0.85);
        double shaftEndZ = tipZ - uz * (usableHead * 0.85);

        // Trzon strzałki
        var pSL = new Point3D(startX - px * shaftHalfWidth, y, startZ - pz * shaftHalfWidth);
        var pSR = new Point3D(startX + px * shaftHalfWidth, y, startZ + pz * shaftHalfWidth);
        var pER = new Point3D(shaftEndX + px * shaftHalfWidth, y, shaftEndZ + pz * shaftHalfWidth);
        var pEL = new Point3D(shaftEndX - px * shaftHalfWidth, y, shaftEndZ - pz * shaftHalfWidth);
        AddQuad(mesh, pSL, pSR, pER, pEL);

        // Grot strzałki
        int baseIdx = mesh.Positions.Count;
        mesh.Positions.Add(new Point3D(shaftEndX - px * headHalfWidth, y, shaftEndZ - pz * headHalfWidth));
        mesh.Positions.Add(new Point3D(shaftEndX + px * headHalfWidth, y, shaftEndZ + pz * headHalfWidth));
        mesh.Positions.Add(new Point3D(tipX, y, tipZ));
        mesh.TriangleIndices.Add(baseIdx);
        mesh.TriangleIndices.Add(baseIdx + 1);
        mesh.TriangleIndices.Add(baseIdx + 2);

        mesh.Freeze();
        return mesh;
    }

    private static MeshGeometry3D BuildPawnMesh()
    {
        var mesh = new MeshGeometry3D();
        AddLathe(mesh,
        [
            (0.32, 0.00), (0.33, 0.05), (0.30, 0.11), (0.26, 0.15),
            (0.24, 0.20), (0.18, 0.28), (0.13, 0.44), (0.11, 0.60),
            (0.18, 0.65), (0.19, 0.69), (0.13, 0.72),
            (0.17, 0.78), (0.20, 0.86), (0.19, 0.94), (0.14, 1.01), (0.06, 1.05), (0.001, 1.06)
        ]);
        return mesh;
    }

    private static MeshGeometry3D BuildRookMesh()
    {
        var mesh = new MeshGeometry3D();
        AddLathe(mesh,
        [
            (0.36, 0.00), (0.37, 0.06), (0.34, 0.12), (0.29, 0.17),
            (0.27, 0.22), (0.22, 0.30), (0.19, 0.56), (0.18, 0.82),
            (0.23, 0.90), (0.28, 0.96), (0.28, 1.08),
            (0.18, 1.08), (0.18, 1.00), (0.001, 1.00)
        ]);

        // 6 średniowiecznych blanków wokół korony wieży
        const int merlonCount = 6;
        const double innerR = 0.185;
        const double outerR = 0.285;
        const double yBottom = 1.07;
        const double yTop = 1.24;
        double spanAngle = Math.PI * 2.0 / merlonCount * 0.52;

        for (int i = 0; i < merlonCount; i++)
        {
            double centerAngle = Math.PI * 2.0 * i / merlonCount;
            AddArcBlock(mesh, innerR, outerR, yBottom, yTop, centerAngle - spanAngle / 2.0, centerAngle + spanAngle / 2.0);
        }

        return mesh;
    }

    private static MeshGeometry3D BuildBishopMesh()
    {
        var mesh = new MeshGeometry3D();
        AddLathe(mesh,
        [
            (0.35, 0.00), (0.36, 0.06), (0.33, 0.12), (0.27, 0.18),
            (0.24, 0.24), (0.17, 0.40), (0.14, 0.64), (0.13, 0.82),
            (0.21, 0.87), (0.22, 0.91), (0.14, 0.95),
            (0.20, 1.05), (0.23, 1.16), (0.21, 1.27), (0.14, 1.37), (0.05, 1.43),
            (0.08, 1.47), (0.07, 1.52), (0.001, 1.55)
        ]);
        return mesh;
    }

    private static MeshGeometry3D BuildQueenMesh()
    {
        var mesh = new MeshGeometry3D();
        AddLathe(mesh,
        [
            (0.38, 0.00), (0.39, 0.07), (0.35, 0.14), (0.30, 0.20),
            (0.27, 0.27), (0.20, 0.48), (0.16, 0.78), (0.15, 1.04),
            (0.24, 1.10), (0.25, 1.15), (0.17, 1.20),
            (0.23, 1.34), (0.29, 1.48), (0.24, 1.50), (0.17, 1.44),
            (0.14, 1.56), (0.09, 1.64), (0.09, 1.71), (0.04, 1.75), (0.001, 1.76)
        ]);

        // 8 perełek/zębów na koronie hetmana
        const int points = 8;
        for (int i = 0; i < points; i++)
        {
            double a = 2.0 * Math.PI * i / points;
            double cx = 0.26 * Math.Cos(a);
            double cz = 0.26 * Math.Sin(a);
            AddOctaSpire(mesh, cx, 1.47, cz, 0.042, 0.13);
        }

        return mesh;
    }

    private static MeshGeometry3D BuildKingMesh()
    {
        var mesh = new MeshGeometry3D();
        AddLathe(mesh,
        [
            (0.39, 0.00), (0.40, 0.07), (0.36, 0.15), (0.31, 0.22),
            (0.28, 0.30), (0.21, 0.54), (0.17, 0.88), (0.16, 1.16),
            (0.26, 1.22), (0.27, 1.27), (0.18, 1.32),
            (0.24, 1.46), (0.28, 1.60), (0.22, 1.66), (0.11, 1.70), (0.001, 1.71)
        ]);

        // Średniowieczny krzyż królewski na szczycie
        AddBox(mesh, -0.045, 1.68, -0.045, 0.045, 1.98, 0.045);
        AddBox(mesh, -0.135, 1.82, -0.042, 0.135, 1.90, 0.042);

        return mesh;
    }

    private static MeshGeometry3D BuildKnightMesh()
    {
        var mesh = new MeshGeometry3D();

        // Toczona podstawa skoczka
        AddLathe(mesh,
        [
            (0.36, 0.00), (0.37, 0.06), (0.34, 0.13), (0.28, 0.19),
            (0.26, 0.25), (0.23, 0.33), (0.20, 0.39), (0.001, 0.40)
        ]);

        // Rzeźbiona 3D szyja i głowa konia (skierowana w stronę -Z, czyli ku przeciwnikowi)
        (double cy, double cz, double rx, double ru)[] spine =
        [
            (0.36,  0.02, 0.21, 0.24),
            (0.54,  0.06, 0.19, 0.24),
            (0.74,  0.10, 0.17, 0.23),
            (0.95,  0.11, 0.16, 0.21),
            (1.13,  0.05, 0.15, 0.19),
            (1.17, -0.07, 0.14, 0.16),
            (1.07, -0.21, 0.11, 0.13),
            (0.95, -0.33, 0.085, 0.10),
            (0.89, -0.38, 0.055, 0.065)
        ];

        AddLoftedTube(mesh, spine, ringSegments: 16);

        // Grzywa wzdłuż grzbietu szyi (+Z)
        for (int i = 0; i < 5; i++)
        {
            double t = i / 4.0;
            double y = 0.48 + t * 0.62;
            double z = 0.22 + Math.Sin(t * Math.PI) * 0.09;
            AddBox(mesh, -0.042, y - 0.06, z - 0.04, 0.042, y + 0.07, z + 0.06);
        }

        // Dwa spiczaste uszy 3D
        AddPyramidEar(mesh, -0.085, 1.15, 0.04, 0.055, 0.22, -0.02);
        AddPyramidEar(mesh, 0.085, 1.15, 0.04, 0.055, 0.22, -0.02);

        return mesh;
    }

    private static void AddLathe(MeshGeometry3D mesh, (double Radius, double Y)[] profile)
    {
        int baseVertex = mesh.Positions.Count;
        int rings = profile.Length;

        for (int i = 0; i < rings; i++)
        {
            double r = profile[i].Radius;
            double y = profile[i].Y;
            for (int s = 0; s < LatheSegments; s++)
            {
                double a = 2.0 * Math.PI * s / LatheSegments;
                mesh.Positions.Add(new Point3D(r * Math.Cos(a), y, r * Math.Sin(a)));
            }
        }

        for (int i = 0; i < rings - 1; i++)
        {
            int row0 = baseVertex + i * LatheSegments;
            int row1 = baseVertex + (i + 1) * LatheSegments;

            for (int s = 0; s < LatheSegments; s++)
            {
                int next = (s + 1) % LatheSegments;
                int p00 = row0 + s;
                int p01 = row0 + next;
                int p10 = row1 + s;
                int p11 = row1 + next;

                // Orientacja CCW na zewnątrz bryły
                mesh.TriangleIndices.Add(p00);
                mesh.TriangleIndices.Add(p10);
                mesh.TriangleIndices.Add(p01);

                mesh.TriangleIndices.Add(p10);
                mesh.TriangleIndices.Add(p11);
                mesh.TriangleIndices.Add(p01);
            }
        }
    }

    private static void AddLoftedTube(MeshGeometry3D mesh, (double Y, double Z, double Rx, double Ru)[] sections, int ringSegments)
    {
        int baseVertex = mesh.Positions.Count;
        int count = sections.Length;

        for (int k = 0; k < count; k++)
        {
            double ty, tz;
            if (k == 0)
            {
                ty = sections[1].Y - sections[0].Y;
                tz = sections[1].Z - sections[0].Z;
            }
            else if (k == count - 1)
            {
                ty = sections[k].Y - sections[k - 1].Y;
                tz = sections[k].Z - sections[k - 1].Z;
            }
            else
            {
                ty = sections[k + 1].Y - sections[k - 1].Y;
                tz = sections[k + 1].Z - sections[k - 1].Z;
            }

            double tLen = Math.Sqrt(ty * ty + tz * tz);
            if (tLen < 1e-6) { ty = 1; tz = 0; }
            else { ty /= tLen; tz /= tLen; }

            // U = T × R (gdzie R = (1, 0, 0)) => (0, tz, -ty)
            double uy = tz;
            double uz = -ty;

            double cy = sections[k].Y;
            double cz = sections[k].Z;
            double rx = sections[k].Rx;
            double ru = sections[k].Ru;

            for (int s = 0; s < ringSegments; s++)
            {
                double a = 2.0 * Math.PI * s / ringSegments;
                double ca = Math.Cos(a);
                double sa = Math.Sin(a);

                mesh.Positions.Add(new Point3D(
                    rx * ca,
                    cy + ru * sa * uy,
                    cz + ru * sa * uz));
            }
        }

        for (int k = 0; k < count - 1; k++)
        {
            int r0 = baseVertex + k * ringSegments;
            int r1 = baseVertex + (k + 1) * ringSegments;

            for (int s = 0; s < ringSegments; s++)
            {
                int next = (s + 1) % ringSegments;
                int p00 = r0 + s;
                int p01 = r0 + next;
                int p10 = r1 + s;
                int p11 = r1 + next;

                // Orientacja U × T = +R na zewnątrz bryły
                mesh.TriangleIndices.Add(p00);
                mesh.TriangleIndices.Add(p01);
                mesh.TriangleIndices.Add(p10);

                mesh.TriangleIndices.Add(p01);
                mesh.TriangleIndices.Add(p11);
                mesh.TriangleIndices.Add(p10);
            }
        }

        // Zamknięcie pyska na końcu rzeźby
        int tipCenterIdx = mesh.Positions.Count;
        var last = sections[^1];
        mesh.Positions.Add(new Point3D(0, last.Y - 0.02, last.Z - 0.02));
        int lastRingStart = baseVertex + (count - 1) * ringSegments;

        for (int s = 0; s < ringSegments; s++)
        {
            int cur = lastRingStart + s;
            int next = lastRingStart + (s + 1) % ringSegments;
            mesh.TriangleIndices.Add(tipCenterIdx);
            mesh.TriangleIndices.Add(next);
            mesh.TriangleIndices.Add(cur);
        }
    }

    private static void AddPyramidEar(MeshGeometry3D mesh, double cx, double baseY, double cz, double halfBase, double height, double tipZOffset)
    {
        var b0 = new Point3D(cx - halfBase, baseY, cz - halfBase);
        var b1 = new Point3D(cx + halfBase, baseY, cz - halfBase);
        var b2 = new Point3D(cx + halfBase, baseY, cz + halfBase);
        var b3 = new Point3D(cx - halfBase, baseY, cz + halfBase);
        var tip = new Point3D(cx, baseY + height, cz + tipZOffset);

        AddTriangle(mesh, b0, tip, b1);
        AddTriangle(mesh, b1, tip, b2);
        AddTriangle(mesh, b2, tip, b3);
        AddTriangle(mesh, b3, tip, b0);
    }

    private static void AddOctaSpire(MeshGeometry3D mesh, double cx, double baseY, double cz, double r, double h)
    {
        var p0 = new Point3D(cx - r, baseY, cz - r);
        var p1 = new Point3D(cx + r, baseY, cz - r);
        var p2 = new Point3D(cx + r, baseY, cz + r);
        var p3 = new Point3D(cx - r, baseY, cz + r);
        var tip = new Point3D(cx, baseY + h, cz);

        AddTriangle(mesh, p0, tip, p1);
        AddTriangle(mesh, p1, tip, p2);
        AddTriangle(mesh, p2, tip, p3);
        AddTriangle(mesh, p3, tip, p0);
    }

    private static void AddArcBlock(MeshGeometry3D mesh, double innerR, double outerR, double y0, double y1, double a0, double a1)
    {
        var i0b = new Point3D(innerR * Math.Cos(a0), y0, innerR * Math.Sin(a0));
        var i1b = new Point3D(innerR * Math.Cos(a1), y0, innerR * Math.Sin(a1));
        var o1b = new Point3D(outerR * Math.Cos(a1), y0, outerR * Math.Sin(a1));
        var o0b = new Point3D(outerR * Math.Cos(a0), y0, outerR * Math.Sin(a0));

        var i0t = new Point3D(innerR * Math.Cos(a0), y1, innerR * Math.Sin(a0));
        var i1t = new Point3D(innerR * Math.Cos(a1), y1, innerR * Math.Sin(a1));
        var o1t = new Point3D(outerR * Math.Cos(a1), y1, outerR * Math.Sin(a1));
        var o0t = new Point3D(outerR * Math.Cos(a0), y1, outerR * Math.Sin(a0));

        // Góra
        AddQuad(mesh, i0t, i1t, o1t, o0t);
        // Zewnętrzna ścianka
        AddQuad(mesh, o0b, o0t, o1t, o1b);
        // Wewnętrzna ścianka
        AddQuad(mesh, i1b, i1t, i0t, i0b);
        // Boczne ścianki
        AddQuad(mesh, i0b, i0t, o0t, o0b);
        AddQuad(mesh, o1b, o1t, i1t, i1b);
    }

    private static void AddBox(MeshGeometry3D mesh, double x0, double y0, double z0, double x1, double y1, double z1)
    {
        // Przód (+Z)
        AddQuad(mesh, new Point3D(x0, y0, z1), new Point3D(x1, y0, z1), new Point3D(x1, y1, z1), new Point3D(x0, y1, z1));
        // Tył (-Z)
        AddQuad(mesh, new Point3D(x1, y0, z0), new Point3D(x0, y0, z0), new Point3D(x0, y1, z0), new Point3D(x1, y1, z0));
        // Góra (+Y)
        AddQuad(mesh, new Point3D(x0, y1, z1), new Point3D(x1, y1, z1), new Point3D(x1, y1, z0), new Point3D(x0, y1, z0));
        // Dół (-Y)
        AddQuad(mesh, new Point3D(x0, y0, z0), new Point3D(x1, y0, z0), new Point3D(x1, y0, z1), new Point3D(x0, y0, z1));
        // Prawo (+X)
        AddQuad(mesh, new Point3D(x1, y0, z1), new Point3D(x1, y0, z0), new Point3D(x1, y1, z0), new Point3D(x1, y1, z1));
        // Lewo (-X)
        AddQuad(mesh, new Point3D(x0, y0, z0), new Point3D(x0, y0, z1), new Point3D(x0, y1, z1), new Point3D(x0, y1, z0));
    }

    private static void AddQuad(MeshGeometry3D mesh, Point3D p0, Point3D p1, Point3D p2, Point3D p3)
    {
        int b = mesh.Positions.Count;
        mesh.Positions.Add(p0);
        mesh.Positions.Add(p1);
        mesh.Positions.Add(p2);
        mesh.Positions.Add(p3);

        mesh.TextureCoordinates.Add(new Point(0, 1));
        mesh.TextureCoordinates.Add(new Point(1, 1));
        mesh.TextureCoordinates.Add(new Point(1, 0));
        mesh.TextureCoordinates.Add(new Point(0, 0));

        mesh.TriangleIndices.Add(b);
        mesh.TriangleIndices.Add(b + 1);
        mesh.TriangleIndices.Add(b + 2);
        mesh.TriangleIndices.Add(b);
        mesh.TriangleIndices.Add(b + 2);
        mesh.TriangleIndices.Add(b + 3);
    }

    private static void AddTriangle(MeshGeometry3D mesh, Point3D p0, Point3D p1, Point3D p2)
    {
        int b = mesh.Positions.Count;
        mesh.Positions.Add(p0);
        mesh.Positions.Add(p1);
        mesh.Positions.Add(p2);

        mesh.TriangleIndices.Add(b);
        mesh.TriangleIndices.Add(b + 1);
        mesh.TriangleIndices.Add(b + 2);
    }
}