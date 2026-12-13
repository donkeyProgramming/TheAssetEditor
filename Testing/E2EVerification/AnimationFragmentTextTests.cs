using Editors.AnimationFragmentEditor.AnimationPack.Converters.AnimationFragmentConverter;
using GameWorld.Core.Services;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.Animation;
using Shared.GameFormats.AnimationPack;
using Shared.GameFormats.AnimationPack.AnimPackFileTypes;
using Game = Shared.Core.Games.Game;

namespace E2EVerification
{
    public class AnimationFragmentTextTests
    {
        // Warhammer 2's list has WALL_ATTACK_1 at 501, which Troy's doesn't, so every later slot differs by one
        [TestCase(Game.Warhammer2, 12)]
        [TestCase(Game.Warhammer2, 501)]
        [TestCase(Game.Warhammer2, 600)]
        [TestCase(Game.Troy, 600)]
        [TestCase(Game.Troy, 1989)]
        [TestCase(Game.Rome2, 600)]
        public void Saving_the_text_unchanged_keeps_the_slot_ids(Game game, int slotId)
        {
            var fragment = new AnimationFragmentFile("test.frg", null!, game) { Skeletons = new StringArrayTable("humanoid01", "humanoid01") };
            fragment.Fragments.Add(new AnimationSetEntry
            {
                Slot = new AnimationSlotType(slotId, "NOT_WRITTEN"),
                AnimationFile = "animations/test.anim",
                Skeleton = "humanoid01",
            });
            var bytes = fragment.ToByteArray();

            // Everything the fragment names exists, so saving shows no warnings
            var skeletons = new Mock<ISkeletonAnimationLookUpHelper>();
            skeletons.Setup(x => x.GetSkeletonFileFromName(It.IsAny<string>())).Returns(new AnimationFile());
            var packs = new Mock<IPackFileService>();
            packs.Setup(x => x.FindFile(It.IsAny<string>(), It.IsAny<IPackFileContainer?>())).Returns(PackFile.CreateFromBytes("test.anim", []));

            var converter = new AnimationFragmentFileToXmlConverter(skeletons.Object, game);
            var saved = converter.ToBytes(converter.GetText(bytes), "test.frg", packs.Object, out var error);

            Assert.That(error?.Text, Is.Null);
            Assert.That(saved, Is.EqualTo(bytes));
        }
    }
}
