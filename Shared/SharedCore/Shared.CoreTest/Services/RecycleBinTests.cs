using Shared.Core.Services;

namespace Shared.CoreTest.Services
{
    // As the File Explorer uses it
    [Apartment(ApartmentState.STA)]
    internal class RecycleBinTests
    {
        private readonly FileSystemAccess _fileSystem = new();
        private string _folder = null!;

        [SetUp]
        public void Setup()
        {
            _folder = Path.Combine(Path.GetTempPath(), "AssetEditorRecycleBinTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_folder, true);

        private RecycledItem Recycle(string path)
        {
            try
            {
                return _fileSystem.MoveToRecycleBin(path);
            }
            catch (IOException exception)
            {
                Assert.Ignore($"There is no Recycle Bin here: {exception.Message}");
                throw;
            }
        }

        [Test]
        public void A_file_and_a_folder_can_be_restored()
        {
            var file = Path.Combine(_folder, "sword é.txt");
            File.WriteAllText(file, "sword");
            var folder = Path.Combine(_folder, "units");
            Directory.CreateDirectory(Path.Combine(folder, "empty"));
            File.WriteAllText(Path.Combine(folder, "axe.txt"), "axe");

            var recycledFile = Recycle(file);
            var recycledFolder = Recycle(folder);
            Assert.That((File.Exists(file), Directory.Exists(folder)), Is.EqualTo((false, false)));

            _fileSystem.RestoreFromRecycleBin(recycledFile);
            _fileSystem.RestoreFromRecycleBin(recycledFolder);

            Assert.That(File.ReadAllText(file), Is.EqualTo("sword"));
            Assert.That(File.ReadAllText(Path.Combine(folder, "axe.txt")), Is.EqualTo("axe"));
            Assert.That(Directory.Exists(Path.Combine(folder, "empty")), Is.True);
            Assert.Throws<FileNotFoundException>(() => _fileSystem.RestoreFromRecycleBin(recycledFile));
        }

        [Test]
        public void Capitals_are_kept_when_the_path_is_in_lower_case()
        {
            var folder = Path.Combine(_folder, "Units");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Sword.DDS"), "sword");

            _fileSystem.RestoreFromRecycleBin(Recycle(Path.Combine(_folder, "units", "sword.dds")));
            _fileSystem.RestoreFromRecycleBin(Recycle(Path.Combine(_folder, "units")));

            Assert.That(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories), Is.EqualTo(new[] { Path.Combine(folder, "Sword.DDS") }));
        }

        [Test]
        public void Restoring_never_replaces_a_file()
        {
            var file = Path.Combine(_folder, "sword.txt");
            File.WriteAllText(file, "old");
            var recycledFile = Recycle(file);
            File.WriteAllText(file, "new");

            Assert.Throws<IOException>(() => _fileSystem.RestoreFromRecycleBin(recycledFile));
            Assert.That(File.ReadAllText(file), Is.EqualTo("new"));

            File.Delete(file);
            _fileSystem.RestoreFromRecycleBin(recycledFile);
            Assert.That(File.ReadAllText(file), Is.EqualTo("old"));
        }
    }
}
