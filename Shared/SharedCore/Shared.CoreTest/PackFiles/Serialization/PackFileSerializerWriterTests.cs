using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using System.Windows.Threading;
using Shared.ByteParsing;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.TestUtility;

namespace Shared.CoreTest.PackFiles.Serialization
{
    [TestFixture]
    internal class PackFileSerializerWriterTests
    {
        private static readonly (string Path, string Content)[] CorruptionDetectionFiles =
        [
            (@"!!!packfile_corruction_detection\packfile_corruction_detection_1.txt", "This file is here to validate that the packfile has not been corrupted while saving. This is check 1"),
            (@"packfile_corruction_detection\packfile_corruction_detection_2.txt", "This file is here to validate that the packfile has not been corrupted while saving. This is check 2"),
            (@"zzzz_packfile_corruction_detection\packfile_corruction_detection_3.txt", "This file is here to validate that the packfile has not been corrupted while saving. This is check 3")
        ];

        [Test]
        public void SaveToByteArray_CorruptionDetectionEnabled_AddsDetectionFiles()
        {
            var gameInfo = PackFileServiceTestHelper.PackGame;
            var outputContainerName = @"c:\fullpath\to\corruption-detection-test.pack";
            var container = PackFileServiceTestHelper.CreatePackFile("test", "test.pack", PackFileVersion.PFH5);
            container.PackFileSettings.EnablePackFileCorruptionDetection = true;
            container.AddOrUpdateFile("folder\\keep.txt", PackFile.CreateFromASCII("keep.txt", "KEEP"));

            Assert.That(container.PackFileSettings.EnablePackFileCorruptionDetection, Is.True);

            using var writeMs = new MemoryStream();
            using var writer = new BinaryWriter(writeMs);
            PackFileSerializerWriter.SaveToByteArray(outputContainerName, container, writer, gameInfo);

            var loadedPack = LoadFromMemory(outputContainerName, writeMs.ToArray(), gameInfo.Game);

            Assert.That(loadedPack.FindFile("folder\\keep.txt"), Is.Not.Null);
            AssertCorruptionDetectionFiles(loadedPack, writeMs);
        }

        [Test]
        public void SaveToByteArray_CorruptionDetectionEnabled_ReplacesExistingDetectionFiles()
        {
            var gameInfo = PackFileServiceTestHelper.PackGame;
            var outputContainerName = @"c:\fullpath\to\corruption-detection-replace-test.pack";
            var container = PackFileServiceTestHelper.CreatePackFile("test", "test.pack", PackFileVersion.PFH5);
            container.PackFileSettings.EnablePackFileCorruptionDetection = true;
            container.AddOrUpdateFile(CorruptionDetectionFiles[0].Path, PackFile.CreateFromASCII(Path.GetFileName(CorruptionDetectionFiles[0].Path), "stale"));

            Assert.That(container.PackFileSettings.EnablePackFileCorruptionDetection, Is.True);

            using var writeMs = new MemoryStream();
            using var writer = new BinaryWriter(writeMs);
            PackFileSerializerWriter.SaveToByteArray(outputContainerName, container, writer, gameInfo);

            var loadedPack = LoadFromMemory(outputContainerName, writeMs.ToArray(), gameInfo.Game);

            AssertCorruptionDetectionFiles(loadedPack, writeMs);
        }

        [Test]
        public void SaveToByteArray_DependencyWithNonAsciiName_IsKept()
        {
            var gameInfo = PackFileServiceTestHelper.PackGame;
            var container = PackFileServiceTestHelper.CreatePackFile("test", "test.pack", PackFileVersion.PFH5);
            container.Header.DependantFiles = ["épée.pack", "战锤.pack"];
            container.AddOrUpdateFile("file.txt", PackFile.CreateFromASCII("file.txt", "content"));

            using var writeMs = new MemoryStream();
            using var writer = new BinaryWriter(writeMs);
            PackFileSerializerWriter.SaveToByteArray("test.pack", container, writer, gameInfo);

            var loadedPack = LoadFromMemory("test.pack", writeMs.ToArray(), gameInfo.Game);
            Assert.That(loadedPack.Header.DependantFiles, Is.EqualTo(new[] { "épée.pack", "战锤.pack" }));
            Assert.That(loadedPack.FindFile("file.txt"), Is.Not.Null);
        }

