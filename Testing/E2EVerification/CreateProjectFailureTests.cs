using AssetEditor.UiCommands;
using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // A project that can't be written, such as in a folder the user has no access to, gets a message and isn't opened
    public class CreateProjectFailureTests
    {
        private string _file = null!;
        private NewProjectDetails _project = null!;
        private Mock<ISystemFolderContainerFactory> _factory = null!;
        private Mock<IStandardDialogs> _dialogs = null!;

        [SetUp]
        public void Setup()
        {
            // No folder can be made inside a file
            _file = Path.GetTempFileName();
            var fileSystem = new FileSystemAccess();
            _project = new NewProjectDetails(new AssetEditorProjectFileService(fileSystem), fileSystem) { Name = "my_mod", Location = _file };
            _factory = new Mock<ISystemFolderContainerFactory>();
            _dialogs = new Mock<IStandardDialogs>();
        }

        [TearDown]
        public void TearDown() => File.Delete(_file);

        [Test]
        public void New_project()
        {
            var fileSystem = new FileSystemAccess();
            var command = new CreateNewProjectCommand(new Mock<IPackFileService>().Object, _factory.Object, _dialogs.Object, new AssetEditorProjectFileService(fileSystem), fileSystem, new LocalizationManager());

            command.Create(_project);

            VerifyMessage();
        }

        [Test]
        public void New_project_from_a_packfile()
        {
            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.AddContainer(It.IsAny<IPackFileContainer>(), It.IsAny<bool>())).Returns((IPackFileContainer container, bool _) => container);
            var pack = InMemoryPack.AddAsIfOpenedFrom(packFileService.Object, "pack", "pack.pack");
            var loader = new Mock<IPackFileContainerLoader>();
            loader.Setup(x => x.CreateFromPackFile(It.IsAny<PackFileContainerType>(), It.IsAny<string>(), It.IsAny<bool>())).Returns(pack);
            var fileSystem = new FileSystemAccess();
            var command = new ImportPackAsAsProjectCommand(packFileService.Object, loader.Object, _factory.Object, _dialogs.Object, new AssetEditorProjectFileService(fileSystem), fileSystem, new PackExportService(fileSystem), new LocalizationManager());

            command.Create(_project);

            VerifyMessage();
        }

        private void VerifyMessage()
        {
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            _factory.Verify(x => x.Create(It.IsAny<string>()), Times.Never);
        }
    }
}
