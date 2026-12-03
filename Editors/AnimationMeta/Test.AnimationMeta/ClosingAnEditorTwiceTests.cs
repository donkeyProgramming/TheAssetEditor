using AssetEditor.Services;
using Editors.AnimationMeta;
using Editors.AnimationMeta.Presentation;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Commands;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.AnimationMeta
{
    // A second close request for a tab that is already closed (v0.79 crashed with RemoveAt(-1)) does nothing
    public class ClosingAnEditorTwiceTests
    {
        [Test]
        public void TheSecondClose_IsIgnored()
        {
            var runner = new AssetEditorTestRunner([new AnimationMetaPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(PathHelper.GetDataFile("Throt.pack"), false);
            var file = runner.PackFileService.FindFile(@"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta")!;
            var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute<MetaDataEditorViewModel>(file, AnimationMetaPlugin.MetaEditor);
            var editors = (EditorManager)runner.ServiceProvider.GetRequiredService<IEditorManager>();

            editors.CloseTool(editor);

            Assert.DoesNotThrow(() => editors.CloseTool(editor));
            Assert.That(editors.CurrentEditorsList, Does.Not.Contain(editor));
        }
    }
}
