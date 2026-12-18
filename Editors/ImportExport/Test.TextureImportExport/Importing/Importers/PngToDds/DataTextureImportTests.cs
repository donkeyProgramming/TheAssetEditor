using System.Drawing;
using System.Drawing.Imaging;
using Editors.TextureImportExport;
using Editors.TextureImportExport.Importing.Importers.PngToDds;
using Shared.Core.Games;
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

    // Blender can save normal and material maps as 16-bit PNGs. They must import as the same image saved in 8 bits.
    [TestCase(TextureType.Normal, 64, 191, 230)]
    [TestCase(TextureType.MaterialMap, 40, 160, 220)]
    [TestCase(TextureType.BaseColour, 30, 135, 210)]
    [TestCase(TextureType.Mask, 30, 135, 210)]
    public void A16BitPngImportsAsThe8BitOne(TextureType textureType, int red, int green, int blue)
    {
        var from8Bit = Import(WritePng(Color.FromArgb(255, red, green, blue), PixelFormat.Format24bppRgb), textureType);
        var from16Bit = Import(Write16BitPng(red, green, blue), textureType);

        Assert.That(from16Bit, Is.EqualTo(from8Bit));
    }

    // An RGB PNG with 16 bits per channel, which GDI+ can't write. Each 8-bit value v is stored as v * 257.
    string Write16BitPng(int red, int green, int blue)
    {
        const int size = 8;
        var raw = new MemoryStream();
        for (var y = 0; y < size; y++)
        {
            raw.WriteByte(0); // no filter
            for (var x = 0; x < size; x++)
                foreach (var value in new[] { red, green, blue })
                {
                    raw.WriteByte((byte)value);
                    raw.WriteByte((byte)value);
                }
        }

        var compressed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(raw.ToArray());

        var header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, size);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), size);
        header[8] = 16; // bits per channel
        header[9] = 2;  // RGB

        var path = Path.Combine(_folder, "test_16bit.png");
        using var file = File.Create(path);
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(file, "IHDR", header);
        WriteChunk(file, "IDAT", compressed.ToArray());
        WriteChunk(file, "IEND", []);
        return path;
    }

    static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        var length = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        stream.Write(length);
        stream.Write(typeBytes);
        stream.Write(data);

        var crc = 0xFFFFFFFFu;
        foreach (var value in typeBytes.Concat(data))
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        var crcBytes = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crcBytes, ~crc);
        stream.Write(crcBytes);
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
        var dds = PngToDdsImporter.Import(pngPath, textureType, Game.Warhammer3, "test_normal.dds", convertSpecialTexture: true);
        var png = TextureHelper.ConvertDdsToPng(dds.DataSource.ReadData());
        using var stream = new MemoryStream(png);
        using var bitmap = new Bitmap(stream);
        return bitmap.GetPixel(4, 4);
    }
}
