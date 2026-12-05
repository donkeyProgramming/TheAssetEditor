using System.IO;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.GameFormats.Animation;
using Test.TestingUtility.Shared;
using Editors.AnimatioReTarget;

namespace Test.AnimatioReTarget
{
    // Vanilla WH3 animations and skeletons, read from the packs in WH3_DATA (tests skip without it).
    // Paths are relative to animations\, as in "skeletons/humanoid01.anim".
    static class VanillaAnimations
    {
        static AssetEditorTestRunner? s_runner;

        public static readonly string[] HumanoidRigs = ["humanoid01", "humanoid01b", "humanoid01c", "humanoid01d", "humanoid01e"];

        // Walks, attacks, an idle and a canter on three humanoid rigs, each onto every other rig, with and without relative scale
        public static IEnumerable<TestCaseData> HumanoidActionCases()
        {
            var paths = new[]
            {
                "humanoid01c/2handed_axe/locomotion/hu1c_2ha_walk_01.anim",
                "humanoid01c/2handed_axe/attacks/hu1c_2ha_attack_01.anim",
                "humanoid01d/2handed_axe/locomotion/hu1d_2ha_walk_01.anim",
                "humanoid01d/2handed_axe/stand/hu1d_2ha_stand_idle_01.anim",
                "humanoid01e/celestial_general/locomotion/hu1e_celestial_general_walk_01.anim",
                "humanoid01e/celestial_general/attacks/hu1e_celestial_general_attack_01.anim",
                "humanoid01e/rider/warhorse/sword_lord/locomotion/hu1e_hr1_sword_lord_canter_01.anim",
            };
            foreach (var path in paths)
            {
                var source = path.Split('/')[0];
                foreach (var target in HumanoidRigs.Where(rig => rig != source))
                {
                    foreach (var relativeScale in new[] { false, true })
                        yield return new TestCaseData(path, target, relativeScale);
                }
            }
        }

        public static AnimationFile Load(string path)
        {
            var runner = Runner();
            var file = runner.PackFileService.FindFile("animations\\" + path.Replace('/', '\\'));
            Assert.That(file, Is.Not.Null, $"animations/{path} not found in the vanilla packs");
            return AnimationFile.Create(file!);
        }

        static AssetEditorTestRunner Runner()
        {
            var dataFolder = Environment.GetEnvironmentVariable("WH3_DATA");
            Assume.That(dataFolder != null && Directory.Exists(dataFolder), "set WH3_DATA");
            if (s_runner != null)
                return s_runner;

            var runner = new AssetEditorTestRunner([new AnimationRetargetPlugin()]);
            runner.CreateCaContainer();
            var loader = (IPackFileContainerLoader)runner.ServiceProvider.GetService(typeof(IPackFileContainerLoader))!;
            foreach (var pack in new[] { "anim.pack", "anim2.pack", "anim_3.pack" })
                runner.PackFileService.AddContainer(loader.CreateFromPackFile(PackFileContainerType.Normal, Path.Combine(dataFolder!, pack), true));
            return s_runner = runner;
        }
    }
}
