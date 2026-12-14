using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace E2EVerification
{
    // File > Save "{pack}", Save "{pack}" As, Build Pack for "{project}" Project and Build Packs for All Projects: what
    // they say, when they are greyed out and what they save
    public class SavePackMenuItemsTests
    {
        static readonly string PackPath = Path.Combine(Path.GetTempPath(), "my_mod.pack");

        static IPackFileContainer Pack(string? systemFilePath)
        {
            var container = new Mock<IPackFileContainer>();
            container.SetupGet(x => x.Name).Returns("my_mod");
            container.SetupGet(x => x.SystemFilePath).Returns(systemFilePath);
            container.SetupGet(x => x.ContainerType).Returns(PackFileContainerType.Normal);
            container.SetupGet(x => x.PackFileSettings).Returns(new PackFileSettings());
            return container.Object;
        }

        static IPackFileContainer Project()
        {
            var container = new Mock<IPackFileContainer>();
            container.SetupGet(x => x.Name).Returns("my_project");
            container.SetupGet(x => x.SystemFilePath).Returns(Path.Combine(Path.GetTempPath(), "my_project"));
            container.SetupGet(x => x.ContainerType).Returns(PackFileContainerType.SystemFolder);
            container.SetupGet(x => x.PackFileSettings).Returns(new PackFileSettings { SaveLocationPath = Path.Combine(Path.GetTempPath(), "my_project.pack") });
            return container.Object;
        }

        static Mock<IPackFileService> Packs(IPackFileContainer? active, params IPackFileContainer[] projects)
        {
            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.GetEditablePack()).Returns(active);
            packFileService.Setup(x => x.GetProjects()).Returns(projects.ToList());
            return packFileService;
        }

        static MenuBarViewModel FileMenu(AppTestRunner runner, Mock<IPackFileService> packFileService)
        {
            runner.ServiceProvider.GetRequiredService<LocalizationManager>().LoadLanguage("en");
            var scope = runner.ServiceProvider.CreateScope();
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowWaitCursor()).Returns(new Mock<IWaitCursor>().Object);
            var packSaveService = ActivatorUtilities.CreateInstance<PackSaveService>(scope.ServiceProvider, packFileService.Object, dialogs.Object);
            var menuBar = ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider, packFileService.Object, packSaveService);
            menuBar.UpdateSaveItems();
            return menuBar;
        }

        [Test]
        public void Save_names_the_active_packs_file_and_is_greyed_out_until_it_has_unsaved_changes()
        {
            using var runner = new AppTestRunner();
            var pack = Pack(PackPath);
            var packFileService = Packs(pack);
            var menuBar = FileMenu(runner, packFileService);

            // The underscore is doubled so WPF doesn't take it as the access key
            Assert.That(menuBar.SaveActivePackLabel, Is.EqualTo("Save \"my__mod.pack\""));
            Assert.That(menuBar.SaveActivePackCommand.CanExecute(null), Is.False);

            packFileService.Setup(x => x.HasUnsavedChanges(pack)).Returns(true);
            menuBar.UpdateSaveItems();
            Assert.That(menuBar.SaveActivePackCommand.CanExecute(null), Is.True);

            menuBar.SaveActivePackCommand.Execute(null);
            packFileService.Verify(x => x.SavePackContainer(pack, PackPath, It.IsAny<bool>()), Times.Once);
        }

        [Test]
        public void Save_As_names_the_active_pack_and_needs_no_unsaved_changes()
        {
            using var runner = new AppTestRunner();
            var menuBar = FileMenu(runner, Packs(Pack(PackPath)));

            Assert.That(menuBar.SaveActivePackAsLabel, Is.EqualTo("Save \"my__mod.pack\" As"));
            Assert.That(menuBar.SaveActivePackAsCommand.CanExecute(null), Is.True);
        }

        [Test]
        public void A_new_pack_is_named_until_it_has_a_file()
        {
            using var runner = new AppTestRunner();
            var menuBar = FileMenu(runner, Packs(Pack(null)));

            Assert.That(menuBar.SaveActivePackLabel, Is.EqualTo("Save \"my__mod.pack\""));
        }

        [Test]
        public void Build_Pack_names_the_active_project_and_builds_its_pack()
        {
            using var runner = new AppTestRunner();
            var project = Project();
            var packFileService = Packs(project, project);
            var menuBar = FileMenu(runner, packFileService);

            Assert.That(menuBar.BuildPackForActiveProjectLabel, Is.EqualTo("Build Pack for \"my__project\" Project"));
            Assert.That(menuBar.BuildPackForActiveProjectCommand.CanExecute(null), Is.True);
            Assert.That(menuBar.SaveActivePackLabel, Is.EqualTo("Save Pack"));
            Assert.That(menuBar.SaveActivePackCommand.CanExecute(null), Is.False);
            Assert.That(menuBar.SaveActivePackAsLabel, Is.EqualTo("Save Pack As"));
            Assert.That(menuBar.SaveActivePackAsCommand.CanExecute(null), Is.False);

            menuBar.BuildPackForActiveProjectCommand.Execute(null);
            packFileService.Verify(x => x.SavePackContainer(project, Path.Combine(Path.GetTempPath(), "my_project.pack"), false), Times.Once);
        }

        [Test]
        public void Without_an_active_pack_or_project_the_items_say_plain_labels_greyed_out()
        {
            using var runner = new AppTestRunner();
            var menuBar = FileMenu(runner, Packs(null));

            Assert.That((menuBar.SaveActivePackLabel, menuBar.SaveActivePackAsLabel, menuBar.BuildPackForActiveProjectLabel),
                Is.EqualTo(("Save Pack", "Save Pack As", "Build Pack for Project")));
            Assert.That(menuBar.SaveActivePackCommand.CanExecute(null), Is.False);
            Assert.That(menuBar.SaveActivePackAsCommand.CanExecute(null), Is.False);
            Assert.That(menuBar.BuildPackForActiveProjectCommand.CanExecute(null), Is.False);
            Assert.That(menuBar.BuildPacksForAllProjectsCommand.CanExecute(null), Is.False);
        }

        [Test]
        public void Build_Packs_for_All_Projects_needs_a_project_open_but_not_active()
        {
            using var runner = new AppTestRunner();
            var project = Project();
            var packFileService = Packs(Pack(PackPath), project);
            var menuBar = FileMenu(runner, packFileService);

            Assert.That(menuBar.BuildPacksForAllProjectsCommand.CanExecute(null), Is.True);

            menuBar.BuildPacksForAllProjectsCommand.Execute(null);
            packFileService.Verify(x => x.SavePackContainer(project, Path.Combine(Path.GetTempPath(), "my_project.pack"), false), Times.Once);
        }
    }
}
