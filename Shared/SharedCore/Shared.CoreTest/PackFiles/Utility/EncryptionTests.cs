using System.Text;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.TestUtility;
using Test.TestingUtility.TestUtility;

namespace Shared.CoreTest.PackFiles.Utility
{
    internal class EncryptionTests
    {
        // For these tests we use three packs, one for each pack file version and keystream combination.
        // Each pack contains three text files at the following paths:
        // "I_am_encrypted.txt"
        // "I_am_also_encrypted_but_longer.txt"
        // "folder\I_am_encrypted_and_nested.txt"
        private static readonly Dictionary<Game, string> s_packsByGame = new()
        {
            [Game.Attila] = "EncryptionTests/pfh4_32_bit_keystream.pack",
            [Game.Rome2] = "EncryptionTests/pfh4_32_bit_keystream.pack",
            [Game.ThronesOfBritannia] = "EncryptionTests/pfh4_32_bit_keystream.pack",
            [Game.Warhammer] = "EncryptionTests/pfh4_64_bit_keystream.pack",
            [Game.Warhammer2] = "EncryptionTests/pfh5_64_bit_keystream.pack",
            [Game.Warhammer3] = "EncryptionTests/pfh5_64_bit_keystream.pack",
            [Game.Troy] = "EncryptionTests/pfh5_64_bit_keystream.pack",
            [Game.Pharaoh] = "EncryptionTests/pfh5_64_bit_keystream.pack",
            [Game.PharaohDynasties] = "EncryptionTests/pfh5_64_bit_keystream.pack",
        };

        private static readonly Dictionary<string, string> s_fileContent = new(StringComparer.OrdinalIgnoreCase)
        {
            ["I_am_encrypted.txt"] = "I am encrypted!",
            ["I_am_also_encrypted_but_longer.txt"] = "I am also encrypted, but longer!",
            ["I_am_encrypted_and_nested.txt"] = "I am encrypted, and nested!",
        };

        [TestCaseSource(nameof(GamesWithFixturePacks))]
        public void Decrypt_UsesGamesKeystream(Game game)
        {
            var sourceContainer = LoadPack(s_packsByGame[game], game);
            var files = sourceContainer.GetAllFiles();

            Assert.That(files, Has.Count.EqualTo(3));

            foreach (var entry in files)
            {
                var source = (PackedFileSource)entry.Value.DataSource;
                Assert.That(source.IsEncrypted, Is.True, $"{entry.Key} should be flagged encrypted by the fixture pack's header.");

                var expectedPlaintext = s_fileContent[Path.GetFileName(entry.Key)];
                var plaintext = source.ReadData();
                Assert.That(Encoding.ASCII.GetString(plaintext), Is.EqualTo(expectedPlaintext), $"{entry.Key} plaintext.");

                if (!source.IsCompressed)
                {
                    var ciphertext = ReadCiphertext(source);
                    var encryptedData = FileEncryption.Encrypt(plaintext, game);
                    Assert.That(encryptedData, Is.Not.EqualTo(plaintext), $"{entry.Key} was not changed by encrypting it.");
                    Assert.That(encryptedData, Is.EqualTo(ciphertext), $"{entry.Key} ciphertext.");
                }
            }
        }

        [TestCaseSource(nameof(GamesWithFixturePacks))]
        public void DecryptInPlace_UsesGamesKeystream(Game game)
        {
            var sourceContainer = LoadPack(s_packsByGame[game], game);
            var files = sourceContainer.GetAllFiles();

            foreach (var entry in files)
            {
                var source = (PackedFileSource)entry.Value.DataSource;
                if (source.IsCompressed)
                    continue;

                var expectedPlaintext = s_fileContent[Path.GetFileName(entry.Key)];
                var buffer = ReadCiphertext(source);

                FileEncryption.DecryptInPlace(buffer, source.Size, game);

                Assert.That(Encoding.ASCII.GetString(buffer), Is.EqualTo(expectedPlaintext), $"{entry.Key}");
            }
        }

        [TestCaseSource(nameof(GamesWithFixturePacks))]
        public void Save_EncryptedPack_SavesItEncryptedAsTheGameDoes(Game game)
        {
            var sourceContainer = LoadPack(s_packsByGame[game], game);
            var outputPath = Path.Combine(Path.GetTempPath(), "EncryptionTests_" + Guid.NewGuid().ToString("N") + ".pack");
            try
            {
                using (var stream = new FileStream(outputPath, FileMode.Create, FileAccess.ReadWrite))
                using (var writer = new BinaryWriter(stream))
                    PackFileSerializerWriter.SaveToByteArray(outputPath, sourceContainer, writer, GameInformationDatabase.GetGameById(game));

                var saved = LoadPack(outputPath, game);
                Assert.That(saved.Header.HasEncryptedData, Is.True);
                Assert.That(saved.GetAllFiles(), Has.Count.EqualTo(3));
                foreach (var entry in saved.GetAllFiles())
                {
                    var source = (PackedFileSource)entry.Value.DataSource;
                    var plaintext = source.ReadData();
                    Assert.That(source.IsEncrypted, Is.True, entry.Key);
                    Assert.That(Encoding.ASCII.GetString(plaintext), Is.EqualTo(s_fileContent[Path.GetFileName(entry.Key)]), entry.Key);
                    if (!source.IsCompressed)
                        Assert.That(ReadCiphertext(source), Is.EqualTo(FileEncryption.Encrypt(plaintext, game)), entry.Key);
                }
            }
            finally
            {
                File.Delete(outputPath);
            }
        }

        private static Dictionary<Game, string>.KeyCollection GamesWithFixturePacks() => s_packsByGame.Keys;

        private static PackFileContainer LoadPack(string fileName, Game game)
        {
            var path = Path.IsPathRooted(fileName) ? fileName : PathHelper.GetDataFile(fileName);
            using var stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);
            return PackFileSerializerLoader.Load(path, stream.Length, reader, new CustomPackDuplicateFileResolver(new FailingMessageDialogs()), game);
        }

        private static byte[] ReadCiphertext(PackedFileSource source)
        {
            using var stream = File.OpenRead(source.Parent.FilePath);
            stream.Seek(source.Offset, SeekOrigin.Begin);
            var raw = new byte[source.Size];
            stream.ReadExactly(raw);
            return raw;
        }
    }
}
