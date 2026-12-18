using Editors.CscEditor;
using Editors.CscEditor.Data;
using Editors.CscEditor.ViewModels;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Test.TestingUtility.Shared;

namespace Test.CscEditor
{
    public class CscEditorNewTests
    {
        [Test]
        public void New_is_unsaved_and_the_first_save_asks_where()
        {
            using var runner = new AssetEditorTestRunner([new CscEditorPlugin()]);
            runner.CreateOutputPack();
            runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>()))
                .Returns(new SaveDialogResult(true, null, @"composite_scene\my_scene.csc"));
            var editor = (CscEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(CscEditorPlugin.CscEditor);

            editor.NewFile();
            Assert.That(editor.SceneData, Is.Not.Null);
            Assert.That(editor.HasUnsavedChanges, Is.True);

            editor.AddPointLightCommand.Execute(null);
            Assert.That(editor.Save(), Is.True);

            var saved = runner.PackFileService.FindFile(@"composite_scene\my_scene.csc");
            Assert.That(saved, Is.Not.Null);
            Assert.That(editor.CurrentFile, Is.SameAs(saved));
            Assert.That(editor.DisplayName, Is.EqualTo("my_scene.csc"));
            Assert.That(editor.HasUnsavedChanges, Is.False);
            Assert.That(CscScene.Load(saved!.DataSource.ReadData()).Elements.Single().Kind, Is.EqualTo(CscElementKind.PointLight));
        }

        // The tab works on the new file from then on
        [Test]
        public void SaveAs_moves_the_tab_to_the_new_file()
        {
            using var runner = new AssetEditorTestRunner([new CscEditorPlugin()]);
            runner.CreateOutputPack();
            var editor = (CscEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(CscEditorPlugin.CscEditor);
            editor.NewFile();
            SaveTo(runner, @"composite_scene\first.csc");
            Assert.That(editor.Save(), Is.True);
            var first = editor.CurrentFile;
            var firstBytes = first.DataSource.ReadData();

            editor.AddPointLightCommand.Execute(null);
            SaveTo(runner, @"composite_scene\second.csc");
            Assert.That(editor.SaveAs(), Is.True);

            Assert.That(editor.CurrentFile, Is.SameAs(runner.PackFileService.FindFile(@"composite_scene\second.csc")));
            Assert.That(editor.DisplayName, Is.EqualTo("second.csc"));
            Assert.That(editor.HasUnsavedChanges, Is.False);

            editor.AddPointLightCommand.Execute(null);
            var secondBytes = editor.CurrentFile.DataSource.ReadData();
            Assert.That(editor.Save(), Is.True);
            Assert.That(editor.CurrentFile.DataSource.ReadData(), Is.Not.EqualTo(secondBytes));
            Assert.That(first.DataSource.ReadData(), Is.EqualTo(firstBytes));
        }

        [Test, Apartment(ApartmentState.STA)]
        public void Delete_asks_first_and_undoes()
        {
            using var runner = new AssetEditorTestRunner([new CscEditorPlugin()]);
            runner.CreateOutputPack();
            var editor = (CscEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(CscEditorPlugin.CscEditor);
            editor.NewFile();
            Assert.That(editor.CanDelete, Is.False);

            editor.AddPointLightCommand.Execute(null);
            editor.SelectedElement = editor.RootElements.Single();
            Assert.That(editor.CanDelete, Is.True);

            runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.Cancel);
            editor.Delete();
            Assert.That(editor.SceneData!.Elements, Has.Count.EqualTo(1));

            runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);
            editor.Delete();
            Assert.That(editor.SceneData!.Elements, Is.Empty);
            Assert.That(editor.CanDelete, Is.False);

            editor.Undo();
            Assert.That(editor.SceneData!.Elements, Has.Count.EqualTo(1));
        }

        static void SaveTo(AssetEditorTestRunner runner, string path) =>
            runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, path));
    }
}
