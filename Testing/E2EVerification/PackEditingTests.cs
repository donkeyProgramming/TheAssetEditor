using AssetEditor.UiCommands;
using Moq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Ui.BaseDialogs.PackFileTree;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // Opening a pack for direct editing, and making a new one: each is a temporary project, which opening writes into
    // the temporary folder and never into the pack.
    public class PackEditingTests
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
            _dataDir = Path.Combine(Path.GetTempPath(), "PackEditing_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dataDir);
            _packPath = Path.Combine(_dataDir, "mymod.pack");
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { [@"db\units.tsv"] = "units" });

            _settings = new ApplicationSettingsService(Game.Warhammer3);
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

        private OpenPackForEditingCommand CreateOpenCommand() => new(_packFileService.Object, _loader.Object, _factory, _dialogs.Object, new LocalizationManager());

        private void OpenForEditing()
        {
            var command = CreateOpenCommand();
            command.Configure(_packPath);
            command.Execute();
        }

        private CreateNewPackCommand CreateNewCommand() => new(_packFileService.Object, _factory, _dialogs.Object, new LocalizationManager());

        // The factory hands out the command for opening a pack for editing, configured as the caller asks
        private Mock<IUiCommandFactory> CreateUiCommandFactory()
        {
            var uiCommandFactory = new Mock<IUiCommandFactory>();
            uiCommandFactory.Setup(x => x.Create(It.IsAny<Action<OpenPackForEditingCommand>?>())).Returns((Action<OpenPackForEditingCommand>? configure) =>
            {
                var command = CreateOpenCommand();
                configure?.Invoke(command);
                return command;
            });
            return uiCommandFactory;
        }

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

            OpenForEditing();

            _packFileService.Verify(x => x.AddContainer(It.IsAny<PackEditingContainer>(), true), Times.Once);
            var pack = (PackEditingContainer)_added!;
            Assert.That(pack.SystemFilePath, Is.EqualTo(_packPath));
            Assert.That(pack.ContainerType, Is.EqualTo(PackFileContainerType.Normal));
            Assert.That(File.ReadAllText(Path.Combine(pack.FolderPath, @"db\units.tsv")), Is.EqualTo("units"));
            Assert.That(pack.FolderPath, Does.StartWith(_factory.Root));
            Assert.That(File.ReadAllBytes(_packPath), Is.EqualTo(packBytes));
        }

        [Test]
        public void Open_GamePack_OpensItReadOnlyAndSaysWhy()
        {
            var container = new Mock<IPackFileContainer>().Object;
            _loader.Setup(x => x.IsCaPack(_packPath)).Returns(true);
            _loader.Setup(x => x.CreateFromPackFile(PackFileContainerType.Normal, _packPath, true)).Returns(container);

            OpenForEditing();

            _packFileService.Verify(x => x.AddContainer(container, false), Times.Once);
            _loader.Verify(x => x.CreateFromPackFile(PackFileContainerType.Normal, _packPath, false), Times.Never);
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void OpenPack_AlwaysEditPacksDirectly_OpensItForEditing()
        {
            LoaderLoadsThePack();
            _settings.CurrentSettings.AlwaysEditPacksDirectly = true;

            new OpenPackCommand(CreateUiCommandFactory().Object, _dialogs.Object, _loader.Object, _settings).Open(_packPath);

            _packFileService.Verify(x => x.AddContainer(It.IsAny<PackEditingContainer>(), true), Times.Once);
        }

        [Test]
        public void Open_AlreadyOpen_NotLoadedAgain()
        {
            _packFileService.Setup(x => x.IsPackFileLoaded(_packPath)).Returns(true);

            OpenForEditing();

            _loader.VerifyNoOtherCalls();
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void Open_PackNoLongerExists_SaysSo_AddsNothing()
        {
            File.Delete(_packPath);

            OpenForEditing();

            _loader.VerifyNoOtherCalls();
            _packFileService.Verify(x => x.AddContainer(It.IsAny<IPackFileContainer>(), It.IsAny<bool>()), Times.Never);
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void Open_LoaderMadeItReadOnly_AddsItReadOnly_UnpacksNothing()
        {
            var container = LoaderReturnsReadOnly();

            OpenForEditing();

            _packFileService.Verify(x => x.AddContainer(container.Object, false), Times.Once);
            Assert.That(Directory.Exists(_factory.Root), Is.False);
        }

        [Test]
        public void Open_AFileAFolderCantHold_IsLeftOut_AndTheUserIsTold()
        {
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { ["models"] = "file", [@"models\inner.dds"] = "file in a folder of the same name" });
            LoaderLoadsThePack();

            OpenForEditing();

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

            OpenForEditing();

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

        private Mock<IPackFileContainer> OpenReadOnly(bool isCaPackFile = false, PackFileContainerType containerType = PackFileContainerType.Normal)
        {
            var container = new Mock<IPackFileContainer>();
            container.SetupGet(x => x.Name).Returns("mymod");
            container.SetupGet(x => x.IsReadOnly).Returns(true);
            container.SetupGet(x => x.IsCaPackFile).Returns(isCaPackFile);
            container.SetupGet(x => x.ContainerType).Returns(containerType);
            container.SetupGet(x => x.SystemFilePath).Returns(_packPath);
            return container;
        }

        private SetPackAsEditableCommand CreateSetPackAsEditableCommand()
        {
            return new SetPackAsEditableCommand(_packFileService.Object, _loader.Object, CreateUiCommandFactory().Object, new LocalizationManager());
        }

        [Test]
        public void SetAsEditable_OfferedOnAReadOnlyModPack()
        {
            var root = new RootTreeNode("mymod", OpenReadOnly().Object);

            Assert.That(CreateSetPackAsEditableCommand().ShouldAdd(root), Is.True);
        }

        [Test]
        public void SetAsEditable_NotOfferedOnAGamePack()
        {
            var root = new RootTreeNode("mymod", OpenReadOnly(isCaPackFile: true).Object);

            Assert.That(CreateSetPackAsEditableCommand().ShouldAdd(root), Is.False);
        }

        [Test]
        public void SetAsEditable_NotOfferedOnAPackTheGameManifestLists()
        {
            _loader.Setup(x => x.IsCaPack(_packPath)).Returns(true);
            var root = new RootTreeNode("mymod", OpenReadOnly().Object);

            Assert.That(CreateSetPackAsEditableCommand().ShouldAdd(root), Is.False);
        }

        [Test]
        public void SetAsEditable_NotOfferedOnAPackAlreadyEditable()
        {
            var container = OpenReadOnly();
            container.SetupGet(x => x.IsReadOnly).Returns(false);
            var root = new RootTreeNode("mymod", container.Object);

            Assert.That(CreateSetPackAsEditableCommand().ShouldAdd(root), Is.False);
        }

        [Test]
        public void SetAsEditable_NotOfferedOnAProject()
        {
            var root = new RootTreeNode("mymod", OpenReadOnly(containerType: PackFileContainerType.SystemFolder).Object);

            Assert.That(CreateSetPackAsEditableCommand().ShouldAdd(root), Is.False);
        }

        [Test]
        public void SetAsEditable_NotOfferedOnAFolder()
        {
            var root = new RootTreeNode("mymod", OpenReadOnly().Object);
            var folder = new TreeNode("db", NodeType.Directory, root);
            root.AddChild(folder);

            Assert.That(CreateSetPackAsEditableCommand().ShouldAdd(folder), Is.False);
        }

        private SetPackAsReadOnlyCommand CreateSetPackAsReadOnlyCommand()
        {
            var uiCommandFactory = new Mock<IUiCommandFactory>();
            uiCommandFactory.Setup(x => x.Create(It.IsAny<Action<ImportReferencePackCommand>?>())).Returns((Action<ImportReferencePackCommand>? configure) =>
            {
                var command = new ImportReferencePackCommand(_packFileService.Object, _loader.Object, _dialogs.Object, new LocalizationManager());
                configure?.Invoke(command);
                return command;
            });
            return new SetPackAsReadOnlyCommand(_packFileService.Object, uiCommandFactory.Object, new LocalizationManager());
        }

        private Mock<IPackFileContainer> OpenEditable()
        {
            var container = OpenReadOnly();
            container.SetupGet(x => x.IsReadOnly).Returns(false);
            return container;
        }

        [Test]
        public void SetAsReadOnly_OfferedOnAPackBeingEditedDirectly()
        {
            Assert.That(CreateSetPackAsReadOnlyCommand().ShouldAdd(new RootTreeNode("mymod", OpenEditable().Object)), Is.True);
        }

        [Test]
        public void SetAsReadOnly_NotOfferedOnAReadOnlyPack()
        {
            Assert.That(CreateSetPackAsReadOnlyCommand().ShouldAdd(new RootTreeNode("mymod", OpenReadOnly().Object)), Is.False);
        }

        [Test]
        public void SetAsReadOnly_NotOfferedOnANewPackWithoutAFile()
        {
            var container = OpenEditable();
            container.SetupGet(x => x.SystemFilePath).Returns((string)null!);

            Assert.That(CreateSetPackAsReadOnlyCommand().ShouldAdd(new RootTreeNode("mymod", container.Object)), Is.False);
        }

        [Test]
        public void SetAsReadOnly_NotOfferedOnAProject()
        {
            var container = OpenEditable();
            container.SetupGet(x => x.ContainerType).Returns(PackFileContainerType.SystemFolder);

            Assert.That(CreateSetPackAsReadOnlyCommand().ShouldAdd(new RootTreeNode("mymod", container.Object)), Is.False);
        }

        [Test]
        public void SetAsReadOnly_ClosesThePack_OpensItReadOnly()
        {
            var readOnly = new Mock<IPackFileContainer>().Object;
            _loader.Setup(x => x.CreateFromPackFile(PackFileContainerType.Normal, _packPath, true)).Returns(readOnly);
            var container = OpenEditable();
            var command = CreateSetPackAsReadOnlyCommand();
            command.Configure(new RootTreeNode("mymod", container.Object));

            command.Execute();

            _packFileService.Verify(x => x.UnloadPackContainer(container.Object), Times.Once);
            _packFileService.Verify(x => x.AddContainer(readOnly, false), Times.Once);
        }

        [Test]
        public void SetAsReadOnly_KeptOpenWhenTheUserCancels_OpensNothing()
        {
            var container = OpenEditable();
            _packFileService.Setup(x => x.IsPackFileLoaded(_packPath)).Returns(true);
            var command = CreateSetPackAsReadOnlyCommand();
            command.Configure(new RootTreeNode("mymod", container.Object));

            command.Execute();

            _loader.VerifyNoOtherCalls();
            _packFileService.Verify(x => x.AddContainer(It.IsAny<IPackFileContainer>(), It.IsAny<bool>()), Times.Never);
        }

        private CreateProjectFromPackCommand CreateProjectFromPackCommand() => new(CreateUiCommandFactory().Object, new LocalizationManager());

        [TestCase(true)]
        [TestCase(false)]
        public void CreateProjectFromPack_OfferedOnAnOpenPack(bool isReadOnly)
        {
            var container = OpenReadOnly();
            container.SetupGet(x => x.IsReadOnly).Returns(isReadOnly);

            Assert.That(CreateProjectFromPackCommand().ShouldAdd(new RootTreeNode("mymod", container.Object)), Is.True);
        }

        [Test]
        public void CreateProjectFromPack_NotOfferedOnTheGameFiles()
        {
            Assert.That(CreateProjectFromPackCommand().ShouldAdd(new RootTreeNode("mymod", OpenReadOnly(isCaPackFile: true).Object)), Is.False);
        }

        [Test]
        public void CreateProjectFromPack_NotOfferedOnAProject()
        {
            Assert.That(CreateProjectFromPackCommand().ShouldAdd(new RootTreeNode("mymod", OpenReadOnly(containerType: PackFileContainerType.SystemFolder).Object)), Is.False);
        }

        [Test]
        public void CreateProjectFromPack_NotOfferedOnANewPackWithoutAFile()
        {
            var container = OpenReadOnly();
            container.SetupGet(x => x.SystemFilePath).Returns((string)null!);

            Assert.That(CreateProjectFromPackCommand().ShouldAdd(new RootTreeNode("mymod", container.Object)), Is.False);
        }

        [Test]
        public void CreateProjectFromPack_NotOfferedOnAFolder()
        {
            var root = new RootTreeNode("mymod", OpenReadOnly().Object);
            var folder = new TreeNode("db", NodeType.Directory, root);
            root.AddChild(folder);

            Assert.That(CreateProjectFromPackCommand().ShouldAdd(folder), Is.False);
        }

        [Test]
        public void SetAsEditable_ClosesTheReadOnlyPack_OpensItForEditing()
        {
            LoaderLoadsThePack();
            var container = OpenReadOnly();
            var command = CreateSetPackAsEditableCommand();
            command.Configure(new RootTreeNode("mymod", container.Object));

            command.Execute();

            _packFileService.Verify(x => x.UnloadPackContainer(container.Object), Times.Once);
            _packFileService.Verify(x => x.AddContainer(It.IsAny<PackEditingContainer>(), true), Times.Once);
        }

        [Test]
        public void SetAsEditable_KeptOpenWhenTheUserKeepsItsFiles_OpensNothing()
        {
            var container = OpenReadOnly();
            _packFileService.Setup(x => x.IsPackFileLoaded(_packPath)).Returns(true);
            var command = CreateSetPackAsEditableCommand();
            command.Configure(new RootTreeNode("mymod", container.Object));

            command.Execute();

            _loader.VerifyNoOtherCalls();
            _packFileService.Verify(x => x.AddContainer(It.IsAny<IPackFileContainer>(), It.IsAny<bool>()), Times.Never);
        }
    }
}
