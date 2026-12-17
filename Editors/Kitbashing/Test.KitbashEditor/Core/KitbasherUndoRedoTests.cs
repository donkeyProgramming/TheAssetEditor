using System.Windows.Input;
using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Core;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Events;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;
using CommandManager = Shared.Core.Events.CommandManager;

namespace Test.KitbashEditor.Core
{
    internal class KitbasherUndoRedoTests
    {
        AssetEditorTestRunner _runner = null!;
        KitbasherViewModel _editor = null!;

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            _runner.CreateCaContainer();
            _runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true);
            var karl = _runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl);
            _editor = (KitbasherViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(karl)!;
        }

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        [Test]
        public void Ctrl_Z_undoes_a_mesh_deletion_made_with_the_Delete_key()
        {
            Assert.That(_editor.CanUndo, Is.False);

            var mesh = _runner.GetRequiredServiceInCurrentEditorScope<SceneManager>()
                .GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!.GetMeshesInLod(0, false)[0];
            var selection = new ObjectSelectionState();
            selection.ModifySelection([mesh], onlyRemove: false);
            _runner.GetRequiredServiceInCurrentEditorScope<SelectionManager>().SetState(selection);

            Assert.That(_editor.MenuBar.OnKeyReleased(Key.Delete, Key.None, ModifierKeys.None), Is.True);
            Assert.That(mesh.Parent.Children, Does.Not.Contain(mesh));
            Assert.That(_editor.CanUndo, Is.True);

            Assert.That(_editor.MenuBar.OnKeyReleased(Key.Z, Key.None, ModifierKeys.Control), Is.True);
            Assert.That(mesh.Parent.Children, Does.Contain(mesh));
            Assert.That(_editor.CanUndo, Is.False);
            Assert.That(_editor.CanRedo, Is.False, "deleting a mesh can't be redone");
        }

        [Test]
        public void A_change_that_can_be_redone_is()
        {
            var change = new Mock<IRedoableCommand>();
            change.SetupGet(x => x.HintText).Returns("Move");
            _runner.GetRequiredServiceInCurrentEditorScope<CommandManager>().TryRegisterApplied(change.Object, hasChanges: true);

            _editor.Undo();
            Assert.That((_editor.CanUndo, _editor.CanRedo), Is.EqualTo((false, true)));
            Assert.That((_editor.UndoDescription, _editor.RedoDescription), Is.EqualTo(((string?)null, "Move")));

            _editor.Redo();
            Assert.That((_editor.CanUndo, _editor.CanRedo), Is.EqualTo((true, false)));
            Assert.That((_editor.UndoDescription, _editor.RedoDescription), Is.EqualTo(("Move", (string?)null)));
            change.Verify(x => x.Undo(), Times.Once);
            change.Verify(x => x.Redo(), Times.Once);
        }
    }
}
