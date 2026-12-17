using Editors.KitbasherEditor.ChildEditors.SaveDialog;
using Editors.KitbasherEditor.Services.SceneSaving;
using Shared.Core.Commands;
using Shared.Core.Events;

namespace Test.KitbashEditor.LoadAndSave
{
    internal class LoadAndSave_SkeletonName : LoadAndSaveBase
    {
        // The model's skeleton, rome_man, isn't in the test pack: only rome_man_game is
        [Test]
        public void SkeletonMissingFromPacks_KeepsItsNameOnSave()
        {
            var handle = CreateKitbashTool(TestFiles.RomePack_MeshSkin);
            Assert.That(GetMainNode(handle.Editor).SkeletonNode.Skeleton, Is.Null);

            var saveSettings = handle.Runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>();
            saveSettings.IsUserInitialized = true;
            saveSettings.DisplayDialogOnNextSave = false;

            var toolCommandFactory = handle.Runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>();
            var saveResult = toolCommandFactory.Create<SaveCommand>().ExecuteWithResult();

            Assert.That(saveResult?.GeneratedMesh, Is.Not.Null);
            Assert.That(saveResult!.GeneratedMesh!.Header.SkeletonName, Is.EqualTo("rome_man"));
        }

        // A static model has no skeleton, and saves with none
        [Test]
        public void StaticModel_SavesWithNoSkeletonName()
        {
            var handle = CreateKitbashTool(TestFiles.RomePack_MeshDecal);

            var saveSettings = handle.Runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>();
            saveSettings.IsUserInitialized = true;
            saveSettings.DisplayDialogOnNextSave = false;

            var toolCommandFactory = handle.Runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>();
            var saveResult = toolCommandFactory.Create<SaveCommand>().ExecuteWithResult();

            Assert.That(saveResult!.GeneratedMesh!.Header.SkeletonName, Is.Empty);
        }
    }
}
