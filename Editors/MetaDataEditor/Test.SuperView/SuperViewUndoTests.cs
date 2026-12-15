using Test.TestingUtility.Shared;

namespace Test.SuperView
{
    [Apartment(ApartmentState.STA)]
    public class SuperViewUndoTests
    {
        AssetEditorTestRunner _runner = null!;

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        [Test]
        public void SuperViews_undo_is_the_open_tabs_file()
        {
            (_runner, _, var superView) = ThrotSuperView.Open();
            superView.SelectedTabControllerIndex = 1;
            var editor = superView.MetaEditor;
            var count = editor.Tags.Count;
            Assert.That(editor.IsStandalone, Is.False, "SuperView has its own Undo button");

            editor.Tags.Last().IsSelected = true;
            editor.DeleteActionCommand.Execute(null);
            Assert.That(superView.UndoEditIn3DCommand.CanExecute(null), Is.True);

            superView.UndoEditIn3DCommand.Execute(null);
            Assert.That(editor.Tags, Has.Count.EqualTo(count));
            Assert.That(superView.HasUnsavedChanges, Is.False);
            Assert.That((superView.CanUndo, superView.CanRedo), Is.EqualTo((false, true)));

            // Ctrl+Y, through the host's command
            superView.RedoCommand!.Execute(null);
            Assert.That(editor.Tags, Has.Count.EqualTo(count - 1));
        }
    }
}
