using Editors.AnimationFragmentEditor;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;

namespace E2EVerification
{
    public class UnreadableTextFileTests
    {
        static IEnumerable<TestCaseData> Viewers()
        {
            yield return new TestCaseData("broken.anim", AnimationFragmentEditorPlugin.AnimTextEditor);
            yield return new TestCaseData("broken.bone_inv_trans_mats", AnimationFragmentEditorPlugin.InvBoneTextEditor);
        }

        [TestCaseSource(nameof(Viewers))]
        public void A_file_that_cant_be_shown_as_text_fails_to_open_and_leaves_no_tab(string name, EditorId viewer)
        {
            using var runner = new AppTestRunner();
            var output = runner.CreateOutputPack();
            runner.PackFileService.AddFilesToPack(output, [new NewPackFileEntry("animations", PackFile.CreateFromBytes(name, [1, 2, 3]))]);
            var file = runner.PackFileService.FindFile($@"animations\{name}")!;

            Assert.That(() => runner.CommandFactory.Create<OpenEditorCommand>().Execute(file, viewer), Throws.InvalidOperationException);

            Assert.That(runner.ServiceProvider.GetRequiredService<IEditorManager>().GetAllEditors(), Is.Empty);
        }
    }
}
