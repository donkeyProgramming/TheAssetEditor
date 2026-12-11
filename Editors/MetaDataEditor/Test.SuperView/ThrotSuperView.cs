using Editors.AnimationMeta;
using Editors.SuperView;
using Editors.Shared.Core.Common.BaseControl;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.ToolCreation;
using Shared.GameFormats.AnimationPack;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.SuperView
{
    // SuperView on Throt.pack's skv_throt with ATTACK_5 selected, as the SuperView tests start
    static class ThrotSuperView
    {
        public static (AssetEditorTestRunner Runner, IPackFileContainer Output, SuperViewViewModel SuperView) Open()
        {
            var runner = new AssetEditorTestRunner([new SuperViewPlugin()]);
            runner.CreateCaContainer();
            var output = runner.LoadPackFile(PathHelper.GetDataFile("Throt.pack"), true)!;

            var superView = (SuperViewViewModel)runner.ServiceProvider.GetRequiredService<IEditorManager>().Create(SuperViewPlugin.SuperViewEditor)!;
            superView.Load(new AnimationToolInput
            {
                Mesh = runner.PackFileService.FindFile(@"variantmeshes\variantmeshdefinitions\skv_throt.variantmeshdefinition")!,
                FragmentName = @"animations/database/battle/bin/hu17_dlc16_throt.bin",
                AnimationSlot = AnimationSlots.For(GameTypeEnum.Warhammer2).GetfromValue("ATTACK_5"),
            });
            return (runner, output, superView);
        }
    }
}
