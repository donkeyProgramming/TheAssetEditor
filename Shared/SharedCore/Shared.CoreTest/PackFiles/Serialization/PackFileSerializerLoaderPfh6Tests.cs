using System.Text;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.TestUtility;

namespace Shared.CoreTest.PackFiles.Serialization
{
    internal class PackFileSerializerLoaderPfh6Tests
    {
        // PFH6 has a 24-byte header and u32 timestamp,
        // then per file: u32 size, u8 is_compressed, zero-terminated path
        internal static byte[] CreatePfh6Pack(params (string Path, byte[] Data)[] files)
        {
            using var index = new MemoryStream();
            using (var indexWriter = new BinaryWriter(index, Encoding.ASCII, leaveOpen: true))
            {
                foreach (var (path, data) in files)
                {
                    indexWriter.Write((uint)data.Length);
                    indexWriter.Write(false);                       // is_compressed
                    indexWriter.Write(Encoding.ASCII.GetBytes(path));
                    indexWriter.Write((byte)0);
                }
            }

            using var pack = new MemoryStream();
            using var writer = new BinaryWriter(pack);
            writer.Write(Encoding.ASCII.GetBytes("PFH6"));
            writer.Write(3);                                // movie pack type, no flags
            writer.Write(0u);                               // pack (dependency) count
            writer.Write(0u);                               // pack index size
            writer.Write((uint)files.Length);
            writer.Write((uint)index.Length);
            writer.Write(0u);                               // timestamp
            writer.Write(index.ToArray());
            foreach (var (_, data) in files)
                writer.Write(data);
            writer.Flush();
            return pack.ToArray();
        }

        // It would otherwise load as one nameless file of several hundred MB
        [TestCase(Game.Warhammer3)]
        [TestCase(Game.Pharaoh)]
        public void Load_TroyModPack_UnderAnotherGame_IsRefused(Game activeGame)
        {
            var path = Path.Combine(Path.GetTempPath(), $"troy_test_{Guid.NewGuid():N}.pack");
            var troy = GameInformationDatabase.GetGameById(Game.Troy);
            var pack = PackFileContainer.CreatePackFile("troy", Game.Troy, null, troy.GetPackFileVersion(PackFileCAType.MOD));
            pack.Header.ByteMask = (int)PackFileCAType.MOD;
            pack.AddOrUpdateFile(@"db\test\file.bin", new PackFile("file.bin", new MemorySource([1, 2, 3])));
            pack.SaveToDisk(path, false, troy);
            try
            {
                using var stream = File.OpenRead(path);
                var error = Assert.Throws<GameMismatchException>(() => PackFileSerializerLoader.Load(path, stream.Length, new BinaryReader(stream), new RecordingDuplicateFileResolver(), activeGame));
                Assert.That(error!.Message, Does.Contain("Troy"));

                stream.Position = 0;
                var underTroy = PackFileSerializerLoader.Load(path, stream.Length, new BinaryReader(stream), new RecordingDuplicateFileResolver(), Game.Troy);
                Assert.That(underTroy.FileList.Keys, Is.EqualTo(new[] { @"db\test\file.bin" }));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void Load_Pfh6_ReadsThePerFileCompressedByte()
        {
            var first = Encoding.ASCII.GetBytes("first file contents");
            var second = Encoding.ASCII.GetBytes("second, longer, file contents");
            var bytes = CreatePfh6Pack((@"terrain\battles\map_info.xml", first), (@"variantmeshes\test\model.rigid_model_v2", second));

            var path = Path.Combine(Path.GetTempPath(), $"pfh6_test_{Guid.NewGuid():N}.pack");
            File.WriteAllBytes(path, bytes);
            try
            {
                using var stream = File.OpenRead(path);
                var pack = PackFileSerializerLoader.Load(path, stream.Length, new BinaryReader(stream), new CustomPackDuplicateFileResolver(new FailingMessageDialogs()), Game.Pharaoh);

                Assert.That(pack.FileList.Keys, Is.EquivalentTo(new[] { @"terrain\battles\map_info.xml", @"variantmeshes\test\model.rigid_model_v2" }));
                Assert.That(pack.FileList[@"terrain\battles\map_info.xml"].DataSource.ReadData(), Is.EqualTo(first));
                Assert.That(pack.FileList[@"variantmeshes\test\model.rigid_model_v2"].DataSource.ReadData(), Is.EqualTo(second));
            }
            finally
            {
                File.Delete(path);
            }
        }

        // As in some of Warhammer's own language packs
        [Test]
        public void Load_PathStartingWithBackslash_IsReadWithoutIt()
        {
            var font = Encoding.ASCII.GetBytes("font");
            var bytes = CreatePfh6Pack((@"\font\la_gioconda_50.cuf", font));

            var path = Path.Combine(Path.GetTempPath(), $"pfh6_test_{Guid.NewGuid():N}.pack");
            File.WriteAllBytes(path, bytes);
            try
            {
                using var stream = File.OpenRead(path);
                var pack = PackFileSerializerLoader.Load(path, stream.Length, new BinaryReader(stream), new CustomPackDuplicateFileResolver(new FailingMessageDialogs()), Game.Pharaoh);

                Assert.That(pack.FileList.Keys, Is.EqualTo(new[] { @"font\la_gioconda_50.cuf" }));
                Assert.That(pack.FileList[@"font\la_gioconda_50.cuf"].DataSource.ReadData(), Is.EqualTo(font));
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
