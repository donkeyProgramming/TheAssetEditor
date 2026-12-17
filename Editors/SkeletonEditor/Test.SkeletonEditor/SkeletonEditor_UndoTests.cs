using Editor.VisualSkeletonEditor;
using Editor.VisualSkeletonEditor.SkeletonEditor;
using Editors.Shared.Core.Common.ReferenceModel;
using Shared.Core.Commands;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.SkeletonEditor
{
    [Apartment(ApartmentState.STA)]
    internal class SkeletonEditor_UndoTests
    {
        const string SkeletonPath = @"animations\skeletons\humanoid01.anim";

        AssetEditorTestRunner _runner = null!;

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        SkeletonEditorViewModel Open()
        {
            var runner = _runner = new AssetEditorTestRunner([new SkeletonEditorPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(PathHelper.GetDataFile("Karl_and_celestialgeneral.pack"), true);
            return runner.CommandFactory.Create<OpenEditorCommand>().Execute<SkeletonEditorViewModel>(runner.PackFileService.FindFile(SkeletonPath)!, SkeletonEditorPlugin.SkeletonEditor);
        }

        [Test]
        public void Rename_UndoesAndRedoes_AndUndoingToTheLoadedStateIsNotUnsaved()
        {
            var editor = Open();
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            editor.SelectedBoneName = "renamed";
            Assert.That(editor.CanUndo, Is.True);

            editor.UndoCommand.Execute(null);
            Assert.That(SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones), Is.Not.Null);
            Assert.That(editor.SelectedBone?.BoneName, Is.EqualTo("upperleg_left"), "the bone stays selected");
            Assert.That(editor.HasUnsavedChanges, Is.False);

            editor.RedoCommand.Execute(null);
            Assert.That(SkeletonToolHelpers.GetSkeletonNodeFromName("renamed", editor.Bones), Is.Not.Null);
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void DeleteBone_Undoes()
        {
            var editor = Open();
            var boneCount = CountAll(editor);
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            editor.Delete();
            Assert.That(SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones), Is.Null);

            editor.UndoCommand.Execute(null);
            Assert.That(SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones), Is.Not.Null);
            Assert.That(CountAll(editor), Is.EqualTo(boneCount));
        }

        [Test]
        public void Move_Undoes()
        {
            var editor = Open();
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            var before = editor.SelectedBoneTranslationOffset.Z.Value;

            editor.SelectedBoneTranslationOffset.Z.Value = before + 10;
            // Reading the offset back would only echo the field just set; an undo step and the unsaved flag show the
            // move reached the skeleton
            Assert.That(editor.CanUndo, Is.True, "precondition: the move was recorded");
            Assert.That(editor.HasUnsavedChanges, Is.True, "precondition: the move changed the skeleton");
            editor.UndoCommand.Execute(null);

            Assert.That(editor.SelectedBoneTranslationOffset.Z.Value, Is.EqualTo(before).Within(1e-4));
        }

        // Deleting again would take whichever bone now has its number
        [Test]
        public void A_bone_deleted_after_an_undo_is_no_longer_selected()
        {
            var editor = Open();
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            editor.SelectedBoneName = "renamed";
            editor.Undo();
            Assert.That(editor.SelectedBone?.BoneName, Is.EqualTo("upperleg_left"), "precondition: the undo selected it");

            editor.Delete();
            Assert.That(editor.SelectedBone, Is.Null);

            var boneCount = CountAll(editor);
            editor.Delete();
            Assert.That(CountAll(editor), Is.EqualTo(boneCount));
        }

        [Test]
        public void Copying_a_bone_leaves_the_list_as_it_was()
        {
            var editor = Open();
            var bone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            editor.SelectedBone = bone;

            editor.Copy();

            Assert.That(SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones), Is.SameAs(bone));
            Assert.That(editor.SelectedBone, Is.SameAs(bone));
        }

        [Test]
        public void Copy_and_Delete_need_a_selected_bone_and_Paste_a_copied_one_too()
        {
            var editor = Open();
            Assert.That((editor.CanCopy, editor.CanPaste, editor.CanDelete), Is.EqualTo((false, false, false)));

            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            Assert.That((editor.CanCopy, editor.CanPaste, editor.CanDelete), Is.EqualTo((true, false, true)));

            editor.Copy();
            Assert.That(editor.CanPaste, Is.True);
            editor.SelectedBone = null;
            Assert.That(editor.CanPaste, Is.False);
        }

        [Test]
        public void Paste_adds_the_copied_bone_and_those_under_it_to_the_selected_one()
        {
            var editor = Open();
            var boneCount = CountAll(editor);
            var copied = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", editor.Bones);
            var copiedCount = SkeletonToolHelpers.CountWithDescendants(copied);
            editor.SelectedBone = copied;
            editor.Copy();
            editor.SelectedBone = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_right", editor.Bones);

            editor.Paste();

            Assert.That(CountAll(editor), Is.EqualTo(boneCount + copiedCount));
            var target = SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_right", editor.Bones);
            Assert.That(SkeletonToolHelpers.CountWithDescendants(SkeletonToolHelpers.GetSkeletonNodeFromName("upperleg_left", target.Children)), Is.EqualTo(copiedCount));

            editor.Undo();
            Assert.That(CountAll(editor), Is.EqualTo(boneCount));
        }

        [Test]
        public void Baking_with_no_skeleton_open_does_nothing()
        {
            _runner = new AssetEditorTestRunner([new SkeletonEditorPlugin()]);
            var editor = (SkeletonEditorViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(SkeletonEditorPlugin.SkeletonEditor);

            Assert.That(() => editor.BakeSkeletonAction(), Throws.Nothing);
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        static int CountAll(SkeletonEditorViewModel editor)
        {
            var count = 0;
            var stack = new Stack<SkeletonBoneNode>(editor.Bones);
            while (stack.Count > 0)
            {
                var bone = stack.Pop();
                count++;
                foreach (var child in bone.Children)
                    stack.Push(child);
            }
            return count;
        }
    }
}