        [TestCase(Game.Warhammer2)]
        [TestCase(Game.Troy)]
        [TestCase(Game.Warhammer3)]
        public void SaveToByteArray_ManyFilesOfDifferentSizes_KeepsEachFilesOwnContentInOrder(Game game)
        {
            var gameInfo = GameInformationDatabase.GetGameById(game);
            var container = PackFileContainer.CreatePackFile("test", game, "test.pack", gameInfo.PackFileVersion);
            var random = new Random(1);
            var contents = new Dictionary<string, byte[]>();
            string[] extensions = ["txt", "wem", "rigid_model_v2"];
            for (var i = 0; i < 300; i++)
            {
                // Large files come just before small ones, so later files are often compressed first
                var size = i % 10;
                if (size == 0)
                    size = 300_000;

                var content = new byte[size];
                random.NextBytes(content.AsSpan(0, content.Length / 2));
                var path = $"folder\\file{i:D3}.{extensions[i % extensions.Length]}";
                contents.Add(path, content);
                container.AddOrUpdateFile(path, new PackFile(Path.GetFileName(path), new MemorySource(content)));
            }

            using var writeMs = new MemoryStream();
            using var writer = new BinaryWriter(writeMs);
            var written = PackFileSerializerWriter.SaveToByteArray("test.pack", container, writer, gameInfo);

            Assert.That(written.Select(x => x.Path), Is.EqualTo(contents.Keys.OrderBy(x => x, PackFileSortHelper.PathComparer)));
            Assert.That(written.Select(x => x.NewSource.Offset), Is.Ordered);

            var loadedPack = LoadFromMemory("test.pack", writeMs.ToArray(), game);
            foreach (var file in contents)
            {
                var source = (PackedFileSource)loadedPack.FindFile(file.Key)!.DataSource;
                Assert.That(source.ReadData(writeMs), Is.EqualTo(file.Value), file.Key);
            }
        }

        [Test]
        public void SaveToByteArray_ReadsEachFileOnceOnTheCallingThread()
        {
            var gameInfo = GameInformationDatabase.GetGameById(Game.Warhammer3);
            var container = PackFileContainer.CreatePackFile("test", gameInfo.Game, "test.pack", gameInfo.PackFileVersion);
            var readingThreads = new List<int>();
            for (var i = 0; i < 100; i++)
                container.AddOrUpdateFile($"file{i}.txt", new PackFile($"file{i}.txt", new RecordingSource(readingThreads)));

            using var writer = new BinaryWriter(new MemoryStream());
            PackFileSerializerWriter.SaveToByteArray("test.pack", container, writer, gameInfo);

            Assert.That(readingThreads, Is.EqualTo(Enumerable.Repeat(Environment.CurrentManagedThreadId, 100)));
        }

