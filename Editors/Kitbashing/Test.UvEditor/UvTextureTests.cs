using System.IO;
using Editors.KitbasherEditor.UvEditor.Textures;
using Editors.KitbasherEditor.UvEditor.Viewing;
using GameWorld.Core.Rendering.Materials.Capabilities;
using Microsoft.Xna.Framework;
using Shared.GameFormats.RigidModel.Types;

namespace Test.UvEditor
{
    [TestFixture]
    public class UvTextureTests
    {
        // B, G, R, A per pixel
        private static readonly byte[] TwoByTwo =
        [
            10, 20, 30, 255,    40, 50, 60, 128,
            70, 80, 90, 0,      100, 110, 120, 255,
        ];

        /// <summary>An uncompressed 32 bit DDS with BGRA pixels.</summary>
        private static byte[] Dds(int width, int height, byte[] bgra)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(0x20534444);       // "DDS "
            writer.Write(124);              // header size
            writer.Write(0x0000100F);       // caps, height, width, pitch, pixel format
            writer.Write(height);
            writer.Write(width);
            writer.Write(width * 4);        // pitch
            writer.Write(0);                // depth
            writer.Write(0);                // mip count
            for (var i = 0; i < 11; i++)
                writer.Write(0);
            writer.Write(32);               // pixel format size
            writer.Write(0x41);             // RGB + alpha
            writer.Write(0);                // fourcc
            writer.Write(32);               // bit count
            writer.Write(0x00FF0000);
            writer.Write(0x0000FF00);
            writer.Write(0x000000FF);
            writer.Write(unchecked((int)0xFF000000));
            writer.Write(0x1000);           // caps: texture
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(bgra);
            return stream.ToArray();
        }

        [Test]
        public void FromBgra_RejectsDataThatDoesNotFitTheSize()
        {
            Assert.Throws<ArgumentException>(() => UvTextureImage.FromBgra(2, 2, new byte[15]));
            Assert.Throws<ArgumentException>(() => UvTextureImage.FromBgra(0, 2, []));
        }

        [Test]
        public void FromImageBytes_DecodesAnUncompressedDds()
        {
            var image = UvTextureImage.FromImageBytes(Dds(2, 2, TwoByTwo));

            Assert.That(image.Width, Is.EqualTo(2));
            Assert.That(image.Height, Is.EqualTo(2));
            Assert.That(image.Render(UvChannelMask.All), Is.EqualTo(TwoByTwo));
        }

        [Test]
        public void FromImageBytes_ThrowsForDataThatIsNotAnImage()
        {
            Assert.That(() => UvTextureImage.FromImageBytes([1, 2, 3, 4, 5, 6, 7, 8]), Throws.Exception);
        }

        [Test]
        public void Render_AllChannels_KeepsThePixels()
        {
            var image = UvTextureImage.FromBgra(2, 2, TwoByTwo);

            Assert.That(image.Render(UvChannelMask.All), Is.EqualTo(TwoByTwo));
        }

        [Test]
        public void Render_AlphaOff_IsOpaqueAndKeepsColour()
        {
            var image = UvTextureImage.FromBgra(2, 2, TwoByTwo);

            var pixels = image.Render(new UvChannelMask(true, true, true, false));

            Assert.That(pixels[3], Is.EqualTo(255));
            Assert.That(pixels[7], Is.EqualTo(255));
            Assert.That(pixels[11], Is.EqualTo(255));
            Assert.That(pixels.Take(3), Is.EqualTo(new byte[] { 10, 20, 30 }));
        }

        [Test]
        public void Render_TwoColourChannels_ZeroesTheOthers()
        {
            var image = UvTextureImage.FromBgra(2, 2, TwoByTwo);

            var pixels = image.Render(new UvChannelMask(true, false, true, true));

            // B G R A, green is 0
            Assert.That(pixels.Take(4), Is.EqualTo(new byte[] { 10, 0, 30, 255 }));
            Assert.That(pixels.Skip(4).Take(4), Is.EqualTo(new byte[] { 40, 0, 60, 128 }));
        }

