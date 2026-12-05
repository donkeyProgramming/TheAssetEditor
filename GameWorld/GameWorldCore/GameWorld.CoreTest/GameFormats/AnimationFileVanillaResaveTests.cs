using GameWorld.Core.Test.Vfx;
using Shared.ByteParsing;
using Shared.GameFormats.Animation;

namespace GameWorld.Core.Test.GameFormats
{
    // Needs the game installed (WH3_DATA). A vanilla file before version 8, read and written straight back,
    // comes back byte for byte.
    public class AnimationFileVanillaResaveTests
    {
        [Test]
        public void Warhammer3_Version7Animations_SaveBackUnchanged()
        {
            using var packs = VanillaPacks.Load("anim.pack", "anim2.pack", "anim_3.pack");
            var containers = packs.Containers;
            var files = containers.SelectMany(c => c.GetAllFiles())
                .Where(x => x.Key.EndsWith(".anim", StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.Key)
                .Where((_, i) => i % 10 == 0)
                .ToList();

            int checkedFiles = 0, identical = 0;
            var failures = new List<string>();
            foreach (var (path, packFile) in files)
            {
                var original = packFile.DataSource.ReadData();
                if (original.Length < 4 || BitConverter.ToUInt32(original, 0) is not (5 or 6 or 7))
                    continue;

                checkedFiles++;
                try
                {
                    var saved = AnimationFile.ConvertToBytes(AnimationFile.Create(new ByteChunk(original)));
                    if (saved.AsSpan().SequenceEqual(original))
                        identical++;
                    else
                        failures.Add(path);
                }
                catch (Exception e)
                {
                    failures.Add($"{path}: {e.Message}");
                }
            }

            TestContext.Out.WriteLine($"{checkedFiles} files: {identical} byte-identical, {failures.Count} not");
            foreach (var line in failures.Take(20))
                TestContext.Out.WriteLine("  " + line);
            Assert.That(checkedFiles, Is.GreaterThan(100));
            Assert.That(failures, Is.Empty);
        }
    }
}