        // Handling one could reload a pack that is halfway through being saved
        [Test]
        [Apartment(ApartmentState.STA)]
        public void SaveToByteArray_HandlesNoWindowMessagesUntilItHasFinished()
        {
            const int testMessage = 0x8001;
            var messagesHandled = 0;
            using var window = new HwndSource(new HwndSourceParameters("SaveToByteArray"));
            window.AddHook((IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (message == testMessage)
                    messagesHandled++;
                return IntPtr.Zero;
            });

            var gameInfo = GameInformationDatabase.GetGameById(Game.Warhammer3);
            var container = PackFileContainer.CreatePackFile("test", gameInfo.Game, "test.pack", gameInfo.PackFileVersion);
            var content = new byte[500_000];
            new Random(1).NextBytes(content);
            for (var i = 0; i < 100; i++)
                container.AddOrUpdateFile($"file{i}.txt", new PackFile($"file{i}.txt", new MemorySource(content)));

            var windowHandle = window.Handle;
            using var stopSending = new CancellationTokenSource();
            var sender = new Thread(() =>
            {
                while (stopSending.IsCancellationRequested == false)
                {
                    SendNotifyMessage(windowHandle, testMessage, IntPtr.Zero, IntPtr.Zero);
                    Thread.Sleep(1);
                }
            });
            sender.Start();

            using var writer = new BinaryWriter(new MemoryStream());
            var messagesHandledWhileSaving = 0;
            Dispatcher.CurrentDispatcher.Invoke(() =>
            {
                messagesHandled = 0;
                PackFileSerializerWriter.SaveToByteArray("test.pack", container, writer, gameInfo);
                messagesHandledWhileSaving = messagesHandled;
            });

            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            stopSending.Cancel();
            sender.Join();

            Assert.That(messagesHandledWhileSaving, Is.Zero);
            Assert.That(messagesHandled, Is.GreaterThan(0), "the messages are handled after the save");
        }

        [DllImport("user32.dll")]
        private static extern bool SendNotifyMessage(IntPtr windowHandle, uint message, IntPtr wParam, IntPtr lParam);

        private class RecordingSource(List<int> readingThreads) : IDataSource
        {
            private readonly byte[] _data = Encoding.ASCII.GetBytes("content");

            public long Size => _data.Length;
            public CompressionFormat CompressionFormat => CompressionFormat.None;

            public byte[] ReadData()
            {
                readingThreads.Add(Environment.CurrentManagedThreadId);
                return _data;
            }

            public byte[] PeekData(int size) => _data[..Math.Min(size, _data.Length)];
            public ByteChunk ReadDataAsChunk() => new(_data);
        }

        // Troy only skips the PFH6 subheader when finding the file index of a mod pack with no flags
        [Test]
        public void SaveToByteArray_TroyPfh6PackWithFlag_SavesAsPfh5()
        {
            var gameInfo = GameInformationDatabase.GetGameById(Game.Troy);
            var container = PackFileContainer.CreatePackFile("test", gameInfo.Game, "test.pack", PackFileVersion.PFH6);
            container.Header.ByteMask |= PFHFlags.HAS_INDEX_WITH_TIMESTAMPS;
            container.AddOrUpdateFile("file.txt", PackFile.CreateFromASCII("file.txt", "content"));

            using var writeMs = new MemoryStream();
            using var writer = new BinaryWriter(writeMs);
            PackFileSerializerWriter.SaveToByteArray("troy.pack", container, writer, gameInfo);

            Assert.That(container.Header.Version, Is.EqualTo(PackFileVersion.PFH5));
            Assert.That(System.Text.Encoding.ASCII.GetString(writeMs.ToArray(), 0, 4), Is.EqualTo("PFH5"));
        }

        [TestCase(Game.Warhammer3, "folder//filex.txt", CompressionFormat.Zstd, CompressionFormat.Zstd, false)]
        [TestCase(Game.Warhammer3, "folder//filex.txt", CompressionFormat.Lzma1, CompressionFormat.Zstd, true)]
        [TestCase(Game.Warhammer3, "folder//filex", CompressionFormat.Lz4, CompressionFormat.None, true)]
        [TestCase(Game.Rome2, "folder//filex.txt", CompressionFormat.Lz4, CompressionFormat.None, true)]
        [TestCase(Game.Rome2, "folder//filex.txt", CompressionFormat.None, CompressionFormat.None, false)]
        // Rome 2 cases
        public void DetermineFileCompression(
            Game game,
            string fileName, 
            CompressionFormat currentFileCompression, 
            CompressionFormat expected_Compression, 
            bool expected_deserializeBeforeWrite)
        {
            var gameInfo = GameInformationDatabase.GetGameById(game);

            var res = PackFileSerializerWriter.DetermineFileCompression(gameInfo, fileName, currentFileCompression);
            Assert.That(res.DecompressBeforeSaving, Is.EqualTo(expected_deserializeBeforeWrite));
            Assert.That(res.IntendedCompressionFormat, Is.EqualTo(expected_Compression));
        }

