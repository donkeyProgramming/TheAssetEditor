using Editors.AnimationFragmentEditor.AnimationPack;
using Editors.Shared.Core.Common.BaseControl;
using Editors.SuperView;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Editors;
using Shared.Core.Games;
using Shared.GameFormats.AnimationPack;
using Test.TestingUtility.TestUtility;

namespace E2EVerification
{
    public class OpenAnimPackFromAnimationToolTests
    {
        // Two copies of one AnimPack would save over each other
        [Test]
        public void Opening_the_fragment_twice_uses_one_tab()
        {
            using var runner = new AppTestRunner();
            runner.CreateCaContainer();
            runner.LoadPackFile(PathHelper.GetDataFile("Throt.pack"), true);
            var editors = runner.ServiceProvider.GetRequiredService<IEditorManager>();
            var superView = (SuperViewViewModel)editors.Create(SuperViewPlugin.SuperViewEditor);
            superView.Load(new AnimationToolInput
            {
                Mesh = runner.PackFileService.FindFile(@"variantmeshes\variantmeshdefinitions\skv_throt.variantmeshdefinition")!,
                FragmentName = @"animations/database/battle/bin/hu17_dlc16_throt.bin",
                AnimationSlot = AnimationSlots.For(Game.Warhammer2).GetfromValue("ATTACK_5"),
            });

            superView.SceneObjects[0].ViewFragment();
            var animPack = editors.GetCurrentEditor();
            Assert.That(animPack, Is.TypeOf<AnimPackViewModel>());

            editors.SetEditorAsCurrent(superView);
            superView.SceneObjects[0].ViewFragment();
            Assert.That(editors.GetCurrentEditor(), Is.SameAs(animPack));
        }
    }
}
