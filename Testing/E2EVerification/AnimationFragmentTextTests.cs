using Editors.AnimationFragmentEditor.AnimationPack.Converters.AnimationFragmentConverter;
using Editors.Shared.Core.Editors.TextEditor;
using GameWorld.Core.Services;
using Moq;
using Shared.Core.ErrorHandling;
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
        public void Saving_the_text_unchanged_keeps_the_slot_ids(Game game, int slotId) =>
            AssertSavingTheTextUnchangedKeepsTheBytes(game, new AnimationSetEntry
            {
                Slot = new AnimationSlotType(slotId, "NOT_WRITTEN"),
                AnimationFile = "animations/test.anim",
                Skeleton = "humanoid01",
            });

        [TestCase("", false)]
        [TestCase("kept", false)]
        [TestCase("", true)]
        [TestCase("kept & <escaped>", true)]
        public void Saving_the_text_unchanged_keeps_each_entrys_comment_and_ignore_flag(string comment, bool ignore) =>
            AssertSavingTheTextUnchangedKeepsTheBytes(Game.Warhammer3, new AnimationSetEntry
            {
                Slot = new AnimationSlotType(12, "NOT_WRITTEN"),
                AnimationFile = "animations/test.anim",
                Skeleton = "humanoid01",
                Comment = comment,
                Ignore = ignore,
            });

        static void AssertSavingTheTextUnchangedKeepsTheBytes(Game game, AnimationSetEntry entry)
        {
            var fragment = new AnimationFragmentFile("test.frg", null!, game) { Skeletons = new StringArrayTable("humanoid01", "humanoid01") };
            fragment.Fragments.Add(entry);
            var bytes = fragment.ToByteArray();

            var skeletons = new Mock<ISkeletonAnimationLookUpHelper>();
            skeletons.Setup(x => x.GetSkeletonFileFromName(It.IsAny<string>())).Returns(new AnimationFile());
            var packs = new Mock<IPackFileService>();
            packs.Setup(x => x.FindFile(It.IsAny<string>(), It.IsAny<IPackFileContainer?>())).Returns(PackFile.CreateFromBytes("test.anim", []));

            var problems = new ErrorList();
            var converter = new AnimationFragmentFileToXmlConverter(skeletons.Object, game, problems);
            var saved = converter.ToBytes(converter.GetText(bytes), "test.frg", packs.Object, out var error);

            Assert.That(error?.Text, Is.Null);
            Assert.That(saved, Is.EqualTo(bytes));
            Assert.That(problems.Errors, Is.Empty, "everything the fragment names exists");
        }

        static string Fragment(string blendInTime = "0.5", string weaponBone = "True, False, False, False, False, False") => $"""
            <Animation skeleton="humanoid01">
              <AnimationFragmentEntry Slot="STAND">
                <File Value="animations/test.anim" />
                <Meta Value="" />
                <Sound Value="" />
                <BlendInTime Value="{blendInTime}" />
                <SelectionWeight Value="1" />
                <Unknown>0</Unknown>
                <WeaponBone>{weaponBone}</WeaponBone>
              </AnimationFragmentEntry>
            </Animation>
            """;

        static ITextConverter.SaveError? Error(string text)
        {
            var converter = new AnimationFragmentFileToXmlConverter(Mock.Of<ISkeletonAnimationLookUpHelper>(), Game.Warhammer2, new ErrorList());
            converter.ToBytes(text, "test.frg", Mock.Of<IPackFileService>(), out var error);
            return error;
        }

        [Test]
        public void A_value_of_the_wrong_kind_is_an_error_on_its_line()
        {
            var error = Error(Fragment(blendInTime: "half"));

            Assert.That(error?.ErrorLineNumber, Is.EqualTo(6));
            Assert.That(error!.Text, Is.Not.Empty);
        }

        [Test]
        public void An_invalid_entry_is_an_error_on_the_line_it_starts()
        {
            Assert.That(Error(Fragment(weaponBone: "True"))?.ErrorLineNumber, Is.EqualTo(2));
        }
    }
}
