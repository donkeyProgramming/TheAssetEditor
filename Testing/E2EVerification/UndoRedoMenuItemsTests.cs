using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.History;
using Shared.Core.PackFiles.Models;
using Shared.TestUtility;

namespace E2EVerification
{
    // Edit > Undo and Redo: when they are greyed out, and that they act on the selected tab
    public class UndoRedoMenuItemsTests
    {
        class UndoRedoEditor : IUndoRedoEditor
        {
            public string DisplayName { get; set; } = "karl_franz.wsmodel";
            public bool CanUndo { get; set; }
            public bool CanRedo { get; set; }
            public string? UndoDescription { get; set; }
            public string? RedoDescription { get; set; }
            public void Undo() => (CanUndo, CanRedo) = (false, true);
            public void Redo() => (CanUndo, CanRedo) = (true, false);
            public void Close() { }
        }

        class Viewer : IEditor
        {
            public string DisplayName { get; set; } = "a.twui.xml";
            public void Close() { }
        }

        static MenuBarViewModel EditMenu(AppTestRunner runner, params IEditor[] tabs) => EditMenu(runner, () => tabs.LastOrDefault());

        static MenuBarViewModel EditMenu(AppTestRunner runner, Func<IEditor?> currentEditor, EditArea area = EditArea.Editor)
        {
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(currentEditor);
            var focus = new EditFocus(editorManager.Object) { Area = area };
            var scope = runner.ServiceProvider.CreateScope();
            return ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider, ActivatorUtilities.CreateInstance<EditorUndoRedoService>(scope.ServiceProvider, focus));
        }

        static (bool Undo, bool Redo) Enabled(MenuBarViewModel menuBar) =>
            (menuBar.UndoCommand.CanExecute(null), menuBar.RedoCommand.CanExecute(null));

        [Test]
        public void Each_is_greyed_out_until_the_selected_tab_can_do_it()
        {
            using var runner = new AppTestRunner();
            var editor = new UndoRedoEditor();
            var menuBar = EditMenu(runner, new UndoRedoEditor { CanUndo = true, CanRedo = true }, editor);
            Assert.That(Enabled(menuBar), Is.EqualTo((false, false)));

            editor.CanUndo = true;
            Assert.That(Enabled(menuBar), Is.EqualTo((true, false)));

            menuBar.UndoCommand.Execute(null);
            Assert.That(Enabled(menuBar), Is.EqualTo((false, true)));

            menuBar.RedoCommand.Execute(null);
            Assert.That(Enabled(menuBar), Is.EqualTo((true, false)));
        }

        [Test]
        public void Opening_the_menu_tells_the_items_to_check_again()
        {
            using var runner = new AppTestRunner();
            var menuBar = EditMenu(runner, new UndoRedoEditor());
            var checks = new List<string>();
            menuBar.UndoCommand.CanExecuteChanged += (_, _) => checks.Add("Undo");
            menuBar.RedoCommand.CanExecuteChanged += (_, _) => checks.Add("Redo");

            menuBar.UpdateEditItems();

            Assert.That(checks, Is.EqualTo(new[] { "Undo", "Redo" }));
        }

        [Test]
        public void Opening_the_menu_refreshes_the_tooltips_after_an_undo()
        {
            using var runner = new AppTestRunner();
            var editor = new UndoRedoEditor { CanUndo = true, UndoDescription = "Delete Faces" };
            using var menuBar = EditMenu(runner, editor);

            menuBar.UpdateEditItems();
            Assert.That(menuBar.UndoToolTip, Is.EqualTo("Delete Faces"));
            Assert.That(menuBar.RedoToolTip, Is.Null);

            menuBar.UndoCommand.Execute(null);
            editor.UndoDescription = "No items to undo";
            editor.RedoDescription = "Delete Faces";
            menuBar.UpdateEditItems();

            Assert.That(menuBar.UndoToolTip, Is.EqualTo("No items to undo"));
            Assert.That(menuBar.RedoToolTip, Is.EqualTo("Delete Faces"));
            Assert.That(Enabled(menuBar), Is.EqualTo((false, true)));
        }

        [Test]
        public void Switching_to_an_editor_without_descriptions_clears_both_tooltips()
        {
            using var runner = new AppTestRunner();
            var editor = new UndoRedoEditor
            {
                CanUndo = true,
                CanRedo = true,
                UndoDescription = "Group Objects",
                RedoDescription = "Duplicate Object"
            };
            using var menuBar = EditMenu(runner, () => editor);
            menuBar.UpdateEditItems();
            Assert.That(menuBar.UndoToolTip, Is.EqualTo("Group Objects"));
            Assert.That(menuBar.RedoToolTip, Is.EqualTo("Duplicate Object"));

            editor = new UndoRedoEditor { CanUndo = true, CanRedo = true };
            menuBar.UpdateEditItems();

            Assert.That(menuBar.UndoToolTip, Is.Null);
            Assert.That(menuBar.RedoToolTip, Is.Null);
            Assert.That(Enabled(menuBar), Is.EqualTo((true, true)));
        }

        [Test]
        public void A_step_in_the_File_Explorer_is_greyed_out_while_it_is_blocked()
        {
            using var runner = new AppTestRunner();
            runner.PackFileService.AllowPacksWithoutGameFiles();
            var pack = runner.PackFileService.CreateNewPackFileContainer("mod", PackFileCAType.MOD);
            var file = PackFile.CreateFromASCII("sword.dds", "");
            using var menuBar = EditMenu(runner, () => null, EditArea.FileExplorer);
            using (runner.ServiceProvider.GetRequiredService<FileExplorerHistory>().Record("Create folder \"units\""))
                runner.PackFileService.CreateFolder(pack, "units");
            Assert.That(Enabled(menuBar), Is.EqualTo((true, false)));

            runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry("units", file)]);
            Assert.That(Enabled(menuBar), Is.EqualTo((false, false)));

            runner.PackFileService.DeleteFile(pack, file);
            Assert.That(Enabled(menuBar), Is.EqualTo((true, false)));
        }

        [Test]
        public void Both_are_greyed_out_without_a_tab_that_has_undo()
        {
            using var runner = new AppTestRunner();

            Assert.That(Enabled(EditMenu(runner)), Is.EqualTo((false, false)));
            Assert.That(Enabled(EditMenu(runner, new Viewer())), Is.EqualTo((false, false)));
        }
    }
}
