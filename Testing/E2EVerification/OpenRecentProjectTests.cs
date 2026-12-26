using AssetEditor.UiCommands;
using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace E2EVerification
{
    // File > Open Recent: a project is only opened while its folder is still a project
    public class OpenRecentProjectTests
    {
        private string _projectFolder = null!;
        private Mock<IPackFileService> _packFileService = null!;
        private Mock<IStandardDialogs> _dialogs = null!;

        [SetUp]
        public void Setup()
        {
            _projectFolder = Path.Combine(Path.GetTempPath(), "OpenRecentProject_" + Guid.NewGuid().ToString("N"));
            _packFileService = new Mock<IPackFileService>();
            _packFileService.Setup(x => x.AddContainer(It.IsAny<IPackFileContainer>(), It.IsAny<bool>())).Returns((IPackFileContainer container, bool _) => container);
            _dialogs = new Mock<IStandardDialogs>();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_projectFolder))
                Directory.Delete(_projectFolder, true);
        }

        private void OpenRecentProject(string? path = null)
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            var settings = new ApplicationSettingsService(Game.Warhammer3);
            settings.AddRecentlyOpenedPackFile(path ?? _projectFolder, PackFileContainerType.SystemFolder, false);

            // The test runner's own loader never writes to the folder, which is what these tests look for
            var projectLoader = ActivatorUtilities.CreateInstance<SystemFolderContainerFactory>(scope.ServiceProvider);
            var commandFactory = new Mock<IUiCommandFactory>();
            commandFactory.Setup(x => x.Create<OpenProjectCommand>(It.IsAny<Action<OpenProjectCommand>>()))
                .Returns(() => ActivatorUtilities.CreateInstance<OpenProjectCommand>(scope.ServiceProvider, _packFileService.Object, projectLoader, _dialogs.Object));

            using var menuBar = ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider, _packFileService.Object, settings, commandFactory.Object, _dialogs.Object);
            menuBar.RecentPackFiles.Single().Command.Execute(null);
        }

        private void VerifyRefused()
        {
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            _packFileService.Verify(x => x.AddContainer(It.IsAny<IPackFileContainer>(), It.IsAny<bool>()), Times.Never);
        }

        [Test]
        public void A_project_whose_folder_is_gone_is_refused()
        {
            OpenRecentProject();

            VerifyRefused();
            Assert.That(Directory.Exists(_projectFolder), Is.False);
        }

        [Test]
        public void A_folder_without_its_project_file_is_refused_and_left_as_it_is()
        {
            Directory.CreateDirectory(_projectFolder);
            var filePath = Path.Combine(_projectFolder, "notes.txt");
            File.WriteAllText(filePath, "notes");

            OpenRecentProject();

            VerifyRefused();
            Assert.That(Directory.GetFileSystemEntries(_projectFolder), Is.EqualTo(new[] { filePath }));
        }

        [Test]
        public void A_project_is_opened_with_its_settings_and_made_active()
        {
            Directory.CreateDirectory(_projectFolder);
            File.WriteAllText(Path.Combine(_projectFolder, "aeproject.json"), """{ "SaveLocationPath": "c:\\out\\mod.pack" }""");
            IPackFileContainer? active = null;
            _packFileService.Setup(x => x.SetActiveContainer(It.IsAny<IPackFileContainer>())).Callback((IPackFileContainer? container) => active = container);

            OpenRecentProject();

            using var project = active as IDisposable;
            Assert.That(active?.SystemFilePath, Is.EqualTo(_projectFolder));
            Assert.That(active?.PackFileSettings.OutputPath, Is.EqualTo(@"c:\out\mod.pack"));
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [TestCase("b.aeproj", "b")]
        [TestCase("renamed_since.aeproj", null)]
        public void Of_two_project_files_only_the_one_remembered_is_opened(string remembered, string? expectedName)
        {
            Directory.CreateDirectory(_projectFolder);
            File.WriteAllText(Path.Combine(_projectFolder, "a.aeproj"), "{}");
            File.WriteAllText(Path.Combine(_projectFolder, "b.aeproj"), "{}");
            IPackFileContainer? active = null;
            _packFileService.Setup(x => x.SetActiveContainer(It.IsAny<IPackFileContainer>())).Callback((IPackFileContainer? container) => active = container);

            OpenRecentProject(Path.Combine(_projectFolder, remembered));

            using var project = active as IDisposable;
            Assert.That(active?.Name, Is.EqualTo(expectedName));
            if (expectedName == null)
                VerifyRefused();
        }

        [Test]
        public void A_project_whose_file_was_renamed_is_still_opened()
        {
            Directory.CreateDirectory(_projectFolder);
            File.WriteAllText(Path.Combine(_projectFolder, "new_name.aeproj"), "{}");
            IPackFileContainer? active = null;
            _packFileService.Setup(x => x.SetActiveContainer(It.IsAny<IPackFileContainer>())).Callback((IPackFileContainer? container) => active = container);

            OpenRecentProject(Path.Combine(_projectFolder, "old_name.aeproj"));

            using var project = active as IDisposable;
            Assert.That(active?.Name, Is.EqualTo("new_name"));
        }

        // Listed by its folder, it would open whatever project is beside it
        [Test]
        public void A_project_whose_folder_is_gone_is_refused_though_another_is_beside_it()
        {
            Directory.CreateDirectory(_projectFolder);
            File.WriteAllText(Path.Combine(_projectFolder, "other.aeproj"), "{}");

            OpenRecentProject(Path.Combine(_projectFolder, "deleted_project"));

            VerifyRefused();
        }

        [TestCase("en", PackFileContainerType.Normal, false, "my_mod.pack [Pack]")]
        [TestCase("en", PackFileContainerType.Normal, true, "my_mod.pack [Pack, Read-Only]")]
        [TestCase("en", PackFileContainerType.SystemFolder, false, "my_mod.aeproj [Project]")]
        [TestCase("cn", PackFileContainerType.Normal, false, "my_mod.pack [Pack]")]
        [TestCase("cn", PackFileContainerType.Normal, true, "my_mod.pack [Pack，只读]")]
        [TestCase("cn", PackFileContainerType.SystemFolder, false, "my_mod.aeproj [项目]")]
        public void The_list_says_what_each_entry_is(string language, PackFileContainerType containerType, bool isReadOnly, string expected)
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            scope.ServiceProvider.GetRequiredService<LocalizationManager>().LoadLanguage(language);
            var fileName = containerType == PackFileContainerType.SystemFolder ? "my_mod.aeproj" : "my_mod.pack";
            var settings = new ApplicationSettingsService(Game.Warhammer3);
            settings.AddRecentlyOpenedPackFile(Path.Combine(_projectFolder, fileName), containerType, isReadOnly);

            using var menuBar = ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider, settings);

            Assert.That(menuBar.RecentPackFiles.Single().Header, Is.EqualTo(expected));
        }
    }
}
