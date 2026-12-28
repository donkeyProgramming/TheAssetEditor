using Shared.Core.Games;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Utility;

namespace Shared.CoreTest.PackFiles.Models
{
    internal class PackedFileSourceTests
    {
        [Test]
        public void PeekData_GivesTheFirstBytes_OrTheWholeFileWhenItIsShorter(
            [Values] CompressionFormat format,
            [Values] bool hasSizePrefix,
            [Values] bool isEncrypted,
            [Values(0, 50, 100, 16 * 1024)] int fileSize)
        {
            if (format == CompressionFormat.None && hasSizePrefix)
                Assert.Ignore("Only compressed files have the prefix");

            var content = Enumerable.Range(0, fileSize).Select(i => (byte)(i * 37 % 251)).ToArray();
            var stored = format == CompressionFormat.None ? content : FileCompression.Compress(content, format, hasSizePrefix);
            if (isEncrypted)
                stored = FileEncryption.Encrypt(stored, Game.Warhammer3);

            // Among other data, as in a pack
            const int offset = 13;
            using var stream = new MemoryStream([.. new byte[offset], .. stored, .. Enumerable.Repeat((byte)0xff, 200)]);
            var source = new PackedFileSource(
                new PackedFileSourceParent { FilePath = "unused.pack", Game = Game.Warhammer3 },
                offset, stored.Length, isEncrypted, format != CompressionFormat.None, format, (uint)content.Length)
            { UncompressedSizePrefix = hasSizePrefix };

            Assert.That(source.PeekData(100, stream), Is.EqualTo(content.Take(100)));
        }
    }
}