        [Test]
        [TestCase(Game.Rome2, PackFileVersion.PFH4, false)]
        [TestCase(Game.Warhammer3, PackFileVersion.PFH5, true)]
        public void PackFileSerializerWriterTests_GameWithoutCompression(
            Game game,
            PackFileVersion outputPackFileVersion,
            bool expectFileCompression)
        {
            // Arrange
            var gameInfo = GameInformationDatabase.GetGameById(game);
            var expectedFileInfo = new List<(string FilePath, string FileName, int Length, char Content, bool IsCompressable)>
            {
                ("directory\\fileA.txt", "fileA.txt", 512, 'A', true),
                ("directory\\fileB.txt", "fileB.txt", 1024, 'B', true),
                ("directory\\fileC.txt", "fileC.txt", 2048, 'C', true),
                ("directory\\fileD", "fileD", 512, 'D', false),
                ("\"directory\\\\db\\\\TableTest\"", "TableTest", 128, 'E', false),
            };

            // Create packfile with the above files
            var outputContainerName = @"c:\fullpath\to\packfile.pack";
            var container = PackFileContainer.CreatePackFile("test", game, "test.pack", outputPackFileVersion);

            foreach (var fileInfo in expectedFileInfo)
                container.AddOrUpdateFile(fileInfo.FilePath, PackFile.CreateFromASCII(fileInfo.FileName, new string(fileInfo.Content, fileInfo.Length)));

            using var writeMs = new MemoryStream();
            using var writer = new BinaryWriter(writeMs);
            var sourceUpdates = PackFileSerializerWriter.SaveToByteArray(outputContainerName, container, writer, gameInfo);
            var data = writeMs.ToArray();

            // The writer hands back the new sources for the caller to apply once the file is in place,
            // and leaves the container's files reading from where they were
            foreach (var fileInfo in expectedFileInfo)
            {
                var containerFile = container.FindFile(fileInfo.FilePath);
                Assert.That(containerFile, Is.Not.Null);
                Assert.That(containerFile!.DataSource, Is.InstanceOf<MemorySource>());

                var update = sourceUpdates.SingleOrDefault(x => ReferenceEquals(x.PackFile, containerFile));
                Assert.That(update, Is.Not.Null);
                Assert.That(update!.NewSource.Parent.FilePath, Is.EqualTo(outputContainerName));
            }

            //  Load the file and assert
            using var readBackMs = new MemoryStream(data);
            var reader = new BinaryReader(readBackMs);
            var loadedPackFile = PackFileSerializerLoader.Load(outputContainerName, data.LongLength, reader, new CaPackDuplicateFileResolver(), gameInfo.Game);

            for (var i = 0; i < expectedFileInfo.Count; i++)
            {
                var expectedFileInfoInstance = expectedFileInfo[i];
                var packFile = loadedPackFile.FindFile(expectedFileInfoInstance.FilePath.ToLower());
                Assert.That(packFile, Is.Not.Null);

                // Bypass the filesystem lookup and go directly to stream
                var packedSource = packFile!.DataSource as PackedFileSource;
                Assert.That(packedSource, Is.Not.Null);
                var packFileConentet = packedSource!.ReadData(readBackMs);
                var parentName = packedSource.Parent.FilePath;

                // Assert that parent file has been updated correctly
                Assert.That(parentName.ToLower(), Is.EqualTo(outputContainerName.ToLower()));

                // Assert content is correct
                Assert.That(packFileConentet.Length, Is.EqualTo(expectedFileInfoInstance.Length));
                Assert.That(packFileConentet, Is.EqualTo(new string(expectedFileInfoInstance.Content, expectedFileInfoInstance.Length)));

                if (expectedFileInfoInstance.IsCompressable && expectFileCompression)
                {
                    Assert.That(packFile.DataSource.CompressionFormat, Is.Not.EqualTo(CompressionFormat.None));
                    Assert.That(packFile.DataSource.Size, Is.LessThan(expectedFileInfoInstance.Length));
                }
                else
                {
                    Assert.That(packFile.DataSource.CompressionFormat, Is.EqualTo(CompressionFormat.None));
                    Assert.That(packFile.DataSource.Size, Is.EqualTo(expectedFileInfoInstance.Length));
                }
            }

        }

