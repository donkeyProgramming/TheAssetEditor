using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.TestUtility;
using Test.TestingUtility.TestUtility;

namespace Shared.CoreTest.PackFiles.Utility
{
    // Saving the active pack, Save As for packs and building projects' packs, as the File menu does them
    class PackSaveServiceTests
    {
        static readonly string PackPath = Path.Combine(Path.GetTempPath(), "mymod.pack");
        static readonly string SavedAsPath = Path.Combine(Path.GetTempPath(), "saved.pack");

        Mock<IPackFileService> _packFileService = null!;
        Mock<IStandardDialogs> _dialogs = null!;

        [SetUp]
        public void Setup()
        {
            _packFileService = new Mock<IPackFileService>();
            _dialogs = new Mock<IStandardDialogs>();
            _dialogs.Setup(x => x.ShowWaitCursor()).Returns(new Mock<IWaitCursor>().Object);
        }

        PackSaveService Create(IPackFileContainer? active)
        {
            _packFileService.Setup(x => x.GetEditablePack()).Returns(active);
            return new PackSaveService(_packFileService.Object, _dialogs.Object, PackFileServiceTestHelper.CreateSettings(), new LocalizationManager(), MockScopedLogger.Create());
        }

        static IPackFileContainer Pack(string? systemFilePath = null)
        {
            var container = new Mock<IPackFileContainer>();
            container.SetupGet(x => x.Name).Returns("mymod");
            container.SetupGet(x => x.SystemFilePath).Returns(systemFilePath ?? PackPath);
            container.SetupGet(x => x.ContainerType).Returns(PackFileContainerType.Normal);
            container.SetupGet(x => x.PackFileSettings).Returns(new PackFileSettings());
            return container.Object;
        }

        static IPackFileContainer Project(string name = "project")
        {
            var container = new Mock<IPackFileContainer>();
            container.SetupGet(x => x.Name).Returns(name);
            container.SetupGet(x => x.SystemFilePath).Returns(Path.Combine(Path.GetTempPath(), name));
            container.SetupGet(x => x.ContainerType).Returns(PackFileContainerType.SystemFolder);
            container.SetupGet(x => x.PackFileSettings).Returns(new PackFileSettings { SaveLocationPath = OutputPath(name) });
            return container.Object;
        }

        static string OutputPath(string projectName) => Path.Combine(Path.GetTempPath(), projectName + ".pack");

        void AnswerSaveDialog(bool result, string? filePath) => _dialogs
            .Setup(x => x.ShowSystemSaveFileDialog(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns(new SystemSaveFileDialogResult(result, filePath));

        void VerifyNothingSaved() => _packFileService.Verify(x => x.SavePackContainer(It.IsAny<IPackFileContainer>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);

        [Test]
        public void The_active_pack_and_project_are_told_apart()
        {
            var pack = Pack();
            var project = Project();

            Assert.That((Create(pack).ActivePack, Create(pack).ActiveProject), Is.EqualTo((pack, (IPackFileContainer?)null)));
            Assert.That((Create(project).ActivePack, Create(project).ActiveProject), Is.EqualTo(((IPackFileContainer?)null, project)));
            Assert.That((Create(null).ActivePack, Create(null).ActiveProject), Is.EqualTo(((IPackFileContainer?)null, (IPackFileContainer?)null)));
        }

        [Test]
        public void Only_a_pack_with_unsaved_changes_has_something_to_save()
        {
            var pack = Pack();
            var service = Create(pack);

            Assert.That(service.HasUnsavedChanges(pack), Is.False);
            _packFileService.Setup(x => x.HasUnsavedChanges(pack)).Returns(true);
            Assert.That(service.HasUnsavedChanges(pack), Is.True);
            Assert.That(service.HasUnsavedChanges(null), Is.False);
        }

        [Test]
        public void SaveActivePack_saves_the_active_pack_where_it_came_from()
        {
            var pack = Pack();

            Create(pack).SaveActivePack();

            _packFileService.Verify(x => x.SavePackContainer(pack, PackPath, It.IsAny<bool>()), Times.Once);
        }

        [Test]
        public void SaveActivePack_saves_nothing_without_an_active_pack()
        {
            Create(null).SaveActivePack();
            Create(Project()).SaveActivePack();

            VerifyNothingSaved();
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void SaveActivePackAs_saves_to_the_file_picked_without_a_backup()
        {
            var pack = Pack();
            AnswerSaveDialog(true, SavedAsPath);

            Create(pack).SaveActivePackAs();

            _packFileService.Verify(x => x.SavePackContainer(pack, SavedAsPath, false), Times.Once);
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void SaveActivePackAs_saves_nothing_when_cancelled_or_without_an_active_pack()
        {
            AnswerSaveDialog(false, null);

            Create(Pack()).SaveActivePackAs();
            Create(Project()).SaveActivePackAs();

            VerifyNothingSaved();
            _dialogs.Verify(x => x.ShowSystemSaveFileDialog(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void SaveAs_to_a_folder_that_doesnt_exist_says_so_and_saves_nothing()
        {
            AnswerSaveDialog(true, Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "saved.pack"));

            Create(null).SaveAs(Pack());

            VerifyNothingSaved();
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void SaveAs_that_fails_shows_the_error()
        {
            var pack = Pack();
            AnswerSaveDialog(true, SavedAsPath);
            _packFileService.Setup(x => x.SavePackContainer(pack, SavedAsPath, false)).Throws(new IOException("disk full"));

            Create(null).SaveAs(pack);

            _dialogs.Verify(x => x.ShowDialogBox(It.Is<string>(m => m.Contains("disk full")), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void BuildPackForActiveProject_builds_its_pack_where_the_project_puts_it()
        {
            var project = Project();

            Create(project).BuildPackForActiveProject();

            _packFileService.Verify(x => x.SavePackContainer(project, OutputPath("project"), false), Times.Once);
        }

        [Test]
        public void BuildPackForActiveProject_builds_nothing_without_an_active_project()
        {
            Create(null).BuildPackForActiveProject();
            Create(Pack()).BuildPackForActiveProject();

            VerifyNothingSaved();
        }

        [Test]
        public void SaveAllPacks_saves_every_unsaved_pack()
        {
            var first = Pack(Path.Combine(Path.GetTempPath(), "first.pack"));
            var second = Pack(Path.Combine(Path.GetTempPath(), "second.pack"));
            var service = Create(null);
            _packFileService.Setup(x => x.GetUnsavedPacks()).Returns([first, second]);

            service.SaveAllPacks();

            _packFileService.Verify(x => x.SavePackContainer(first, Path.Combine(Path.GetTempPath(), "first.pack"), It.IsAny<bool>()), Times.Once);
            _packFileService.Verify(x => x.SavePackContainer(second, Path.Combine(Path.GetTempPath(), "second.pack"), It.IsAny<bool>()), Times.Once);
            _packFileService.Verify(x => x.SavePackContainer(It.IsAny<IPackFileContainer>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Exactly(2));
        }

        [Test]
        public void BuildPacksForAllProjects_builds_every_project()
        {
            var first = Project("first");
            var second = Project("second");
            var service = Create(null);
            _packFileService.Setup(x => x.GetProjects()).Returns([first, second]);

            service.BuildPacksForAllProjects();

            _packFileService.Verify(x => x.SavePackContainer(first, OutputPath("first"), false), Times.Once);
            _packFileService.Verify(x => x.SavePackContainer(second, OutputPath("second"), false), Times.Once);
            _packFileService.Verify(x => x.SavePackContainer(It.IsAny<IPackFileContainer>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Exactly(2));
        }
    }
}
