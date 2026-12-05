using Editors.BmdEditor;
using Editors.BmdEditor.Services;
using Editors.BmdEditor.ViewModels;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.GameFormats.Bmd;
using Test.TestingUtility.Shared;

namespace Test.BmdEditor
{
    [Apartment(ApartmentState.STA)]
    public class BmdEditorNewTests
    {
        [Test]
        public void New_is_unsaved_and_the_first_save_asks_where()
        {
            using var runner = new AssetEditorTestRunner([new BmdEditorPlugin()]);
            runner.CreateOutputPack();
            runner.Dialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>()))
                .Returns(new SaveDialogResult(true, null, @"prefabs\my_prefab.bmd"));
            var editor = (BmdEditorViewModel)runner.CommandFactory.Create<Shared.Core.Commands.OpenEditorCommand>().Execute(BmdEditorPlugin.BmdEditor);

            editor.NewCommand.Execute(null);
            Assert.That(editor.BmdFile, Is.Not.Null);
            Assert.That(editor.HasUnsavedChanges, Is.True);

            editor.AddPointLightCommand.Execute(null);
            Assert.That(editor.Save(), Is.True);

            var saved = runner.PackFileService.FindFile(@"prefabs\my_prefab.bmd");
            Assert.That(saved, Is.Not.Null);
            Assert.That(editor.CurrentFile, Is.SameAs(saved));
            Assert.That(editor.DisplayName, Is.EqualTo("my_prefab.bmd"));
            Assert.That(editor.HasUnsavedChanges, Is.False);
            using var stream = new MemoryStream(saved!.DataSource.ReadData());
            Assert.That(new BmdParser(stream).Parse().PointLights, Has.Count.EqualTo(1));
        }

        // Needs the game installed (WH3_DATA): New writes the same bytes as WH3's own empty prefabs
        [Test]
        public void An_empty_prefab_is_byte_identical_to_an_empty_vanilla_one()
        {
            var dataFolder = Environment.GetEnvironmentVariable("WH3_DATA");
            Assume.That(dataFolder != null && Directory.Exists(dataFolder), "set WH3_DATA");
            using var runner = new AssetEditorTestRunner([new BmdEditorPlugin()]);
            runner.CreateCaContainer();
            var loader = (IPackFileContainerLoader)runner.ServiceProvider.GetService(typeof(IPackFileContainerLoader))!;
            var pack = runner.PackFileService.AddContainer(loader.CreateFromPackFile(Shared.Core.PackFiles.Models.PackFileContainerType.Normal, Path.Combine(dataFolder!, "data.pack"), true))!;

            var vanilla = runner.PackFileService.FindFile(@"prefabs\brt_nature_edge_04.bmd", pack)!.DataSource.ReadData();
            Assert.That(BmdWriter.Write(BmdElementFactory.CreateEmptyPrefab()), Is.EqualTo(vanilla));
        }
    }
}