        private const string VerifyPackName = @"c:\fullpath\to\verify.pack";

        private static (MemoryStream Stream, BinaryWriter Writer, IReadOnlyList<PackFileSourceUpdate> Written) WriteSmallPack()
        {
            var container = PackFileServiceTestHelper.CreatePackFile("test", "test.pack", PackFileVersion.PFH5);
            container.AddOrUpdateFile(@"db\units_tables\mymod", PackFile.CreateFromASCII("mymod", new string('D', 300)));
            container.AddOrUpdateFile(@"variantmeshes\unit.rigid_model_v2", PackFile.CreateFromASCII("unit.rigid_model_v2", new string('M', 300)));

            var stream = new MemoryStream();
            var writer = new BinaryWriter(stream);
            var written = PackFileSerializerWriter.SaveToByteArray(VerifyPackName, container, writer, PackFileServiceTestHelper.PackGame);
            return (stream, writer, written);
        }

        [Test]
        public void VerifyWrittenPack_TruncatedOutput_Throws()
        {
            var (stream, writer, written) = WriteSmallPack();
            stream.SetLength(stream.Length - 4);

            Assert.Throws<InvalidDataException>(() => PackFileSerializerWriter.VerifyWrittenPack(VerifyPackName, writer, written, PackFileServiceTestHelper.PackGame.Game));
        }

        [Test]
        public void VerifyWrittenPack_IndexDisagreesWithWrittenData_Throws()
        {
            var (_, writer, written) = WriteSmallPack();
            var first = written[0].NewSource;
            var shifted = written
                .Select((x, i) => i == 0 ? x with { NewSource = new PackedFileSource(first.Parent, first.Offset + 1, first.Size, false, first.IsCompressed, first.CompressionFormat, first.UncompressedSize) } : x)
                .ToList();

            Assert.Throws<InvalidDataException>(() => PackFileSerializerWriter.VerifyWrittenPack(VerifyPackName, writer, shifted, PackFileServiceTestHelper.PackGame.Game));
        }

        [Test]
        public void VerifyWrittenPack_UnchangedOutput_Passes()
        {
            var (_, writer, written) = WriteSmallPack();

            Assert.DoesNotThrow(() => PackFileSerializerWriter.VerifyWrittenPack(VerifyPackName, writer, written, PackFileServiceTestHelper.PackGame.Game));
        }

        [Test]
        public void VerifyWrittenPack_FileDataDiffersFromItsSource_Throws()
        {
            var (stream, writer, written) = WriteSmallPack();
            var bytes = stream.GetBuffer();
            var offset = written[0].NewSource.Offset + written[0].NewSource.Size - 1;
            bytes[offset] ^= 0xFF;

            var exception = Assert.Throws<InvalidDataException>(() => PackFileSerializerWriter.VerifyWrittenPack(VerifyPackName, writer, written, PackFileServiceTestHelper.PackGame.Game));
            Assert.That(exception!.Message, Does.Contain(written[0].Path));
        }

        [Test]
        public void VerifyWrittenPack_FileMissingFromIndex_Throws()
        {
            var (_, writer, written) = WriteSmallPack();
            var withExtra = written.Append(written[0] with { Path = @"variantmeshes\not_written.wsmodel" }).ToList();

            Assert.Throws<InvalidDataException>(() => PackFileSerializerWriter.VerifyWrittenPack(VerifyPackName, writer, withExtra, PackFileServiceTestHelper.PackGame.Game));
        }

