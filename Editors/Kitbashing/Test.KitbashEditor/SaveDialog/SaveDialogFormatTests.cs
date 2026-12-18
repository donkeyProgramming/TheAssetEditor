using Editors.KitbasherEditor;
using Editors.KitbasherEditor.ChildEditors.SaveDialog;
using Editors.KitbasherEditor.Services;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using Editors.KitbasherEditor.Services.SceneSaving.Material;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Commands;
using Shared.Core.Games;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.SaveDialog
{
    internal class SaveDialogFormatTests
    {
        [Test]
        public void Saving_needs_at_least_one_format_even_when_None_was_remembered_for_both()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true);
            runner.ServiceProvider.GetRequiredService<KitbashSettings>().ModelSaveDefaultsPerGame.Add(new KitbashSettings.ModelSaveDefaults(
                Game.Warhammer3, GeometryStrategy.None, MaterialStrategy.None, LodStrategy.AssetEditor, true));
            runner.CommandFactory.Create<OpenEditorCommand>().Execute(runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl)!);
            var dialog = runner.GetRequiredServiceInCurrentEditorScope<SaveDialogViewModel>();
            var changed = new List<string?>();
            dialog.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            dialog.Initialize(runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>());
            Assert.That(dialog.CanSave, Is.False);
            Assert.That(dialog.CantSaveToolTip, Is.Not.Empty);

            changed.Clear();
            dialog.SelectedMeshStrategy = dialog.MeshStrategies.First(x => x.Value == GeometryStrategy.Rmv7);
            Assert.That(dialog.CanSave, Is.True, "only the mesh");
            Assert.That(dialog.CantSaveToolTip, Is.Null);
            Assert.That(changed, Does.Contain(nameof(dialog.CanSave)).And.Contain(nameof(dialog.CantSaveToolTip)));

            dialog.SelectedMeshStrategy = dialog.MeshStrategies.First(x => x.Value == GeometryStrategy.None);
            Assert.That(dialog.CanSave, Is.False);

            dialog.SelectedWsModelStrategy = dialog.WsStrategies.First(x => x.Value == MaterialStrategy.WsModel_Warhammer3);
            Assert.That(dialog.CanSave, Is.True, "only the WS model");
        }
    }
}
