using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Core;
using Editors.KitbasherEditor.Core.MenuBarViews;
using Editors.KitbasherEditor.UiCommands;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Events;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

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

        bool IsToolbarUndoEnabled => _editor.MenuBar.CustomButtons.Single(x => x.Action is KitbasherMenuItem<UndoCommand>).Action!.IsActionEnabled.Value;

        [Test]
        public void The_toolbars_Undo_is_greyed_out_whenever_there_is_nothing_to_undo()
        {
            Assert.That((_editor.CanUndo, IsToolbarUndoEnabled), Is.EqualTo((false, false)));

            var mesh = _runner.GetRequiredServiceInCurrentEditorScope<SceneManager>()
                .GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!.GetMeshesInLod(0, false)[0];
            _runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>()
                .CreateWithBuilder<DeleteObjectsCommand>().Configure(x => x.Configure([mesh])).BuildAndExecute();
            Assert.That((_editor.CanUndo, IsToolbarUndoEnabled), Is.EqualTo((true, true)));

            _editor.Undo();
            Assert.That((_editor.CanUndo, IsToolbarUndoEnabled), Is.EqualTo((false, false)));
            Assert.That(_editor.CanRedo, Is.False, "deleting a mesh can't be redone");
        }

        [Test]
        public void A_change_that_can_be_redone_is()
        {
            var change = new Mock<IRedoableCommand>();
            change.SetupGet(x => x.HintText).Returns("Move");
            _runner.GetRequiredServiceInCurrentEditorScope<CommandManager>().TryRegisterApplied(change.Object, hasChanges: true);

            _editor.Undo();
            Assert.That((_editor.CanUndo, _editor.CanRedo, IsToolbarUndoEnabled), Is.EqualTo((false, true, false)));

            _editor.Redo();
            Assert.That((_editor.CanUndo, _editor.CanRedo, IsToolbarUndoEnabled), Is.EqualTo((true, false, true)));
            change.Verify(x => x.Undo(), Times.Once);
            change.Verify(x => x.Redo(), Times.Once);
        }
    }
}
