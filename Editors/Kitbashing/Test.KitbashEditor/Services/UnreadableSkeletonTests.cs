using System.IO;
using Editors.KitbasherEditor;
using Editors.KitbasherEditor.ChildEditors.SaveDialog;
using Editors.KitbasherEditor.Services.SceneSaving;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.GameFormats.RigidModel;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.Services
{
    // A model whose skeleton can't be loaded opens without one, says so, and still saves with the skeleton name its meshes have
    public class UnreadableSkeletonTests
    {
        [Test]
        public void ModelWithAnUnreadableSkeleton_ShowsAWarningAndKeepsTheNameOnSave()
        {
            var modelPath = TestFiles.RomePack_MeshHelmet;
            var sourceFile = Path.Combine(TestFiles.RomePackFileFolder, modelPath.Replace('/', '\\'));
            var skeletonName = ModelFactory.Create().Load(File.ReadAllBytes(sourceFile)).Header.SkeletonName;
            Assume.That(skeletonName, Is.Not.Empty);

            var folder = Path.Combine(Path.GetTempPath(), "kitbash_unreadable_skeleton_" + Guid.NewGuid());
            try
            {
                var modelFile = Path.Combine(folder, modelPath.Replace('/', '\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(modelFile)!);
                File.Copy(sourceFile, modelFile);

                var skeletonFile = Path.Combine(folder, "animations", "skeletons", skeletonName + ".anim");
                Directory.CreateDirectory(Path.GetDirectoryName(skeletonFile)!);
                File.WriteAllBytes(skeletonFile, [1, 2, 3, 4]);

                using var runner = new AssetEditorTestRunner([new KitbasherPlugin()], Game.Rome2);
                runner.CreateCaContainer();
                runner.LoadFolderPackFile(folder);
                runner.CreateOutputPack();

                runner.CommandFactory.Create<OpenEditorCommand>().Execute(modelPath);

                runner.Dialogs.Verify(x => x.ShowDialogBox(It.Is<string>(message => message.Contains(skeletonName)), It.IsAny<string>()), Times.Once);

                var saveSettings = runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>();
                saveSettings.IsUserInitialized = true;
                saveSettings.DisplayDialogOnNextSave = false;
                var saveResult = runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>().Create<SaveCommand>().ExecuteWithResult();

                Assert.That(saveResult?.GeneratedMesh?.Header.SkeletonName, Is.EqualTo(skeletonName));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
