using AssetEditor.Hosting;
using Editors.AnimationMeta;
using Editors.AnimationMeta.Presentation;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.AnimationMeta
{
    // Closing a pack that has a file open in an editor asks first; answering No keeps the pack and its editors open
    public class ClosingAPackWithOpenEditorsTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void TheAnswer_DecidesWhetherThePackAndItsEditorsClose(bool answer)
        {
            using var runner = new AssetEditorTestRunner([new MetaEditorPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(PathHelper.GetDataFile("Throt.pack"), false);
            var file = runner.PackFileService.FindFile(@"animations/battle/humanoid17/throt_whip_catcher/attacks/hu17_whip_catcher_attack_05.anm.meta")!;
            var pack = runner.PackFileService.GetPackFileContainer(file)!;
            var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute<MetaDataEditorViewModel>(file, MetaEditorPlugin.MetaEditor);

            var editors = (EditorManager)runner.ServiceProvider.GetRequiredService<IEditorManager>();
            var asked = 0;
            runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(() => { asked++; return answer ? ShowMessageBoxResult.OK : ShowMessageBoxResult.Cancel; });
            runner.PackFileService.UnloadPackContainer(pack);

            Assert.That(asked, Is.EqualTo(1));
            Assert.That(runner.PackFileService.GetActiveGamePackFileContainers().Contains(pack), Is.EqualTo(!answer));
            Assert.That(editors.CurrentEditorsList.Contains(editor), Is.EqualTo(!answer));
        }
    }
}