        [TestCase(true, false, false, false, 30)]
        [TestCase(false, true, false, false, 20)]
        [TestCase(false, false, true, false, 10)]
        [TestCase(false, false, false, true, 255)]
        public void Render_OneChannel_IsShownAsGreyLevels(bool red, bool green, bool blue, bool alpha, int expected)
        {
            var image = UvTextureImage.FromBgra(2, 2, TwoByTwo);

            var pixels = image.Render(new UvChannelMask(red, green, blue, alpha));

            Assert.That(pixels.Take(4), Is.EqualTo(new[] { (byte)expected, (byte)expected, (byte)expected, (byte)255 }));
        }

        [Test]
        public void Render_NoChannel_IsTransparent_AndNeverChangesTheSource()
        {
            var image = UvTextureImage.FromBgra(2, 2, TwoByTwo);

            Assert.That(image.Render(new UvChannelMask(false, false, false, false)), Is.All.EqualTo((byte)0));
            Assert.That(image.Render(UvChannelMask.All), Is.EqualTo(TwoByTwo));
        }

        [Test]
        public void MeshTextures_ListsOnlyTexturesThatAreUsedAndHaveAPath_WithoutRepeats()
        {
            var capability = new SpecGlossCapability();
            capability.DiffuseMap.UseTexture = true;
            capability.DiffuseMap.TexturePath = "tex/unit_diffuse.dds";
            capability.NormalMap.UseTexture = true;
            capability.NormalMap.TexturePath = "tex/unit_normal.dds";
            capability.SpecularMap.UseTexture = false;
            capability.SpecularMap.TexturePath = "tex/unit_specular.dds";
            capability.GlossMap.UseTexture = true;
            capability.GlossMap.TexturePath = " ";

            var textures = UvMeshTextures.From([capability, capability]);

            Assert.That(textures.Select(x => (x.Type, x.Path)), Is.EqualTo(new[]
            {
                (TextureType.Diffuse, "tex/unit_diffuse.dds"),
                (TextureType.Normal, "tex/unit_normal.dds"),
            }));
            Assert.That(textures[0].DisplayName, Is.EqualTo("Diffuse: unit_diffuse.dds"));
        }

        [Test]
        public void MeshTextures_WithoutCapabilities_IsEmpty()
        {
            Assert.That(UvMeshTextures.From(null), Is.Empty);
            Assert.That(UvMeshTextures.From([]), Is.Empty);
        }

        [Test]
        public void Grid_StepGetsFinerWhenZoomingIn()
        {
            Assert.That(UvGrid.StepFor(100), Is.EqualTo(0.5f));
            Assert.That(UvGrid.StepFor(1000), Is.EqualTo(0.05f));
            Assert.That(UvGrid.StepFor(10000), Is.EqualTo(0.005f));
            Assert.That(UvGrid.StepFor(1), Is.EqualTo(50f));
            Assert.That(UvGrid.StepFor(UvViewTransform.MinZoom), Is.EqualTo(50f));
        }

        [Test]
        public void Grid_Lines_CoverTheVisibleRangeAndMarkWholeUnitsAsMajor()
        {
            var view = new UvViewTransform();
            view.Resize(new Vector2(300, 200));
            view.Pan(-view.Origin);                  // UV (0,0) at the top left
            view.ZoomAt(Vector2.Zero, 100f / view.Zoom);

            var lines = UvGrid.Lines(view);

            Assert.That(lines.Step, Is.EqualTo(0.5f));
            Assert.That(lines.Vertical.Select(x => x.Position), Is.EqualTo(new[] { 0f, 0.5f, 1f, 1.5f, 2f, 2.5f, 3f }));
            Assert.That(lines.Horizontal.Select(x => x.Position), Is.EqualTo(new[] { 0f, 0.5f, 1f, 1.5f, 2f }));
            Assert.That(lines.Vertical.Where(x => x.IsMajor).Select(x => x.Position), Is.EqualTo(new[] { 0f, 1f, 2f, 3f }));
        }

        [Test]
        public void Grid_Lines_AreEmptyWithoutAViewSize()
        {
            var lines = UvGrid.Lines(new UvViewTransform());

            Assert.That(lines.Vertical.Count, Is.LessThanOrEqualTo(1));
            Assert.That(lines.Horizontal.Count, Is.LessThanOrEqualTo(1));
        }
    }
}
