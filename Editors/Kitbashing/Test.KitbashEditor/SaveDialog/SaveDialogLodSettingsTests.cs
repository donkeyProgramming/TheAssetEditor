using Editors.KitbasherEditor;
using Editors.KitbasherEditor.ChildEditors.SaveDialog;
using Editors.KitbasherEditor.Services.SceneSaving;
using Shared.Core.Commands;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.SaveDialog
{
    // The save dialog's LOD grid, on Karl (WH3, 4 LODs at distances 20, 80, 100 and 10000 in his file)
    internal class SaveDialogLodSettingsTests
    {
        AssetEditorTestRunner _runner = null!;
        GeometrySaveSettings _saveSettings = null!;

        [SetUp]
        public void SetUp()
        {
            _runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            _runner.CreateCaContainer();
            _runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true);
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute(_runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl)!);
            _saveSettings = _runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>();
        }

        [TearDown]
        public void TearDown() => _runner.Dispose();

        SaveDialogViewModel OpenDialog()
        {
            var dialog = _runner.GetRequiredServiceInCurrentEditorScope<SaveDialogViewModel>();
            dialog.Initialize(_saveSettings);
            return dialog;
        }

        float[] Distances() => _saveSettings.LodSettingsPerLod.Select(x => x.CameraDistance).ToArray();

        [Test]
        public void Opening_the_dialog_keeps_the_models_LOD_values()
        {
            Assert.That(Distances(), Is.EqualTo(new float[] { 20, 80, 100, 10000 }));

            OpenDialog();

            Assert.That(Distances(), Is.EqualTo(new float[] { 20, 80, 100, 10000 }));
        }

        [Test]
        public void Reopening_the_dialog_keeps_the_edits_made_in_it()
        {
            var dialog = OpenDialog();
            dialog.LodNodes[1].CameraDistance = 55;
            dialog.LodNodes[2].LodReductionFactor = 0.2f;

            var reopened = OpenDialog();

            Assert.That(reopened.LodNodes[1].CameraDistance, Is.EqualTo(55));
            Assert.That(reopened.LodNodes[2].LodReductionFactor, Is.EqualTo(0.2f));
        }
    }
}
