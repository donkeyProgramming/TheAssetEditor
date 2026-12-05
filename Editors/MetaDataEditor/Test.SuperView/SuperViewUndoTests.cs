namespace Test.SuperView
{
    [Apartment(ApartmentState.STA)]
    public class SuperViewUndoTests
    {
        [Test]
        public void SuperViews_undo_is_the_open_tabs_file()
        {
            var (_, _, superView) = ThrotSuperView.Open();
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
        }
    }
}
