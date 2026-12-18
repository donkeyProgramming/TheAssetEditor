using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace E2EVerification
{
    public class SaveAllMenuItemTests
    {
        static readonly string PackPath = Path.Combine(Path.GetTempPath(), "my_mod.pack");

        class SaveableEditor(List<string> saved) : ISaveEditor
        {
            public string DisplayName { get; set; } = "karl_franz.wsmodel";
            public bool HasUnsavedChanges { get; set; }
            public bool Save()
            {
                saved.Add(DisplayName);
                HasUnsavedChanges = false;
                return true;
            }
            public void Close() { }
        }

        static IPackFileContainer Pack()
        {
            var container = new Mock<IPackFileContainer>();
            container.SetupGet(x => x.Name).Returns("my_mod");
            container.SetupGet(x => x.SystemFilePath).Returns(PackPath);
            container.SetupGet(x => x.ContainerType).Returns(PackFileContainerType.Normal);
            container.SetupGet(x => x.PackFileSettings).Returns(new PackFileSettings());
            return container.Object;
        }

        static MenuBarViewModel FileMenu(AppTestRunner runner, IEditor[] tabs, Mock<IPackFileService> packFileService)
        {
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetAllEditors()).Returns(tabs.ToList());
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(tabs.LastOrDefault());
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowWaitCursor()).Returns(new Mock<IWaitCursor>().Object);

            var scope = runner.ServiceProvider.CreateScope();
            var packSaveService = ActivatorUtilities.CreateInstance<PackSaveService>(scope.ServiceProvider, packFileService.Object, dialogs.Object);
            var menuBar = ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider, packFileService.Object, ActivatorUtilities.CreateInstance<EditorSaveService>(scope.ServiceProvider, editorManager.Object, packFileService.Object), packSaveService);
            menuBar.UpdateSaveItems();
            return menuBar;
        }

        static Mock<IPackFileService> Packs(params IPackFileContainer[] unsavedPacks)
        {
            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.GetUnsavedPacks()).Returns(unsavedPacks.ToList());
            packFileService.Setup(x => x.GetEditablePack()).Returns(Pack());
            return packFileService;
        }

        [Test]
        public void Greyed_out_until_a_tab_or_a_pack_has_unsaved_changes()
        {
            using var runner = new AppTestRunner();
            var editor = new SaveableEditor([]);
            var packFileService = Packs();
            var menuBar = FileMenu(runner, [editor], packFileService);

            Assert.That(menuBar.SaveAllCommand.CanExecute(null), Is.False);

            editor.HasUnsavedChanges = true;
            menuBar.UpdateSaveItems();
            Assert.That(menuBar.SaveAllCommand.CanExecute(null), Is.True);

            editor.HasUnsavedChanges = false;
            packFileService.Setup(x => x.GetUnsavedPacks()).Returns([Pack()]);
            menuBar.UpdateSaveItems();
            Assert.That(menuBar.SaveAllCommand.CanExecute(null), Is.True);
        }

        [Test]
        public void Greyed_out_with_unsaved_tabs_but_no_active_project_or_pack()
        {
            using var runner = new AppTestRunner();
            var packFileService = Packs();
            packFileService.Setup(x => x.GetEditablePack()).Returns((IPackFileContainer?)null);
            var menuBar = FileMenu(runner, [new SaveableEditor([]) { HasUnsavedChanges = true }], packFileService);

            Assert.That(menuBar.SaveAllCommand.CanExecute(null), Is.False);
        }

        [Test]
        public void Saves_every_tab_with_changes_before_every_pack_with_changes()
        {
            using var runner = new AppTestRunner();
            var saved = new List<string>();
            var first = new SaveableEditor(saved) { DisplayName = "first.wsmodel", HasUnsavedChanges = true };
            var unchanged = new SaveableEditor(saved) { DisplayName = "unchanged.wsmodel" };
            var second = new SaveableEditor(saved) { DisplayName = "second.wsmodel", HasUnsavedChanges = true };
            var pack = Pack();
            var packFileService = Packs(pack);
            packFileService.Setup(x => x.SavePackContainer(pack, PackPath, It.IsAny<bool>())).Callback(() => saved.Add("my_mod.pack"));
            var menuBar = FileMenu(runner, [first, unchanged, second], packFileService);

            menuBar.SaveAllCommand.Execute(null);

            Assert.That(saved, Is.EqualTo(new[] { "first.wsmodel", "second.wsmodel", "my_mod.pack" }));
        }
    }
}
