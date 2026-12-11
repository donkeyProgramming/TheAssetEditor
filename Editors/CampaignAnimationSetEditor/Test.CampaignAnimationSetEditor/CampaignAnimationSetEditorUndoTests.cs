using System.IO;
using System.Linq;
using Editors.CampaignAnimationSetEditor.ViewModels;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Test.CampaignAnimationSetEditor
{
    public class CampaignAnimationSetEditorUndoTests
    {
        static CampaignAnimationSetEditorViewModel Open()
        {
            var bytes = File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "cam_hu6_gor_axe.bin"));
            var editor = new CampaignAnimationSetEditorViewModel(Mock.Of<IPackFileService>(), Mock.Of<IFileSaveService>(), Mock.Of<IStandardDialogs>(), null!, Mock.Of<IPackFileDialogs>(), null!);
            editor.LoadFile(PackFile.CreateFromBytes("cam_hu6_gor_axe.bin", bytes));
            return editor;
        }

        static StatusItemViewModel FirstWithIdle(CampaignAnimationSetEditorViewModel editor) => editor.Statuses.First(x => x.IsNormal && x.Idle.Count > 0);

        [Test, Apartment(ApartmentState.STA)]
        public void A_grid_edit_is_unsaved_and_undoes_and_redoes()
        {
            var editor = Open();
            var status = FirstWithIdle(editor);
            editor.SelectedStatus = status;
            var statusIndex = editor.Statuses.IndexOf(status);
            var before = status.Idle[0].BlendTime;

            status.Idle[0].BlendTime = before + 1;   // what a grid cell does
            editor.MaybeEdited();                    // what the view's EditWatcher does after it
            Assert.That(editor.HasUnsavedChanges, Is.True);

            editor.UndoCommand.Execute(null);
            Assert.That(editor.Statuses[statusIndex].Idle[0].BlendTime, Is.EqualTo(before));
            Assert.That(editor.SelectedStatus, Is.SameAs(editor.Statuses[statusIndex]));
            Assert.That(editor.HasUnsavedChanges, Is.False);

            editor.RedoCommand.Execute(null);
            Assert.That(editor.Statuses[statusIndex].Idle[0].BlendTime, Is.EqualTo(before + 1));
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test, Apartment(ApartmentState.STA)]
        public void Adding_a_row_undoes()
        {
            var editor = Open();
            var status = FirstWithIdle(editor);
            var statusIndex = editor.Statuses.IndexOf(status);
            var count = status.Idle.Count;

            status.AddIdleCommand.Execute(null);
            editor.MaybeEdited();
            editor.UndoCommand.Execute(null);

            Assert.That(editor.Statuses[statusIndex].Idle, Has.Count.EqualTo(count));
        }

        [Test, Apartment(ApartmentState.STA)]
        public void Undo_keeps_the_set_name()
        {
            var editor = Open();
            var reference = editor.Bin!.Reference;
            var status = FirstWithIdle(editor);
            status.Idle[0].BlendTime += 1;
            editor.MaybeEdited();

            editor.UndoCommand.Execute(null);
            Assert.That(editor.Bin!.Reference, Is.EqualTo(reference));
        }

        [Test]
        public void Nothing_changed_records_nothing()
        {
            var editor = Open();
            editor.MaybeEdited();
            Assert.That(editor.CanUndo, Is.False);
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }
    }
}
