using Editors.AnimationFragmentEditor;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    public class UnreadableTextFileTests
    {
        [Test]
        public void A_file_that_cant_be_shown_as_text_opens_empty_with_a_message()
        {
            using var runner = new AppTestRunner();
            var output = runner.CreateOutputPack();
            runner.PackFileService.AddFilesToPack(output, [new NewPackFileEntry("animations", PackFile.CreateFromBytes("broken.anim", [1, 2, 3]))]);
            var file = runner.PackFileService.FindFile(@"animations\broken.anim")!;

            var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute(file, AnimationFragmentEditorPlugin.AnimTextEditor);

            runner.Dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            Assert.That(editor!.GetType().GetProperty("Text")!.GetValue(editor), Is.EqualTo(""));
            Assert.That(((ISaveableEditor)editor).HasUnsavedChanges, Is.False);
        }
    }
}
