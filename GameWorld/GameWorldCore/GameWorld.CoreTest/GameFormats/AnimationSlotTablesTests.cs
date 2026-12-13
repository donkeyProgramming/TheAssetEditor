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

        // The counts of the lists RPFM uses. Reading a set with a slot past the end of its game's table throws.
        [TestCase(Game.Warhammer2, 1984)]
        [TestCase(Game.Warhammer3, 2292)]
        [TestCase(Game.Troy, 1990)]
        [TestCase(Game.ThreeKingdoms, 1746)]
        public void EachGamesTable_IsComplete(Game game, int count)
        {
            Assert.That(AnimationSlots.For(game).GetfromValue("BEAM_TEST_LOOPED")?.Id, Is.EqualTo(count - 1));
        }
    }
}
