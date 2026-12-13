using Editors.KitbasherEditor;
using Microsoft.Extensions.DependencyInjection;
using Editors.KitbasherEditor.ChildEditors.SaveDialog;
using Editors.KitbasherEditor.Services;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using Shared.Core.Commands;
using Shared.Core.Games;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.SaveDialog
{
    // The save dialog's LOD grid, on Karl (WH3, 4 LODs at distances 20, 80, 100 and 10000 in his file)
    internal class SaveDialogLodSettingsTests
    {
        static readonly float[] s_karlDistances = [20, 80, 100, 10000];

        AssetEditorTestRunner _runner = null!;
        KitbashSettings _kitbashSettings = null!;
        GeometrySaveSettings _saveSettings = null!;

        [SetUp]
        public void SetUp()
        {
            _runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            _runner.CreateCaContainer();
            _runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true);
            _kitbashSettings = _runner.ServiceProvider.GetRequiredService<KitbashSettings>();
        }

        [TearDown]
        public void TearDown() => _runner.Dispose();

        void OpenKarl()
        {
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute(_runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl)!);
            _saveSettings = _runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>();
        }

        SaveDialogViewModel OpenDialog()
        {
            var dialog = _runner.GetRequiredServiceInCurrentEditorScope<SaveDialogViewModel>();
            dialog.Initialize(_saveSettings);
            return dialog;
        }

        float[] Distances() => _saveSettings.LodSettingsPerLod.Take(_saveSettings.NumberOfLodsToGenerate).Select(x => x.CameraDistance).ToArray();

        static RememberedLodSetup TwoLodSetup(Game game = Game.Warhammer3) => new()
        {
            Game = game,
            Lods =
            [
                new RememberedLod { CameraDistance = 15, QualityLevel = 1, ReductionFactor = 1, MergeAlpha = true, FastAnimVertex = false },
                new RememberedLod { CameraDistance = 9000, QualityLevel = 0, ReductionFactor = 0.4f, MergeAlpha = false, FastAnimVertex = true },
            ],
        };

        [Test]
        public void Opening_the_dialog_keeps_the_models_LOD_values()
        {
            OpenKarl();
            Assert.That(Distances(), Is.EqualTo(s_karlDistances));

            OpenDialog();

            Assert.That(Distances(), Is.EqualTo(s_karlDistances));
        }

        [Test]
        public void Reopening_the_dialog_keeps_the_edits_made_in_it()
        {
            OpenKarl();
            var dialog = OpenDialog();
            dialog.LodNodes[1].CameraDistance = 55;
            dialog.LodNodes[2].LodReductionFactor = 0.2f;

            var reopened = OpenDialog();

            Assert.That(reopened.LodNodes[1].CameraDistance, Is.EqualTo(55));
            Assert.That(reopened.LodNodes[2].LodReductionFactor, Is.EqualTo(0.2f));
        }

        [Test]
        public void Saving_remembers_the_LOD_setup()
        {
            OpenKarl();
            var dialog = OpenDialog();
            dialog.LodNodes[1].CameraDistance = 55;
            dialog.LodNodes[3].OptimizeLod_Alpha = false;

            dialog.ApplySettings();

            var remembered = _kitbashSettings.GetLodSetup(Game.Warhammer3);
            Assert.That(remembered, Is.Not.Null);
            Assert.That(remembered!.Lods.Select(x => x.CameraDistance), Is.EqualTo(new float[] { 20, 55, 100, 10000 }));
            Assert.That(remembered.Lods[3].MergeAlpha, Is.False);
        }

        [Test]
        public void Cancelling_remembers_nothing()
        {
            OpenKarl();
            var dialog = OpenDialog();
            dialog.LodNodes[1].CameraDistance = 55;

            // Cancel closes the window without applying the dialog's settings

            Assert.That(_kitbashSettings.LodSetupPerGame, Is.Empty);
        }

        [Test]
        public void The_remembered_setup_is_used_in_place_of_the_models_own_values_even_with_another_LOD_count()
        {
            _kitbashSettings.LodSetupPerGame.Add(TwoLodSetup());

            OpenKarl();
            var dialog = OpenDialog();

            Assert.That(dialog.NumberOfLodsToGenerate, Is.EqualTo(2));
            Assert.That(dialog.LodNodes, Has.Count.EqualTo(2));
            Assert.That(dialog.LodNodes[0].CameraDistance, Is.EqualTo(15));
            Assert.That(dialog.LodNodes[0].QualityLvl, Is.EqualTo(1));
            Assert.That(dialog.LodNodes[0].OptimizeLod_Alpha, Is.True);
            Assert.That(dialog.LodNodes[1].CameraDistance, Is.EqualTo(9000));
            Assert.That(dialog.LodNodes[1].LodReductionFactor, Is.EqualTo(0.4f));
            Assert.That(dialog.LodNodes[1].OptimizeLod_Vertex, Is.True);
        }

        [Test]
        public void Another_games_remembered_setup_isnt_used()
        {
            _kitbashSettings.LodSetupPerGame.Add(TwoLodSetup(Game.Warhammer2));

            OpenKarl();

            Assert.That(Distances(), Is.EqualTo(s_karlDistances));
        }

        [Test]
        public void An_unusable_remembered_setup_falls_back_to_the_models_values()
        {
            var setup = TwoLodSetup();
            setup.Lods[1].ReductionFactor = 3;
            _kitbashSettings.LodSetupPerGame.Add(setup);

            OpenKarl();

            Assert.That(Distances(), Is.EqualTo(s_karlDistances));
        }

        [Test]
        public void Revert_puts_back_the_models_values_and_forgets_the_remembered_setup()
        {
            _kitbashSettings.LodSetupPerGame.Add(TwoLodSetup());
            OpenKarl();
            var dialog = OpenDialog();

            dialog.RevertLodSettingsToDefaultsCommand.Execute(null);

            Assert.That(dialog.NumberOfLodsToGenerate, Is.EqualTo(4));
            Assert.That(dialog.LodNodes.Select(x => x.CameraDistance), Is.EqualTo(s_karlDistances));
            Assert.That(_kitbashSettings.LodSetupPerGame, Is.Empty);
        }

        [Test]
        public void Saving_right_after_revert_keeps_nothing_remembered()
        {
            _kitbashSettings.LodSetupPerGame.Add(TwoLodSetup());
            OpenKarl();
            var dialog = OpenDialog();
            dialog.RevertLodSettingsToDefaultsCommand.Execute(null);

            dialog.ApplySettings();

            Assert.That(_kitbashSettings.LodSetupPerGame, Is.Empty);
        }

        [Test]
        public void Editing_after_revert_is_remembered_on_save()
        {
            _kitbashSettings.LodSetupPerGame.Add(TwoLodSetup());
            OpenKarl();
            var dialog = OpenDialog();
            dialog.RevertLodSettingsToDefaultsCommand.Execute(null);
            dialog.LodNodes[0].CameraDistance = 25;

            dialog.ApplySettings();

            Assert.That(_kitbashSettings.GetLodSetup(Game.Warhammer3)!.Lods.Select(x => x.CameraDistance), Is.EqualTo(new float[] { 25, 80, 100, 10000 }));
        }

        [Test]
        public void Choosing_to_keep_the_models_LODs_shows_the_models_own_and_remembers_no_setup_from_them()
        {
            _kitbashSettings.LodSetupPerGame.Add(TwoLodSetup());
            OpenKarl();
            var dialog = OpenDialog();

            dialog.SelectedLodStrategy = dialog.LodStrategies.First(x => x.Value == LodStrategy.NoLodGeneration);

            Assert.That(dialog.NumberOfLodsToGenerate, Is.EqualTo(4));
            Assert.That(dialog.LodNodes.Select(x => x.CameraDistance), Is.EqualTo(s_karlDistances));

            dialog.ApplySettings();

            Assert.That(_kitbashSettings.GetLodSetup(Game.Warhammer3)!.Lods, Has.Count.EqualTo(2));
        }

        [Test]
        public void An_empty_tab_uses_the_remembered_setup_and_reverts_to_the_generated_defaults()
        {
            _kitbashSettings.LodSetupPerGame.Add(TwoLodSetup());
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor);
            _saveSettings = _runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>();

            var dialog = OpenDialog();
            Assert.That(dialog.LodNodes.Select(x => x.CameraDistance), Is.EqualTo(new float[] { 15, 9000 }));

            dialog.RevertLodSettingsToDefaultsCommand.Execute(null);
            Assert.That(dialog.LodNodes.Select(x => x.CameraDistance), Is.EqualTo(new float[] { 10, 20, 30, 10000 }));
        }

        [Test]
        public void An_empty_tab_with_nothing_remembered_shows_the_generated_defaults()
        {
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor);
            _saveSettings = _runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>();

            var dialog = OpenDialog();

            Assert.That(dialog.LodNodes.Select(x => x.CameraDistance), Is.EqualTo(new float[] { 10, 20, 30, 10000 }));
        }
    }
}
