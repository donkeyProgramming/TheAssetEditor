using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.AnimationPack;
using Shared.GameFormats.AnimationPack.AnimPackFileTypes;
using Shared.GameFormats.AnimationPack.AnimPackFileTypes.Wh3;

namespace GameWorld.Core.Test.GameFormats
{
    public class AnimationPackSerializerTests
    {
        [Test]
        public void ChildThatFailsToParse_KeepsOnlyItsOwnBytes()
        {
            byte[] brokenChild = [0xDE, 0xAD, 0xBE, 0xEF];
            byte[] otherChild = [0x11, 0x22, 0x33];
            var source = new AnimationPackFileDatabase("test.animpack");
            source.AddFile(new UnknownAnimFile("broken.bin", brokenChild));     // .bin at the root goes to the db parser, which fails on this
            source.AddFile(new UnknownAnimFile("other.unknown", otherChild));
            var packBytes = AnimationPackSerializer.ConvertToBytes(source);
            var packFile = PackFile.CreateFromBytes("test.animpack", packBytes);
            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.GetFullPath(packFile, It.IsAny<IPackFileContainer?>())).Returns("test.animpack");

            var loaded = AnimationPackSerializer.Load(packFile.DataSource.ReadDataAsChunk(), packFileService.Object.GetFullPath(packFile));

            var files = loaded.Files.ToArray();
            Assert.That(files, Has.Length.EqualTo(2));
            Assert.That(files[0], Is.InstanceOf<UnknownAnimFile>());
            Assert.That(files[0].ToByteArray(), Is.EqualTo(brokenChild));
            Assert.That(files[1].ToByteArray(), Is.EqualTo(otherChild));
            Assert.That(AnimationPackSerializer.ConvertToBytes(loaded), Is.EqualTo(packBytes));
        }

        [Test]
        public void ASetCanChangeBetweenThreeKingdomsAndWarhammer3()
        {
            static byte[] Set(uint version) => new AnimationBinWh3("set.bin") { TableVersion = version }.ToByteArray();
            var set = new AnimationBinWh3("set.bin", Set(2));

            set.CreateFromBytes(Set(4));

            Assert.That(set.ToByteArray(), Is.EqualTo(Set(4)));
        }

        // Warhammer II's slot list has WALL_ATTACK_1 at 501, which Troy's doesn't, so every later slot is named one off
        // when the AnimPack is read with Troy's list
        [TestCase(Game.Warhammer2, 600)]
        [TestCase(Game.Warhammer2, 12)]
        [TestCase(Game.Troy, 600)]
        public void FrgSlots_AreNamedByTheGameOfThePackTheAnimPackIsIn(Game game, int slotId)
        {
            var (packFile, packFileService, packBytes) = AnimPackWithOneFrg(slotId, game);

            var loaded = AnimationPackSerializer.Load(packFile, packFileService);

            var fragment = (AnimationFragmentFile)loaded.Files.Single();
            Assert.That(fragment.Fragments.Single().Slot.Value, Is.EqualTo(AnimationSlots.For(game).GetFromId(slotId).Value));
            Assert.That(AnimationPackSerializer.ConvertToBytes(loaded), Is.EqualTo(packBytes));
        }

        [Test]
        public void AFrgSlotPastTheEndOfTheList_StillLoads_AndSavesItsId()
        {
            var (packFile, packFileService, packBytes) = AnimPackWithOneFrg(99999, Game.Warhammer2);

            var loaded = AnimationPackSerializer.Load(packFile, packFileService);

            Assert.That(loaded.Files.Single(), Is.InstanceOf<AnimationFragmentFile>());
            Assert.That(AnimationPackSerializer.ConvertToBytes(loaded), Is.EqualTo(packBytes));
        }

        static (PackFile PackFile, IPackFileService PackFileService, byte[] PackBytes) AnimPackWithOneFrg(int slotId, Game game)
        {
            var fragment = new AnimationFragmentFile("animations/test.frg", null!, game) { Skeletons = new StringArrayTable("humanoid01", "humanoid01") };
            fragment.Fragments.Add(new AnimationSetEntry { Slot = new AnimationSlotType(slotId, "NOT_WRITTEN"), AnimationFile = "animations/test.anim", Skeleton = "humanoid01" });
            var source = new AnimationPackFileDatabase("test.animpack");
            source.AddFile(fragment);
            var packBytes = AnimationPackSerializer.ConvertToBytes(source);

            var packFile = PackFile.CreateFromBytes("test.animpack", packBytes);
            var container = new Mock<IPackFileContainer>();
            container.Setup(x => x.PackFileSettings).Returns(new PackFileSettings { Game = game });
            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.GetFullPath(packFile, It.IsAny<IPackFileContainer?>())).Returns("test.animpack");
            packFileService.Setup(x => x.GetPackFileContainer(packFile)).Returns(container.Object);
            return (packFile, packFileService.Object, packBytes);
        }
    }
}
