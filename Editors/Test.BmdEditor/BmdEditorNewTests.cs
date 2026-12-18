using Editors.BmdEditor;
using Editors.BmdEditor.Services;
using Editors.BmdEditor.ViewModels;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.GameFormats.Bmd;
using Test.TestingUtility.Shared;

namespace Test.BmdEditor
{
    public class BmdEditorNewTests
    {
        [Test]
        public void New_is_unsaved_and_the_first_save_asks_where()
        {
            using var runner = new AssetEditorTestRunner([new BmdEditorPlugin()]);
            runner.CreateOutputPack();
            runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>()))
                .Returns(new SaveDialogResult(true, null, @"prefabs\my_prefab.bmd"));
            var editor = (BmdEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(BmdEditorPlugin.BmdEditor);

            editor.NewFile();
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
            var pack = runner.PackFileService.AddContainer(loader.CreateFromPackFile(Shared.Core.Games.PackFileContainerType.Normal, Path.Combine(dataFolder!, "data.pack"), true))!;

            var vanilla = runner.PackFileService.FindFile(@"prefabs\brt_nature_edge_04.bmd", pack)!.DataSource.ReadData();
            Assert.That(BmdWriter.Write(BmdElementFactory.CreateEmptyPrefab()), Is.EqualTo(vanilla));
        }

        // The tab works on the new file from then on
        [Test]
        public void SaveAs_moves_the_tab_to_the_new_file()
        {
            using var runner = new AssetEditorTestRunner([new BmdEditorPlugin()]);
            runner.CreateOutputPack();
            var editor = (BmdEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(BmdEditorPlugin.BmdEditor);
            editor.NewFile();
            SaveTo(runner, @"prefabs\first.bmd");
            Assert.That(editor.Save(), Is.True);
            var first = editor.CurrentFile;
            var firstBytes = first.DataSource.ReadData();

            editor.AddPointLightCommand.Execute(null);
            SaveTo(runner, @"prefabs\second.bmd");
            Assert.That(editor.SaveAs(), Is.True);

            Assert.That(editor.CurrentFile, Is.SameAs(runner.PackFileService.FindFile(@"prefabs\second.bmd")));
            Assert.That(editor.DisplayName, Is.EqualTo("second.bmd"));
            Assert.That(editor.HasUnsavedChanges, Is.False);

            editor.AddPointLightCommand.Execute(null);
            var secondBytes = editor.CurrentFile.DataSource.ReadData();
            Assert.That(editor.Save(), Is.True);
            Assert.That(editor.CurrentFile.DataSource.ReadData(), Is.Not.EqualTo(secondBytes));
            Assert.That(first.DataSource.ReadData(), Is.EqualTo(firstBytes));
        }

        [Test]
        public void Refresh_asks_before_dropping_unsaved_edits()
        {
            using var runner = new AssetEditorTestRunner([new BmdEditorPlugin()]);
            runner.CreateOutputPack();
            var editor = (BmdEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(BmdEditorPlugin.BmdEditor);
            editor.NewFile();
            SaveTo(runner, @"prefabs\my_prefab.bmd");
            Assert.That(editor.Save(), Is.True);
            editor.AddPointLightCommand.Execute(null);

            runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.Cancel);
            editor.RefreshCommand.Execute(null);
            Assert.That(editor.BmdFile!.PointLights, Has.Count.EqualTo(1));
            Assert.That(editor.HasUnsavedChanges, Is.True);

            runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);
            editor.RefreshCommand.Execute(null);
            Assert.That(editor.BmdFile!.PointLights, Is.Empty);
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void The_status_says_what_was_saved()
        {
            using var runner = new AssetEditorTestRunner([new BmdEditorPlugin()]);
            runner.CreateOutputPack();
            var editor = (BmdEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(BmdEditorPlugin.BmdEditor);
            editor.NewFile();
            SaveTo(runner, @"prefabs\my_prefab.bmd");
            var announced = new List<string>();
            editor.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(editor.StatusText))
                    announced.Add(editor.StatusText);
            };

            Assert.That(editor.Save(), Is.True);

            Assert.That(announced, Is.EqualTo(new[] { "Saved my_prefab.bmd" }));
        }

        static void SaveTo(AssetEditorTestRunner runner, string path) =>
            runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, path));
    }
}
