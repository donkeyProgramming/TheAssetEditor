using Shared.GameFormats.Animation;
using Test.TestingUtility.Shared;
using Editors.AnimatioReTarget;

namespace Test.AnimatioReTarget
{
    // Vanilla WH3 animations and skeletons, read from the packs in WH3_DATA (tests skip without it).
    // Paths are relative to animations\, as in "skeletons/humanoid01.anim".
    static class VanillaAnimations
    {
        // Only reads files, so every test shares one runner instead of booting one per animation; the packs themselves
        // come from VanillaPacks' cache. Locked in case NUnit ever runs these tests in parallel, and not a Lazy, which
        // would cache a failed load and fail every later test with it
        static readonly object s_lock = new();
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
            _ = VanillaPacks.DataFolder; // skip before booting anything
            lock (s_lock)
                return s_runner ??= CreateRunner();
        }

        static AssetEditorTestRunner CreateRunner()
        {
            var runner = new AssetEditorTestRunner([new AnimationRetargetPlugin()]);
            runner.CreateCaContainer();
            VanillaPacks.AddTo(runner, "anim.pack", "anim2.pack", "anim_3.pack");
            return runner;
        }
    }
}
