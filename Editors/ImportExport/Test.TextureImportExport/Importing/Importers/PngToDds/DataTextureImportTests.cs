using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Editors.TextureImportExport;
using Editors.TextureImportExport.Importing.Importers.PngToDds;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel.Types;

namespace Test.TextureImportExport.Importing.Importers.PngToDds;

// Png_to_Dds on data textures. A blue (tangent-space RGB) normal map with "Convert from Blender's layout" must keep
// its direction in the game's packed layout, where X is R * A and Y is G; a mask must keep its values.
public class DataTextureImportTests
{
    string _folder = "";

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), $"asset-editor-normal-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [TestCase(128, 128, PixelFormat.Format24bppRgb, TestName = "Flat normal, RGB png (as Blender writes)")]
    [TestCase(128, 128, PixelFormat.Format32bppArgb, TestName = "Flat normal, RGBA png")]
    [TestCase(64, 191, PixelFormat.Format24bppRgb, TestName = "Sloped normal, RGB png")]
    [TestCase(200, 40, PixelFormat.Format24bppRgb, TestName = "Steep normal, RGB png")]
    public void ABlueNormalMapKeepsItsDirection(int red, int green, PixelFormat pixelFormat)
    {
        var x = red / 255d * 2 - 1;
        var y = green / 255d * 2 - 1;
        var blue = (int)Math.Round((Math.Sqrt(Math.Max(0, 1 - x * x - y * y)) + 1) / 2 * 255);

        var packed = Import(WritePng(Color.FromArgb(255, red, green, blue), pixelFormat));

        var storedX = packed.R / 255d * (packed.A / 255d);
        var storedY = packed.G / 255d;
        Assert.Multiple(() =>
        {
            Assert.That(storedX * 255, Is.EqualTo(red).Within(3), $"X, stored as R={packed.R} A={packed.A}");
            Assert.That(storedY * 255, Is.EqualTo(green).Within(3), $"Y, stored as G={packed.G}");
        });
    }

    // A mask is data, stored in a plain UNORM .dds: its values must not be converted from sRGB on the way in.
    [TestCase(30)]
    [TestCase(135)]
    [TestCase(210)]
    public void AMaskKeepsItsValues(int value)
    {
        var stored = Import(WritePng(Color.FromArgb(255, value, value, value), PixelFormat.Format24bppRgb), TextureType.Mask);

        Assert.That(stored.G, Is.EqualTo(value).Within(3));
    }

    string WritePng(Color color, PixelFormat pixelFormat)
    {
        var path = Path.Combine(_folder, "test_normal.png");
        using var bitmap = new Bitmap(8, 8, pixelFormat);
        for (var py = 0; py < 8; py++)
            for (var px = 0; px < 8; px++)
                bitmap.SetPixel(px, py, color);
        bitmap.Save(path, ImageFormat.Png);
        return path;
    }

    static Color Import(string pngPath, TextureType textureType = TextureType.Normal)
    {
        var dds = PngToDdsImporter.Import(pngPath, textureType, GameTypeEnum.Warhammer3, "test_normal.dds", convertSpecialTexture: true);
        var png = TextureHelper.ConvertDdsToPng(dds.DataSource.ReadData());
        using var stream = new MemoryStream(png);
        using var bitmap = new Bitmap(stream);
        return bitmap.GetPixel(4, 4);
    }
}
