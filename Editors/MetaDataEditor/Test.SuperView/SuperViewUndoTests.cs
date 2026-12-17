using Editors.SuperView.Editing;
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

            editor.Tags.Last().IsSelected = true;
            editor.Delete();
            Assert.That(superView.UndoEditIn3DCommand.CanExecute(null), Is.True);

            superView.UndoEditIn3DCommand.Execute(null);
            Assert.That(editor.Tags, Has.Count.EqualTo(count));
            Assert.That(superView.HasUnsavedChanges, Is.False);
            Assert.That((superView.CanUndo, superView.CanRedo), Is.EqualTo((false, true)));

            superView.RedoCommand!.Execute(null);
            Assert.That(editor.Tags, Has.Count.EqualTo(count - 1));
        }

        [Test]
        public void Copy_Paste_and_Delete_are_the_open_tabs()
        {
            (_runner, _, var superView) = ThrotSuperView.Open();
            var (persistent, animation) = (superView.PersistentMetaEditor, superView.MetaEditor);
            var (persistentCount, animationCount) = (persistent.Tags.Count, animation.Tags.Count);
            superView.SelectedTabControllerIndex = 0;
            persistent.Tags[0].IsSelected = true;
            Assert.That((superView.CanCopy, superView.CanPaste, superView.CanDelete), Is.EqualTo((true, false, true)));

            superView.Copy();
            superView.SelectedTabControllerIndex = 1;
            Assert.That((superView.CanCopy, superView.CanPaste, superView.CanDelete), Is.EqualTo((false, true, false)));

            superView.Paste();
            Assert.That((persistent.Tags.Count, animation.Tags.Count), Is.EqualTo((persistentCount, animationCount + 1)));

            superView.SelectedTabControllerIndex = 0;
            superView.Delete();
            Assert.That((persistent.Tags.Count, animation.Tags.Count), Is.EqualTo((persistentCount - 1, animationCount + 1)));
        }

        [Test]
        public void Copy_Paste_and_Delete_during_a_drag_only_cancel_it()
        {
            (_runner, _, var superView) = ThrotSuperView.Open();
            superView.SelectedTabControllerIndex = 1;
            var editor = superView.MetaEditor;
            var count = editor.Tags.Count;
            var session = _runner.GetRequiredServiceInCurrentEditorScope<CombatMetaDataEditSession>();
            editor.SelectedTag = editor.Tags[4];
            editor.SelectedTag.IsSelected = true;

            foreach (var action in new Action[] { superView.Copy, superView.Paste, superView.Delete })
            {
                Assert.That(session.BeginGesture(), Is.True);
                action();
                Assert.That(session.IsGestureActive, Is.False);
                Assert.That(superView.CanPaste, Is.False);
                Assert.That(editor.Tags, Has.Count.EqualTo(count));
            }
        }
    }
}
