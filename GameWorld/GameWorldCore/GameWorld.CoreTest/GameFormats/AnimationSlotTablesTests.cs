using Shared.Core.Games;
using Shared.GameFormats.AnimationPack;

namespace GameWorld.Core.Test.GameFormats
{
    // The slot tables are data files embedded in Shared.GameFormats; a renamed or missing one only fails when it's read
    public class AnimationSlotTablesTests
    {
        [TestCase(Game.Warhammer2)]
        [TestCase(Game.Warhammer3)]
        [TestCase(Game.Troy)]
        [TestCase(Game.ThreeKingdoms)]
        public void EachGamesTable_Loads(Game game)
        {
            var slots = new BaseAnimationSlotHelper(game);

            Assert.That(slots.Values, Is.Not.Empty);
            Assert.That(slots.Values.Select(x => x.Value), Has.None.Empty);
            Assert.That(slots.GetfromValue("STAND")?.Id, Is.Not.Null);
        }
    }
}