        // Writes a pack then parses it by hand, following the layout of the file entries in each version
        [TestCase(PackFileVersion.PFH6)]
        [TestCase(PackFileVersion.PFH7)]
        [TestCase(PackFileVersion.PFH8)]
        public void SaveToByteArray_Pfh6ToPfh8_WritesFileEntriesAndCompressedData(PackFileVersion version)
        {
            var gameInfo = new GameInformation
            {
                Game = Game.Warhammer3,
                DisplayName = "Test game",
                PackFileVersion = version,
                DefaultCompressionFormat = CompressionFormat.Lz4,
                FileTypeCompressionFormats = new() { [CompressionFormat.None] = [".wem"] },
            };

            var files = new Dictionary<string, string>
            {
                ["folder\\file.txt"] = new string('A', 5000),
                ["folder\\file.wem"] = new string('B', 3000),
                ["noextension"] = new string('C', 1000),
            };

            var container = PackFileServiceTestHelper.CreatePackFile("test", "test.pack", version);
            foreach (var (path, content) in files)
                container.AddOrUpdateFile(path, PackFile.CreateFromASCII(Path.GetFileName(path), content));

            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            PackFileSerializerWriter.SaveToByteArray("test.pack", container, writer, gameInfo);
            var bytes = stream.ToArray();

            // The header is the same size in every version
            Assert.That(Encoding.ASCII.GetString(bytes, 0, 4), Is.EqualTo(version.ToString()));
            var referenceIndexSize = BitConverter.ToUInt32(bytes, 12);
            var fileCount = BitConverter.ToUInt32(bytes, 16);
            var fileIndexSize = BitConverter.ToUInt32(bytes, 20);
            Assert.That(fileCount, Is.EqualTo(files.Count));

            var position = 28 + (int)referenceIndexSize;
            var dataOffset = 28L + referenceIndexSize + fileIndexSize;
            for (var i = 0; i < fileCount; i++)
            {
                var size = BitConverter.ToInt32(bytes, position);
                position += 4;

                // We write no alignment or padding
                if (version >= PackFileVersion.PFH7)
                    Assert.That(bytes[position++], Is.EqualTo(0));
                if (version >= PackFileVersion.PFH8)
                {
                    Assert.That(BitConverter.ToUInt16(bytes, position), Is.EqualTo(0));
                    position += 2;
                }

                // From PFH6 this is the compression format ID and the uncompressed size is only there if the file is compressed
                var compressionFormatId = bytes[position++];
                var uncompressedSize = 0u;
                if (compressionFormatId != 0)
                {
                    uncompressedSize = BitConverter.ToUInt32(bytes, position);
                    position += 4;
                }

                var nameEnd = Array.IndexOf(bytes, (byte)0, position);
                var name = Encoding.ASCII.GetString(bytes, position, nameEnd - position);
                position = nameEnd + 1;

                var content = files.Single(x => x.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
                var data = bytes.AsSpan((int)dataOffset, size).ToArray();
                if (name.EndsWith(".wem"))
                {
                    Assert.That(compressionFormatId, Is.EqualTo(0), name);
                    Assert.That(Encoding.ASCII.GetString(data), Is.EqualTo(content), name);
                }
                else
                {
                    Assert.That(compressionFormatId, Is.EqualTo(1), name);
                    Assert.That(uncompressedSize, Is.EqualTo((uint)content.Length), name);

                    // The data is an Lz4 frame that starts straight away, with no uncompressed size in front of it
                    Assert.That(data.Take(6), Is.EqualTo(new byte[] { 0x04, 0x22, 0x4D, 0x18, 0x44, 0x40 }), name);
                    Assert.That(FileCompression.Decompress(data, content.Length, CompressionFormat.Lz4, false), Is.EqualTo(Encoding.ASCII.GetBytes(content)), name);
                }

                dataOffset += size;
            }

            Assert.That(position, Is.EqualTo(28 + referenceIndexSize + fileIndexSize), "The file index ends where the data starts");
            Assert.That(dataOffset, Is.EqualTo(bytes.Length), "The data ends at the end of the file");
        }

        // Reads a pack that was built by hand with the fields the writer does not write: alignment, padding and every compression ID
        [TestCase(PackFileVersion.PFH6)]
        [TestCase(PackFileVersion.PFH7)]
        [TestCase(PackFileVersion.PFH8)]
        public void Load_Pfh6ToPfh8_ReadsAlignmentPaddingAndCompressionFormatIds(PackFileVersion version)
        {
            var plain = Encoding.ASCII.GetBytes("plain data");
            var alignedPlain = Encoding.ASCII.GetBytes("aligned data");
            var zstdContent = Encoding.ASCII.GetBytes(new string('Z', 6000));
            var zstdData = FileCompression.Compress(zstdContent, CompressionFormat.Zstd, false);
            var lz4Content = Encoding.ASCII.GetBytes(new string('L', 6000));
            var lz4Data = FileCompression.Compress(lz4Content, CompressionFormat.Lz4, false);

            // The game decodes every ID other than 0, 1 and 2 as Lzma1. The data is not read so it does not have to be real.
            var lzmaData = new byte[] { 1, 2, 3 };

            (string Name, byte[] Data, uint UncompressedSize, byte CompressionFormatId, byte Alignment, bool PadToPage)[] entries =
            [
                ("a.txt", plain, 0, 0, 0, false),
                ("b.txt", alignedPlain, 0, 0, 16, false),
                ("c.txt", zstdData, (uint)zstdContent.Length, 2, 16, true),
                ("d.txt", lz4Data, (uint)lz4Content.Length, 1, 0, false),
                ("e.txt", lzmaData, 100, 7, 0, false),
            ];

            // Mirrors the game: the data offset is rounded up to the alignment first, then the padding is added to it
            (long Offset, ushort Padding) GetDataPosition(long offset, (string Name, byte[] Data, uint UncompressedSize, byte CompressionFormatId, byte Alignment, bool PadToPage) entry)
            {
                var alignment = version >= PackFileVersion.PFH7 ? entry.Alignment : 0;
                if (alignment != 0)
                    offset = (offset + alignment - 1) / alignment * alignment;

                ushort padding = 0;
                if (version >= PackFileVersion.PFH8 && entry.PadToPage)
                    padding = (ushort)((4096 - offset % 4096) % 4096);

                return (offset + padding, padding);
            }

            byte[] BuildFileIndex(long dataStart)
            {
                using var indexStream = new MemoryStream();
                using var indexWriter = new BinaryWriter(indexStream);
                var offset = dataStart;
                foreach (var entry in entries)
                {
                    var (dataOffset, padding) = GetDataPosition(offset, entry);
                    indexWriter.Write(entry.Data.Length);
                    if (version >= PackFileVersion.PFH7)
                        indexWriter.Write(entry.Alignment);
                    if (version >= PackFileVersion.PFH8)
                        indexWriter.Write(padding);

                    indexWriter.Write(entry.CompressionFormatId);
                    if (entry.CompressionFormatId != 0)
                        indexWriter.Write(entry.UncompressedSize);

                    indexWriter.Write(Encoding.ASCII.GetBytes(entry.Name));
                    indexWriter.Write((byte)0);
                    offset = dataOffset + entry.Data.Length;
                }

                return indexStream.ToArray();
            }

            // The padding depends on where the data starts, which depends on the size of the index
            var fileIndexSize = BuildFileIndex(0).Length;
            var fileIndex = BuildFileIndex(28 + fileIndexSize);

            using var packStream = new MemoryStream();
            using var packWriter = new BinaryWriter(packStream);
            packWriter.Write(Encoding.ASCII.GetBytes(version.ToString()));
            packWriter.Write((int)PackFileCAType.RELEASE);
            packWriter.Write(0u);
            packWriter.Write(0u);
            packWriter.Write((uint)entries.Length);
            packWriter.Write((uint)fileIndexSize);
            packWriter.Write(0u);
            packWriter.Write(fileIndex);

            var expectedOffsets = new List<long>();
            foreach (var entry in entries)
            {
                var (dataOffset, _) = GetDataPosition(packStream.Position, entry);
                packWriter.Write(new byte[dataOffset - packStream.Position]);
                expectedOffsets.Add(dataOffset);
                packWriter.Write(entry.Data);
            }

            var packBytes = packStream.ToArray();
            var loadedPack = LoadFromMemory("test.pack", packBytes, Game.Warhammer3);

            Assert.That(loadedPack.Header.Version, Is.EqualTo(version));
            for (var i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                var source = (PackedFileSource)loadedPack.FindFile(entry.Name)!.DataSource;
                Assert.That(source.Offset, Is.EqualTo(expectedOffsets[i]), entry.Name);
                Assert.That(source.Size, Is.EqualTo(entry.Data.Length), entry.Name);
                Assert.That(source.IsCompressed, Is.EqualTo(entry.CompressionFormatId != 0), entry.Name);
                Assert.That(source.UncompressedSize, Is.EqualTo(entry.UncompressedSize), entry.Name);

                var expectedFormat = entry.CompressionFormatId switch
                {
                    0 => CompressionFormat.None,
                    1 => CompressionFormat.Lz4,
                    2 => CompressionFormat.Zstd,
                    _ => CompressionFormat.Lzma1,
                };
                Assert.That(source.CompressionFormat, Is.EqualTo(expectedFormat), entry.Name);

                // The uncompressed files and the compressed data can be read back from where the offsets say they are
                var storedData = packBytes.AsSpan((int)source.Offset, (int)source.Size).ToArray();
                Assert.That(storedData, Is.EqualTo(entry.Data), entry.Name);
            }

            Assert.That(FileCompression.Decompress(zstdData, zstdContent.Length, CompressionFormat.Zstd, false), Is.EqualTo(zstdContent));
            Assert.That(FileCompression.Decompress(lz4Data, lz4Content.Length, CompressionFormat.Lz4, false), Is.EqualTo(lz4Content));

            // Alignment is from PFH7 and padding from PFH8, and padding comes after the alignment
            var alignedSource = (PackedFileSource)loadedPack.FindFile("b.txt")!.DataSource;
            var paddedSource = (PackedFileSource)loadedPack.FindFile("c.txt")!.DataSource;
            if (version >= PackFileVersion.PFH7)
                Assert.That(alignedSource.Offset % 16, Is.EqualTo(0));
            if (version >= PackFileVersion.PFH8)
                Assert.That(paddedSource.Offset % 4096, Is.EqualTo(0));
        }

        private static PackFileContainer LoadFromMemory(string outputContainerName, byte[] data, Game game)
        {
            using var readMs = new MemoryStream(data);
            using var reader = new BinaryReader(readMs);
            return PackFileSerializerLoader.Load(outputContainerName, data.LongLength, reader, new CaPackDuplicateFileResolver(), game);
        }

        private static void AssertCorruptionDetectionFiles(PackFileContainer loadedPack, Stream? sourceStream = null)
        {
            foreach (var detectionFile in CorruptionDetectionFiles)
            {
                var packFile = loadedPack.FindFile(detectionFile.Path);
                Assert.That(packFile, Is.Not.Null, $"Expected corruption detection file '{detectionFile.Path}'. Loaded files: {string.Join(", ", loadedPack.GetAllFiles().Keys)}");
                var data = sourceStream != null && packFile!.DataSource is PackedFileSource packedFileSource
                    ? packedFileSource.ReadData(sourceStream)
                    : packFile!.DataSource.ReadData();
                Assert.That(System.Text.Encoding.UTF8.GetString(data), Is.EqualTo(detectionFile.Content));
            }
        }
    }
}
