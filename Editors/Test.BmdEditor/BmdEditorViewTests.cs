using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Editors.BmdEditor;
using Editors.BmdEditor.ViewModels;
using Editors.BmdEditor.Views;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Test.TestingUtility.Shared;

namespace Test.BmdEditor
{
    [Apartment(ApartmentState.STA)]
    public class BmdEditorViewTests
    {
        // Opening a menu or Ctrl+S writes the value being typed this way, without the box losing the focus
        [Test]
        public void A_typed_value_counts_as_a_change_before_the_box_loses_the_focus()
        {
            using var runner = new AssetEditorTestRunner([new BmdEditorPlugin()]);
            runner.CreateOutputPack();
            runner.Dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(true, "env_dust"));
            runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, @"prefabs\my_prefab.bmd"));
            var editor = (BmdEditorViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(BmdEditorPlugin.BmdEditor);
            editor.NewFile();
            editor.AddVfxCommand.Execute(null);
            Assert.That(editor.Save(), Is.True);

            var view = new BmdEditorView { DataContext = editor };
            view.Measure(new Size(1000, 800));
            view.Arrange(new Rect(0, 0, 1000, 800));
            view.UpdateLayout();
            var path = Find(view, "Vfx.VfxString");
            path.Text = "env_smoke";
            path.GetBindingExpression(TextBox.TextProperty).UpdateSource();

            Assert.That(editor.BmdFile!.VfxInfos.Single().VfxString, Is.EqualTo("env_smoke"));
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        static TextBox Find(DependencyObject parent, string path) => Descendants(parent).OfType<TextBox>()
            .Single(x => BindingOperations.GetBinding(x, TextBox.TextProperty)?.Path.Path == path);

        static IEnumerable<DependencyObject> Descendants(DependencyObject parent) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(parent))
            .Select(x => VisualTreeHelper.GetChild(parent, x))
            .SelectMany(x => Descendants(x).Prepend(x));
    }
}
