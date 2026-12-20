using AssetEditor.UiCommands;
using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // Opening a pack for direct editing, and making a new one: each is a temporary project, which opening writes into
    // the temporary folder and never into the pack.
    public class DirectPackEditingTests
    {
        private string _dataDir = null!;
        private string _packPath = null!;
        private ApplicationSettingsService _settings = null!;
        private Mock<IPackFileService> _packFileService = null!;
        private Mock<IPackFileContainerLoader> _loader = null!;
        private Mock<IStandardDialogs> _dialogs = null!;
        private PackEditingContainerFactory _factory = null!;
        private IPackFileContainer? _added;

        [SetUp]
        public void Setup()
        {
            _dataDir = Path.Combine(Path.GetTempPath(), "DirectPackEditing_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dataDir);
            _packPath = Path.Combine(_dataDir, "mymod.pack");
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { [@"db\units.tsv"] = "units" });

            _settings = new ApplicationSettingsService(Game.Warhammer3);
            _settings.CurrentSettings.EnableDirectPackEditing = true;
            _packFileService = new Mock<IPackFileService>();
            _packFileService.Setup(x => x.AddContainer(It.IsAny<IPackFileContainer>(), It.IsAny<bool>()))
                .Returns((IPackFileContainer container, bool _) => _added = container);
            _loader = new Mock<IPackFileContainerLoader>();
            _dialogs = new Mock<IStandardDialogs>();
            var fileSystem = new FileSystemAccess();
            _factory = new PackEditingContainerFactory(fileSystem, new PackExportService(fileSystem), new AssetEditorProjectFileService(fileSystem), _settings, _dialogs.Object, new LocalizationManager())
            {
                Root = Path.Combine(_dataDir, "Temp")
            };
        }

        [TearDown]
        public void TearDown()
        {
            _factory.Dispose();
            if (Directory.Exists(_dataDir))
                Directory.Delete(_dataDir, true);
        }

        private OpenPackForEditingCommand CreateOpenCommand() => new(_packFileService.Object, _loader.Object, _factory, _dialogs.Object, _settings, new LocalizationManager());

        private CreateNewPackCommand CreateNewCommand() => new(_packFileService.Object, _factory, _dialogs.Object, _settings, new LocalizationManager());

        private void LoaderLoadsThePack() =>
            _loader.Setup(x => x.CreateFromPackFile(PackFileContainerType.Normal, _packPath, false)).Returns(() => PackOnDisk.Load(_packPath));

        private Mock<IPackFileContainer> LoaderReturnsReadOnly()
        {
            var container = new Mock<IPackFileContainer>();
            container.SetupGet(x => x.IsReadOnly).Returns(true);
            _loader.Setup(x => x.CreateFromPackFile(PackFileContainerType.Normal, _packPath, false)).Returns(container.Object);
            return container;
        }

        [Test]
        public void Open_EditablePack_AddsTheTemporaryProjectAsThePack_LeavesThePackAlone()
        {
            LoaderLoadsThePack();
            var packBytes = File.ReadAllBytes(_packPath);

            CreateOpenCommand().Open(_packPath);

            _packFileService.Verify(x => x.AddContainer(It.IsAny<PackEditingContainer>(), true), Times.Once);
            var pack = (PackEditingContainer)_added!;
            Assert.That(pack.SystemFilePath, Is.EqualTo(_packPath));
            Assert.That(pack.ContainerType, Is.EqualTo(PackFileContainerType.Normal));
            Assert.That(File.ReadAllText(Path.Combine(pack.FolderPath, @"db\units.tsv")), Is.EqualTo("units"));
            Assert.That(pack.FolderPath, Does.StartWith(_factory.Root));
            Assert.That(File.ReadAllBytes(_packPath), Is.EqualTo(packBytes));
        }

        [Test]
        public void Open_DirectEditingOff_DoesNothing()
        {
            _settings.CurrentSettings.EnableDirectPackEditing = false;

            CreateOpenCommand().Open(_packPath);

            _loader.VerifyNoOtherCalls();
            _packFileService.Verify(x => x.AddContainer(It.IsAny<IPackFileContainer>(), It.IsAny<bool>()), Times.Never);
        }

        [Test]
        public void Open_AlreadyOpen_NotLoadedAgain()
        {
            _packFileService.Setup(x => x.IsPackFileLoaded(_packPath)).Returns(true);

            CreateOpenCommand().Open(_packPath);

            _loader.VerifyNoOtherCalls();
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void Open_PackNoLongerExists_SaysSo_AddsNothing()
        {
            File.Delete(_packPath);

            CreateOpenCommand().Open(_packPath);

            _loader.VerifyNoOtherCalls();
            _packFileService.Verify(x => x.AddContainer(It.IsAny<IPackFileContainer>(), It.IsAny<bool>()), Times.Never);
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void Open_LoaderMadeItReadOnly_AddsItReadOnly_UnpacksNothing()
        {
            var container = LoaderReturnsReadOnly();

            CreateOpenCommand().Open(_packPath);

            _packFileService.Verify(x => x.AddContainer(container.Object, false), Times.Once);
            Assert.That(Directory.Exists(_factory.Root), Is.False);
        }

        [Test]
        public void Open_AFileAFolderCantHold_IsLeftOut_AndTheUserIsTold()
        {
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { ["models"] = "file", [@"models\inner.dds"] = "file in a folder of the same name" });
            LoaderLoadsThePack();

            CreateOpenCommand().Open(_packPath);

            var pack = (PackEditingContainer)_added!;
            Assert.That(pack.IsReadOnly, Is.False);
            Assert.That(pack.GetAllFiles().Keys, Is.EquivalentTo(new[] { @"models\inner.dds" }));
            Assert.That(pack.LeftOutPaths, Is.EqualTo(new[] { "models" }));
            _dialogs.Verify(x => x.ShowDialogBox("PackEditing.LeftOut", "PackEditing.LeftOutTitle"), Times.Once);
        }

        [Test]
        public void Open_Refused_ReleasesTheFolder()
        {
            LoaderLoadsThePack();
            _packFileService.Setup(x => x.AddContainer(It.IsAny<IPackFileContainer>(), It.IsAny<bool>())).Returns((IPackFileContainer?)null);

            CreateOpenCommand().Open(_packPath);

            Assert.That(Directory.EnumerateDirectories(_factory.Root).Select(PackEditingFolder.IsInUse), Is.All.False);
        }

        [Test]
        public void New_MakesAnEmptyPackWithoutAFile()
        {
            _dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(true, "mynewmod.pack"));

            CreateNewCommand().Execute();

            _packFileService.Verify(x => x.AddContainer(It.IsAny<PackEditingContainer>(), true), Times.Once);
            Assert.That(_added!.Name, Is.EqualTo("mynewmod"));
            Assert.That(_added.SystemFilePath, Is.Null);
            Assert.That(_added.GetFileCount(), Is.Zero);
        }

        [TestCase("")]
        [TestCase("my:mod")]
        [TestCase("con")]
        public void New_NameThatCantBeAFolder_SaysSo_MakesNothing(string name)
        {
            _dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(true, name));

            CreateNewCommand().Execute();

            _packFileService.Verify(x => x.AddContainer(It.IsAny<IPackFileContainer>(), It.IsAny<bool>()), Times.Never);
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }
    }
}
