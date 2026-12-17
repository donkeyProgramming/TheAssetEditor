using Editors.AnimatioReTarget.Editor;
using Editors.Shared.Core.Common;
using Moq;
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
            _context.Runner.PackFileService.SetEditablePack(null);

            _context.Editor.SaveManager.SaveAnimation();

            _context.Runner.Dialogs.Verify(x => x.ShowDialogBox("AnimationReTarget.Batch.Error.EditablePackRequired", It.IsAny<string>()), Times.Once);
        }

        SceneObjectEditor SceneObjects => _context.Runner.GetRequiredServiceInCurrentEditorScope<SceneObjectEditor>();
        SceneObject Data(string id) => _context.Editor.GetSceneObjectFromId(id)!.Data;
    }
}
