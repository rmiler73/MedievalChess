using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace MedievalChess.Views;

internal sealed class BoardMaterials
{
    public Material[] LightTiles { get; }
    public Material[] DarkTiles { get; }
    public Material MarquetryFrameTop { get; }
    public Material FrameSideWood { get; }
    public Material FramePlinthWood { get; }
    public Material AntiqueBrass { get; }
    public Material ManuscriptFloor { get; }
    public Material Shadow { get; }

    public Material WhiteMedieval { get; }
    public Material BlackMedieval { get; }
    public Material WhiteOutline { get; }
    public Material WhiteCrease { get; }
    public Material BlackOutline { get; }
    public Material WhitePlinth { get; }
    public Material BlackPlinth { get; }

    public Material SelectedHighlight { get; }
    public Material LastMoveFrom { get; }
    public Material LastMoveTo { get; }
    public Material LastMoveToFrame { get; }
    public Material HintHighlight { get; }
    public Material CheckHighlight { get; }
    public Material ThreatenedFrame { get; }
    public Material SafeMove { get; }
    public Material RiskyMove { get; }

    public BoardMaterials()
    {
        LightTiles = WoodTextureFactory.GetLightTileTextures()
            .Select(tex => CreateHighGlossLacquerMaterial(tex, specularOpacity: 155, specularPower: 115))
            .ToArray();

        DarkTiles = WoodTextureFactory.GetDarkTileTextures()
            .Select(tex => CreateHighGlossLacquerMaterial(tex, specularOpacity: 195, specularPower: 128))
            .ToArray();

        MarquetryFrameTop = CreateHighGlossLacquerMaterial(
            WoodTextureFactory.GetMarquetryFrameTopTexture(),
            specularOpacity: 175,
            specularPower: 120);

        FrameSideWood = CreateHighGlossLacquerMaterial(
            WoodTextureFactory.GetFrameSideWoodTexture(),
            specularOpacity: 110,
            specularPower: 85);

        FramePlinthWood = CreateGlossMaterial(
            Color.FromRgb(38, 22, 13),
            Color.FromArgb(90, 255, 236, 205),
            65);

        AntiqueBrass = CreateGlossMaterial(
            Color.FromRgb(166, 128, 58),
            Color.FromArgb(185, 255, 242, 194),
            72);

        var floorBrush = new ImageBrush(BoardFloorTextureLoader.GetManuscriptFloorTexture())
        {
            Stretch = Stretch.Fill,
            TileMode = TileMode.None
        };
        RenderOptions.SetBitmapScalingMode(floorBrush, BitmapScalingMode.HighQuality);
        floorBrush.Freeze();
        ManuscriptFloor = new DiffuseMaterial(floorBrush);
        ManuscriptFloor.Freeze();

        // Białe bierki: chłodniejsza alabastrowa kość słoniowa (czysty Diffuse + wąski Specular, bez Emissive)
        WhiteMedieval = CreatePieceBodyMaterial(
            baseColor: Color.FromRgb(228, 224, 216),
            specularColor: Color.FromArgb(55, 255, 255, 255),
            specularPower: 76,
            emissiveColor: Color.FromRgb(0, 0, 0));

        // Czarne bierki: ciepłe, ciemne drewno (orzech / palisander), wyraźnie ciemniejsze od ciemnych pól
        BlackMedieval = CreatePieceBodyMaterial(
            baseColor: Color.FromRgb(54, 35, 24),
            specularColor: Color.FromArgb(168, 218, 182, 136),
            specularPower: 42,
            emissiveColor: Color.FromRgb(10, 6, 4));

        // Subtelny ciemny obrys białych bierek (czysty DiffuseMaterial — bez rozświetlania)
        var whiteOutlineBrush = new SolidColorBrush(Color.FromRgb(42, 26, 16));
        whiteOutlineBrush.Freeze();
        WhiteOutline = new DiffuseMaterial(whiteOutlineBrush);
        WhiteOutline.Freeze();

        // Delikatne kreski wewnętrznych krawędzi białych bierek w kolorze łagodnej sepii
        var whiteCreaseBrush = new SolidColorBrush(Color.FromRgb(86, 64, 46));
        whiteCreaseBrush.Freeze();
        WhiteCrease = new DiffuseMaterial(whiteCreaseBrush);
        WhiteCrease.Freeze();

        // Obrys czarnych bierek: czysta, lekko złamana biel (odcina ciemne drewno od tła i sąsiednich figur)
        var blackOutlineDiffBrush = new SolidColorBrush(Color.FromRgb(242, 238, 230));
        blackOutlineDiffBrush.Freeze();
        var blackOutlineGroup = new MaterialGroup();
        blackOutlineGroup.Children.Add(new DiffuseMaterial(blackOutlineDiffBrush));
        blackOutlineGroup.Children.Add(new EmissiveMaterial(Brushes.White) { Color = Color.FromRgb(118, 114, 108) });
        blackOutlineGroup.Freeze();
        BlackOutline = blackOutlineGroup;

        // Kontrastowe pierścienie cokołów: ciemne drewno pod białymi, stonowana kość pod czarnymi
        WhitePlinth = CreatePieceBodyMaterial(
            baseColor: Color.FromRgb(54, 34, 22),
            specularColor: Color.FromArgb(110, 214, 174, 108),
            specularPower: 40,
            emissiveColor: Color.FromRgb(6, 4, 2));

        BlackPlinth = CreatePieceBodyMaterial(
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
        Shadow = new DiffuseMaterial(shadowBrush);
        Shadow.Freeze();

        SelectedHighlight = CreateFlatMaterial(Color.FromArgb(125, 245, 194, 52));
        LastMoveFrom = CreateFlatMaterial(Color.FromArgb(80, 245, 186, 52));
        LastMoveTo = CreateFlatMaterial(Color.FromArgb(115, 245, 200, 68));
        LastMoveToFrame = CreateFlatMaterial(Color.FromArgb(215, 255, 240, 162));
        HintHighlight = CreateFlatMaterial(Color.FromArgb(120, 52, 211, 153));
        CheckHighlight = CreateFlatMaterial(Color.FromArgb(170, 215, 34, 34));
        ThreatenedFrame = CreateFlatMaterial(Color.FromArgb(205, 232, 69, 69));
        SafeMove = CreateFlatMaterial(Color.FromArgb(195, 46, 155, 95));
        RiskyMove = CreateFlatMaterial(Color.FromArgb(210, 224, 64, 36));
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