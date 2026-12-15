using Editors.AnimationMeta;
using Editors.AnimationMeta.Presentation;
using Shared.Core.Commands;
using Shared.Core.PackFiles.Models;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.AnimationMeta
{
    [Apartment(ApartmentState.STA)]
    public class MetaDataEditorUndoTests
    {
        const string FilePath = @"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta";

        AssetEditorTestRunner _runner = null!;

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        MetaDataEditorViewModel Open()
        {
            var runner = _runner = new AssetEditorTestRunner([new MetaEditorPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(PathHelper.GetDataFile("Throt.pack"), true);
            return runner.CommandFactory.Create<OpenEditorCommand>()
                .Execute<MetaDataEditorViewModel>(runner.PackFileService.FindFile(FilePath)!, MetaEditorPlugin.MetaEditor);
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

        // The tab's name turns red through this
        [Test]
        public void The_tab_hears_about_unsaved_changes()
        {
            var editor = Open();
            var heard = new List<bool>();
            editor.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(editor.HasUnsavedChanges))
                    heard.Add(editor.HasUnsavedChanges);
            };

            editor.Tags[4].Variables[3].ValueAsString = "customstr";
            Assert.That(heard.LastOrDefault(), Is.True, "edit");

            editor.UndoCommand.Execute(null);
            Assert.That(heard.Last(), Is.False, "undo");

            editor.RedoCommand.Execute(null);
            Assert.That(heard.Last(), Is.True, "redo");

            Assert.That(editor.Save(), Is.True);
            Assert.That(heard.Last(), Is.False, "save");
        }

        // Saving after the error would write the open file's tags over the one that couldn't be read
        [Test]
        public void A_file_that_cant_be_read_leaves_the_open_one_as_it_was()
        {
            var editor = Open();
            var (open, name, count) = (editor.CurrentFile, editor.DisplayName, editor.Tags.Count);

            Assert.That(() => editor.LoadFile(PackFile.CreateFromBytes("broken.anm.meta", [9, 0, 0, 0])), Throws.Exception);

            Assert.That(editor.CurrentFile, Is.SameAs(open));
            Assert.That(editor.DisplayName, Is.EqualTo(name));
            Assert.That(editor.Tags, Has.Count.EqualTo(count));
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
    }
}
