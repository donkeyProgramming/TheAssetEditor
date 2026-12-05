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
    [Apartment(ApartmentState.STA)]
    public class CscEditorNewTests
    {
        [Test]
        public void New_is_unsaved_and_the_first_save_asks_where()
        {
            using var runner = new AssetEditorTestRunner([new CscEditorPlugin()]);
            runner.CreateOutputPack();
            runner.Dialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>()))
                .Returns(new SaveDialogResult(true, null, @"composite_scene\my_scene.csc"));
            var editor = (CscEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(CscEditorPlugin.CscEditor);

            editor.NewCommand.Execute(null);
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
    }
}
