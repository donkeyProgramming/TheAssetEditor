using Editors.AnimationMeta;
using Editors.AnimationMeta.Presentation;
using Shared.Core.Commands;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.AnimationMeta
{
    [Apartment(ApartmentState.STA)]
    public class MetaDataEditorUndoTests
    {
        const string FilePath = @"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta";

        static MetaDataEditorViewModel Open()
        {
            var runner = new AssetEditorTestRunner([new AnimationMetaPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(PathHelper.GetDataFile("Throt.pack"), true);
            return runner.CommandFactory.Create<OpenEditorCommand>()
                .Execute<MetaDataEditorViewModel>(runner.PackFileService.FindFile(FilePath)!, AnimationMetaPlugin.MetaEditor);
        }

        [Test]
        public void A_field_edit_undoes_and_redoes()
        {
            var editor = Open();
            var before = editor.Tags[4].Variables[3].ValueAsString;

            editor.Tags[4].Variables[3].ValueAsString = "customstr";
            Assert.That(editor.CanUndo, Is.True);

            editor.UndoCommand.Execute(null);
            Assert.That(editor.Tags[4].Variables[3].ValueAsString, Is.EqualTo(before));
            Assert.That(editor.HasUnsavedChanges, Is.False);

            editor.RedoCommand.Execute(null);
            Assert.That(editor.Tags[4].Variables[3].ValueAsString, Is.EqualTo("customstr"));
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void Deleting_a_tag_undoes_and_selects_it_again()
        {
            var editor = Open();
            var count = editor.Tags.Count;
            var name = editor.Tags[2].DisplayName;
            editor.SelectedTag = editor.Tags[2];
            editor.Tags[2].IsSelected = true;

            editor.DeleteActionCommand.Execute(null);
            Assert.That(editor.Tags, Has.Count.EqualTo(count - 1));

            editor.UndoCommand.Execute(null);
            Assert.That(editor.Tags, Has.Count.EqualTo(count));
            Assert.That(editor.SelectedTag?.DisplayName, Is.EqualTo(name));
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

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
