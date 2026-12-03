using Editors.AnimationMeta;
using Editors.AnimationMeta.SuperView;
using Editors.Shared.Core.Common.BaseControl;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.PackFiles.Models;
using Shared.Core.ToolCreation;
using Shared.GameFormats.AnimationPack;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.AnimationMeta
{
    // SuperView on Throt.pack's skv_throt with ATTACK_5 selected, as the SuperView tests start
    static class ThrotSuperView
    {
        public static (AssetEditorTestRunner Runner, IPackFileContainer Output, SuperViewViewModel SuperView) Open()
        {
            var runner = new AssetEditorTestRunner([new AnimationMetaPlugin()]);
            runner.CreateCaContainer();
            var output = runner.LoadPackFile(PathHelper.GetDataFile("Throt.pack"), true)!;

            var superView = (SuperViewViewModel)runner.ServiceProvider.GetRequiredService<IEditorManager>().Create(AnimationMetaPlugin.SuperViewEditor)!;
            superView.Load(new AnimationToolInput
            {
                Mesh = runner.PackFileService.FindFile(@"variantmeshes\variantmeshdefinitions\skv_throt.variantmeshdefinition")!,
                FragmentName = @"animations/database/battle/bin/hu17_dlc16_throt.bin",
                AnimationSlot = DefaultAnimationSlotTypeHelper.GetfromValue("ATTACK_5"),
            });
            return (runner, output, superView);
        }
    }
}
