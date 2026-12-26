using AssetEditor.UiCommands;
using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace E2EVerification
{
    // File > Open Project: picking a project's file, and updating a project from before projects had a named file
    public class OpenProjectTests
    {
        private string _folder = null!;
        private Mock<IPackFileService> _packFileService = null!;
        private Mock<IStandardDialogs> _dialogs = null!;
        private IPackFileContainer? _active;

        [SetUp]
        public void Setup()
        {
            _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "OpenProject_" + Guid.NewGuid().ToString("N"))).FullName;
            _active = null;
            _packFileService = new Mock<IPackFileService>();
            _packFileService.Setup(x => x.AddContainer(It.IsAny<IPackFileContainer>(), It.IsAny<bool>())).Returns((IPackFileContainer container, bool _) => container);
            _packFileService.Setup(x => x.SetActiveContainer(It.IsAny<IPackFileContainer>())).Callback((IPackFileContainer? container) => _active = container);
            _dialogs = new Mock<IStandardDialogs>();
        }

        [TearDown]
        public void TearDown()
        {
            (_active as IDisposable)?.Dispose();
            Directory.Delete(_folder, true);
        }

        private string Write(string name, string text = "{}")
        {
            var path = Path.Combine(_folder, name);
            File.WriteAllText(path, text);
            return path;
        }

        private string UpdatedPath => AssetEditorProjectFileService.GetDefaultPath(_folder);

        private void Pick(string path)
        {
            _dialogs.Setup(x => x.ShowSystemOpenFileDialog(It.IsAny<bool>(), It.IsAny<string>())).Returns(new SystemOpenFileDialogResult(true, [path]));
            var fileSystem = new FileSystemAccess();
            var localization = new LocalizationManager();
            var factory = new SystemFolderContainerFactory(fileSystem, () => new Mock<IFileSystemWatcher>().Object, new ApplicationSettingsService(Game.Warhammer3), _dialogs.Object, localization);
            new OpenProjectCommand(_packFileService.Object, factory, _dialogs.Object, new AssetEditorProjectFileService(fileSystem), fileSystem, localization).Execute();
        }

        private void VerifyErrors(Times times) => _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), times);

        [Test]
        public void Picking_a_project_file_opens_its_folder()
        {
            Pick(Write("my_mod.aeproj"));

            Assert.That(_active?.SystemFilePath, Is.EqualTo(_folder));
            Assert.That(_active?.Name, Is.EqualTo("my_mod"));
            VerifyErrors(Times.Never());
        }

        [Test]
        public void Another_kind_of_file_is_refused()
        {
            Write("my_mod.aeproj");
            Pick(Write("notes.txt"));

            Assert.That(_active, Is.Null);
            VerifyErrors(Times.Once());
        }

        [Test]
        public void Of_two_project_files_the_one_picked_is_opened()
        {
            Write("a.aeproj");
            Pick(Write("b.aeproj"));

            Assert.That(_active?.Name, Is.EqualTo("b"));
            VerifyErrors(Times.Never());
        }

        // Updating it would write over the new one
        [Test]
        public void An_old_file_beside_a_new_one_opens_the_new_one()
        {
            var newPath = Write("my_mod.aeproj", """{ "OutputPath": "c:\\out\\new.pack" }""");
            var oldPath = Write("aeproject.json", """{ "SaveLocationPath": "c:\\out\\old.pack" }""");
            Pick(oldPath);

            Assert.That(_active?.PackFileSettings.OutputPath, Is.EqualTo(@"c:\out\new.pack"));
            Assert.That(Directory.GetFiles(_folder), Is.EquivalentTo(new[] { newPath, oldPath }));
            VerifyErrors(Times.Never());
        }

        [Test]
        public void A_project_from_a_newer_AssetEditor_is_refused()
        {
            Pick(Write("my_mod.aeproj", """{ "Version": 999 }"""));

            Assert.That(_active, Is.Null);
            VerifyErrors(Times.Once());
        }

        [Test]
        public void An_old_project_whose_file_is_damaged_is_not_opened()
        {
            var path = Write("aeproject.json", "not json");

            Pick(path);

            Assert.That(_active, Is.Null);
            Assert.That(Directory.GetFiles(_folder), Is.EqualTo(new[] { path }));
            VerifyErrors(Times.Once());
        }

        [Test]
        public void An_old_project_is_updated_without_asking()
        {
            var oldPath = Write("aeproject.json", """{ "SaveLocationPath": "c:\\out\\old.pack" }""");

            Pick(oldPath);

            Assert.That(_active?.PackFileSettings.OutputPath, Is.EqualTo(@"c:\out\old.pack"));
            Assert.That(Directory.GetFiles(_folder), Is.EquivalentTo(new[] { UpdatedPath, oldPath }));
            VerifyErrors(Times.Never());
            _dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void An_old_project_whose_file_cannot_be_read_is_not_opened()
        {
            var path = Write("aeproject.json");

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                Pick(path);

            Assert.That(_active, Is.Null);
            Assert.That(Directory.GetFiles(_folder), Is.EqualTo(new[] { path }));
            VerifyErrors(Times.Once());
        }
    }
}
