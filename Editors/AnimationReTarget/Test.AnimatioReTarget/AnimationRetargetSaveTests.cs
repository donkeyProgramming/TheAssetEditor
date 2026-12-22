using Editors.AnimatioReTarget.Editor;
using Editors.Shared.Core.Common;
using Moq;
using Shared.Core.PackFiles;
using Test.TestingUtility.TestUtility;

namespace Test.AnimatioReTarget
{
    public class AnimationRetargetSaveTests
    {
        const string OutputPath = "animations\\battle\\humanoid01e\\2handed_hammer\\stand\\prefix_hu1_2hh_stand_idle_01.anim";

        RetargetContext _context = null!;

        [SetUp]
        public void Open() => _context = new RetargetContext(PathHelper.GetDataFile("Karl_and_celestialgeneral.pack"));

        [TearDown]
        public void Close() => _context.Dispose();

        [Test]
        public void A_generated_animation_is_unsaved_until_it_is_saved()
        {
            var editor = _context.Editor;
            Assert.That(editor.HasUnsavedChanges, Is.False);
            var announced = new List<bool>();
            editor.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(editor.HasUnsavedChanges))
                    announced.Add(editor.HasUnsavedChanges);
            };

            editor.UpdateAnimation();
            Assert.That(editor.HasUnsavedChanges, Is.True);

            Assert.That(editor.SaveManager.SaveAnimation(), Is.True);
            Assert.That(_context.FindOutput(OutputPath), Is.Not.Null);
            Assert.That(editor.HasUnsavedChanges, Is.False);
            Assert.That(announced, Is.EqualTo(new[] { true, false }));
        }

        [Test]
        public void Cancelling_leaves_it_unsaved()
        {
            _context.Editor.UpdateAnimation();
            _context.AddOutputFile(OutputPath, [1]);
            _context.Runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(false, null, null));

            Assert.That(_context.Editor.SaveManager.SaveAnimation(), Is.False);

            Assert.That(_context.Editor.HasUnsavedChanges, Is.True);
            Assert.That(_context.FindOutput(OutputPath)!.DataSource.ReadData(), Is.EqualTo(new byte[] { 1 }));
        }

        // The generated animation is on the old target's skeleton, so it goes
        [Test]
        public void A_target_with_another_skeleton_leaves_nothing_to_save()
        {
            _context.Editor.UpdateAnimation();

            SceneObjects.SetMesh(Data(AnimationRetargetIds.Target), _context.Runner.PackFileService.FindFile(KarlPath)!);

            Assert.That(Data(AnimationRetargetIds.Generated).AnimationClip, Is.Null);
            Assert.That(_context.Editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void It_is_saved_under_the_name_of_the_animation_it_was_made_from()
        {
            _context.Editor.UpdateAnimation();

            SceneObjects.SetAnimationClip(Data(AnimationRetargetIds.Source), null, "");
            _context.Editor.SaveManager.SaveAnimation();

            Assert.That(_context.FindOutput(OutputPath), Is.Not.Null);
        }

        [Test]
        public void With_no_editable_pack_it_says_so()
        {
            _context.Editor.UpdateAnimation();
            _context.Runner.PackFileService.SetActiveContainer(null);

            _context.Editor.SaveManager.SaveAnimation();

            _context.Runner.Dialogs.Verify(x => x.ShowDialogBox("AnimationReTarget.Batch.Error.ActivePackOrProjectRequired", It.IsAny<string>()), Times.Once);
        }

        const string KarlPath = @"variantmeshes\wh_variantmodels\hu1\emp\emp_karl_franz\emp_karl_franz.wsmodel";

        SceneObjectEditor SceneObjects => _context.Runner.GetRequiredServiceInCurrentEditorScope<SceneObjectEditor>();
        SceneObject Data(string id) => _context.Editor.GetSceneObjectFromId(id)!.Data;
    }
}
