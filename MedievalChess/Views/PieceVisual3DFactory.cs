using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using MedievalChess.Core.Models;
using MedievalChess.Views.Styles;

namespace MedievalChess.Views;

internal sealed class PieceVisual3DFactory
{
    private const double PlinthBottomY = 0.012;
    private const double PlinthHeight = 0.048;
    private const double PlinthTopY = PlinthBottomY + PlinthHeight;
    private const double PlinthRimMargin = 0.042;
    private const double MaxPlinthRadius = 0.405;

    private readonly BoardMaterials _materials;
    private readonly MeshGeometry3D _unitPlinthCylinderMesh = CreateUnitCylinderMesh(segments: 32);

    private readonly Dictionary<(PieceColor Color, PieceType Type), Material> _piece2DMaterialCache = [];
    private readonly Dictionary<(PieceType Type, bool IsWhite), MeshGeometry3D?> _outlineMeshCache = [];
    private readonly Dictionary<PieceType, MeshGeometry3D?> _creaseMeshCache = [];
    private readonly Dictionary<PieceType, double> _baseRadiusCache = [];

    public MeshGeometry3D ShadowQuadMesh { get; } = ChessPieceMeshFactory.CreateTexturedQuadXZ(-0.46, -0.46, 0.46, 0.46, 0.011);
    public MeshGeometry3D Piece2DQuadMesh { get; } = ChessPieceMeshFactory.CreateTexturedQuadXZ(-0.47, -0.47, 0.47, 0.47, 0.020);
    public MeshGeometry3D Flying2DQuadMesh { get; } = ChessPieceMeshFactory.CreateTexturedQuadXZ(-0.47, -0.47, 0.47, 0.47, 0.038);

    private readonly record struct MeshAnalysis(
        Dictionary<(int X, int Y, int Z), Vector3D> WeldedNormals,
        bool FlipWinding,
        bool HasIndices,
        int TriCount);

    private sealed class EdgeInfo(Point3D a, Point3D b)
    {
        public Point3D A { get; } = a;
        public Point3D B { get; } = b;
        public List<Vector3D> Normals { get; } = [];
    }

    public PieceVisual3DFactory(BoardMaterials materials)
    {
        _materials = materials;
    }

    public Material GetOrCreate2DPieceMaterial(Piece piece)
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

    public Model3D BuildPieceModel(Piece piece, bool isWhiteBottom)
    {
        bool isWhite = piece.Color == PieceColor.White;
        Material bodyMat = isWhite ? _materials.WhiteMedieval : _materials.BlackMedieval;
        Material outlineMat = isWhite ? _materials.WhiteOutline : _materials.BlackOutline;
        Material plinthMat = isWhite ? _materials.WhitePlinth : _materials.BlackPlinth;

        MeshGeometry3D pieceMesh = ChessPieceMeshFactory.GetPieceMesh(piece.Type);
        Rect3D bounds = pieceMesh.Bounds;

        if (bounds.IsEmpty || bounds.SizeY <= 0.001)
            return new GeometryModel3D(pieceMesh, bodyMat);

        var (scaleXZ, scaleY) = GetPieceScale(piece.Type);

        // Rzeczywisty promień podstawy (łącznie z konturem), aby każda figura miała równą otoczkę jak piony
        double baseRadius = GetOrCreateBaseRadius(piece.Type, pieceMesh, bounds);
        double outlineThickness = GetOutlineThickness(isWhite, bounds);
        double rawOuterFootRadius = baseRadius + outlineThickness;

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
                    Material = _materials.WhiteCrease,
                    BackMaterial = _materials.WhiteCrease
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

        MeshGeometry3D? built = BuildOutlineMesh(source, bounds, GetOutlineThickness(isWhite, bounds));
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
        if (AnalyzeMesh(source, bounds) is not { } analysis)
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
        if (AnalyzeMesh(source, bounds) is not { } analysis)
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

            if (edge.A.Y <= bounds.Y + 0.012 && edge.B.Y <= bounds.Y + 0.012)
                continue;

            Vector3D n0 = edge.Normals[0];
            Vector3D n1 = edge.Normals[1];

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
}