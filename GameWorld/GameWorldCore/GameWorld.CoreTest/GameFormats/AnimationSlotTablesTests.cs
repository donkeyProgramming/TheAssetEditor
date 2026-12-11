using Shared.Core.Settings;
using Shared.GameFormats.AnimationPack;

namespace GameWorld.Core.Test.GameFormats
{
    // The slot tables are data files embedded in Shared.GameFormats; a renamed or missing one only fails when it's read
    public class AnimationSlotTablesTests
    {
        [TestCase(GameTypeEnum.Warhammer2)]
        [TestCase(GameTypeEnum.Warhammer3)]
        [TestCase(GameTypeEnum.Troy)]
        [TestCase(GameTypeEnum.ThreeKingdoms)]
        public void EachGamesTable_Loads(GameTypeEnum game)
        {
            var slots = new BaseAnimationSlotHelper(game);

            Assert.That(slots.Values, Is.Not.Empty);
            Assert.That(slots.Values.Select(x => x.Value), Has.None.Empty);
            Assert.That(slots.GetfromValue("STAND")?.Id, Is.Not.Null);
        }
    }
}
