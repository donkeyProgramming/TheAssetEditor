using System.Text;
using GameWorld.Core.Services;
using GameWorld.Core.Utility;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Test.TestingUtility.Shared;

namespace GameWorld.Core.Test.Services
{
    internal class ImageLoaderTests
    {
        // DXT1 with every mip down to 1x1, all of one colour. The two smallest still take a whole 4x4 block.
        static byte[] CreateDds(int size, ushort rgb565)
        {
            var levels = (int)Math.Log2(size) + 1;
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(Encoding.ASCII.GetBytes("DDS "));
            foreach (var value in new[] { 124, 0xA1007, size, size, size * size / 2, 0, levels })
                writer.Write(value);
            writer.Write(new byte[44]);
            writer.Write(32);
            writer.Write(4);
            writer.Write(Encoding.ASCII.GetBytes("DXT1"));
            writer.Write(new byte[20]);
            writer.Write(0x401008);
            writer.Write(new byte[16]);
            for (var level = 0; level < levels; level++)
            {
                var blocks = Math.Max(1, (size >> level) / 4);
                for (var i = 0; i < blocks * blocks; i++)
                {
                    writer.Write(rgb565);
                    writer.Write(rgb565);
                    writer.Write(0);
                }
            }
            return stream.ToArray();
        }

        static IPackFileService CreatePack(params (string Path, byte[] Data)[] files)
        {
            var pfs = new Mock<IPackFileService>();
            foreach (var (path, data) in files)
                pfs.Setup(x => x.FindFile(path, It.IsAny<IPackFileContainer>())).Returns(PackFile.CreateFromBytes(path, data));
            return pfs.Object;
        }

        const ushort Red = 0xF800;
        const ushort Blue = 0x001F;

        [Test, Apartment(ApartmentState.STA)]
        public void LoadTexture_FillsEveryMip()
        {
            var device = new WpfGameMock().GraphicsDevice;

            using var texture = ImageLoader.LoadTextureAsTexture2d("red.dds", CreatePack(("red.dds", CreateDds(16, Red))), device, out _, false);

            Assert.That(texture.LevelCount, Is.EqualTo(5));
            for (var level = 0; level < texture.LevelCount; level++)
                Assert.That(GetColours(texture, level, 0), Is.EqualTo(new[] { new Color(0, 0, 255) }), $"level {level}"); // BGRA
        }

        [Test, Apartment(ApartmentState.STA)]
        public void LoadTextureArray_FillsASlicePerFileAtTheSmallestSize()
        {
            var device = new WpfGameMock().GraphicsDevice;
            var creator = new Mock<IGraphicsResourceCreator>();
            creator.Setup(x => x.CreateTextureArray(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<SurfaceFormat>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
                .Returns((int width, int height, int count, SurfaceFormat format, string _, string _, int _) => new Texture2D(device, width, height, true, format, count));
            var pfs = CreatePack(("red.dds", CreateDds(16, Red)), ("blue.dds", CreateDds(32, Blue)));

            using var texture = ImageLoader.LoadTextureArray(["red.dds", "blue.dds", "red.dds"], pfs, creator.Object)!;

            Assert.That((texture.Width, texture.Height, texture.LevelCount), Is.EqualTo((16, 16, 5)));
            for (var level = 0; level < texture.LevelCount; level++)
            {
                Assert.That(GetColours(texture, level, 0), Is.EqualTo(new[] { new Color(0, 0, 255) }), $"level {level}"); // BGRA
                Assert.That(GetColours(texture, level, 1), Is.EqualTo(new[] { new Color(255, 0, 0) }), $"level {level}");
                Assert.That(GetColours(texture, level, 2), Is.EqualTo(new[] { new Color(0, 0, 255) }), $"level {level}");
            }
        }

        static Color[] GetColours(Texture2D texture, int level, int slice)
        {
            var width = texture.Width >> level;
            var pixels = new Color[width * width];
            texture.GetData(level, slice, new Rectangle(0, 0, width, width), pixels, 0, pixels.Length);
            return pixels.Distinct().ToArray();
        }
    }
}
