using GameWorld.Core.Animation;
using GameWorld.Core.Services;
using Microsoft.Xna.Framework;
using Moq;
using Shared.ByteParsing;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.GameFormats.Animation;
using Shared.GameFormats.RigidModel.Transforms;
using Shared.TestUtility;

namespace GameWorld.Core.Test.Services
{
    // The initial load reads two packs. The first loads; reading the second's animation is held until the test
    // releases it, so the helper is mid-load with some data in it, as it is during startup.
    internal class SkeletonAnimationLookUpHelperTests
    {
        // A call that waited for the initial load would never return here: the load is held until the end of the test
        static readonly TimeSpan CallLimit = TimeSpan.FromSeconds(10);

        const string LoadedAnimation = @"animations\battle\human\idle.anim";
        const string HeldAnimation = @"animations\battle\dwarf\idle.anim";

        [Test]
        public void GetAnimationsForSkeleton_DoesNotWaitForInitialLoad_WhenDataAlreadyExists()
        {
            var held = new HeldSource(AnimBytes("dwarf_skeleton"));
            var helper = Create(held);
            try
            {
                Assert.That(held.Entered.Wait(CallLimit), Is.True, "the second pack's animation was read");

                var call = Task.Run(() => helper.GetAnimationsForSkeleton("human_skeleton").Select(x => x.AnimationFile).ToList());

                Assert.That(call.Wait(CallLimit), Is.True, "returned while the initial load was still held");
                Assert.That(call.Result, Is.EqualTo(new[] { LoadedAnimation }));
            }
            finally
            {
                held.Release.Set();
                helper.Dispose();
            }
        }

        [Test]
        public async Task GetAnimationsForSkeleton_WaitsForInitialLoad_WhenDataMissing()
        {
            var held = new HeldSource(AnimBytes("dwarf_skeleton"));
            var helper = Create(held);
            try
            {
                Assert.That(held.Entered.Wait(CallLimit), Is.True, "the second pack's animation was read");

                // What the call saw when it returned. One that didn't wait would see nothing yet: the held pack is
                // the only one with dwarf_skeleton's animation
                var pendingCall = Task.Run(() => helper.GetAnimationsForSkeleton("dwarf_skeleton").Select(x => x.AnimationFile).ToList());

                // Only gives the call time to start. If it starts after the release instead, it must still return
                // the animation, so a slow machine can't fail this
                await Task.Delay(100);
                held.Release.Set();

                var completed = await Task.WhenAny(pendingCall, Task.Delay(CallLimit));
                Assert.That(completed, Is.SameAs(pendingCall));
                Assert.That(await pendingCall, Is.EqualTo(new[] { HeldAnimation }));
            }
            finally
            {
                held.Release.Set();
                helper.Dispose();
            }
        }

        // Another game's packs, loaded for reference, mustn't supply the active game's animations
        [TestCase(false, ExpectedResult = new string[0])]
        [TestCase(true, ExpectedResult = new[] { LoadedAnimation })]
        public async Task<string[]> AddedPack_IsIndexedOnlyForTheActiveGame(bool isActiveGame)
        {
            var added = PackFileServiceTestHelper.CreatePackFile("added");
            added.AddOrUpdateFile(LoadedAnimation, new PackFile("idle.anim", new MemorySource(AnimBytes("human_skeleton"))));

            var packFileService = new Mock<IPackFileService>(MockBehavior.Strict);
            var activePacks = new List<IPackFileContainer>();
            packFileService.Setup(x => x.GetActiveGamePackFileContainers()).Returns(activePacks);
            packFileService.Setup(x => x.FindAllWithExtention(".anim", added))
                .Returns(() => added.FindAllWithExtention(".anim"));
            Action<PackFileContainerAddedEvent>? onAdded = null;
            var eventHub = new Mock<IGlobalEventHub>();
            eventHub.Setup(x => x.Register(It.IsAny<object>(), It.IsAny<Action<PackFileContainerAddedEvent>>()))
                .Callback<object, Action<PackFileContainerAddedEvent>>((_, action) => onAdded = action);
            using var helper = new SkeletonAnimationLookUpHelper(packFileService.Object, eventHub.Object);
            await helper.WhenUpdatesDone().WaitAsync(CallLimit);

            if (isActiveGame)
                activePacks.Add(added);
            onAdded!(new PackFileContainerAddedEvent(added));
            await helper.WhenUpdatesDone().WaitAsync(CallLimit);

            return helper.GetAnimationsForSkeleton("human_skeleton").Select(x => x.AnimationFile).ToArray();
        }

        static SkeletonAnimationLookUpHelper Create(HeldSource held)
        {
            var loaded = PackFileServiceTestHelper.CreatePackFile("loaded");
            loaded.AddOrUpdateFile(LoadedAnimation, new PackFile("idle.anim", new MemorySource(AnimBytes("human_skeleton"))));
            var heldPack = PackFileServiceTestHelper.CreatePackFile("held");
            heldPack.AddOrUpdateFile(HeldAnimation, new PackFile("idle.anim", held));

            var packFileService = new Mock<IPackFileService>(MockBehavior.Strict);
            packFileService.Setup(x => x.GetActiveGamePackFileContainers()).Returns([loaded, heldPack]);
            packFileService.Setup(x => x.FindAllWithExtention(It.IsAny<string>(), It.IsAny<IPackFileContainer>()))
                .Returns((string extension, IPackFileContainer pack) => ((PackFileContainer)pack).FindAllWithExtention(extension));
            return new SkeletonAnimationLookUpHelper(packFileService.Object, new Mock<IGlobalEventHub>().Object);
        }

        static byte[] AnimBytes(string skeletonName)
        {
            var skeletonFile = new AnimationFile();
            skeletonFile.Header.SkeletonName = skeletonName;
            skeletonFile.Bones = [new() { Id = 0, Name = "root", ParentId = -1 }];
            var part = new AnimationFile.AnimationPart();
            part.DynamicFrames.Add(new AnimationFile.Frame { Transforms = [new RmvVector3(0, 0, 0)], Quaternion = [new RmvVector4(0, 0, 0, 1)] });
            skeletonFile.AnimationParts.Add(part);

            var clip = new AnimationClip();
            clip.DynamicFrames.Add(new AnimationClip.KeyFrame { Position = [Vector3.Zero], Rotation = [Quaternion.Identity], Scale = [Vector3.One] });
            var bytes = AnimationFile.ConvertToBytes(clip.ConvertToFileFormat(new GameSkeleton(skeletonFile, null)));
            Assert.That(bytes, Has.Length.LessThan(100), "shorter than the 100 bytes the helper peeks at, as a small new file is");
            return bytes;
        }

        // A short or empty in-memory .anim, as a mod being made can have, used to stop the initial load at its pack,
        // and every lookup after that rethrew the error
        [Test]
        public async Task InitialLoad_IndexesTheNextPack_AfterShortAndEmptyAnimations()
        {
            var broken = PackFileServiceTestHelper.CreatePackFile("broken");
            broken.AddOrUpdateFile(@"animations\battle\new\empty.anim", new PackFile("empty.anim", new MemorySource([])));
            broken.AddOrUpdateFile(@"animations\battle\new\stub.anim", new PackFile("stub.anim", new MemorySource([1, 2, 3])));
            var good = PackFileServiceTestHelper.CreatePackFile("good");
            good.AddOrUpdateFile(LoadedAnimation, new PackFile("idle.anim", new MemorySource(AnimBytes("human_skeleton"))));
            var packFileService = new Mock<IPackFileService>(MockBehavior.Strict);
            packFileService.Setup(x => x.GetActiveGamePackFileContainers()).Returns([broken, good]);
            packFileService.Setup(x => x.FindAllWithExtention(It.IsAny<string>(), It.IsAny<IPackFileContainer>()))
                .Returns((string extension, IPackFileContainer pack) => ((PackFileContainer)pack).FindAllWithExtention(extension));
            using var helper = new SkeletonAnimationLookUpHelper(packFileService.Object, new Mock<IGlobalEventHub>().Object);

            await helper.WhenUpdatesDone().WaitAsync(CallLimit);

            Assert.That(helper.GetAnimationsForSkeleton("human_skeleton").Select(x => x.AnimationFile), Is.EqualTo(new[] { LoadedAnimation }));
        }

        // A pack whose file can't be read at all (a pack changed on disk, say) is skipped, not the end of the load
        [Test]
        public async Task InitialLoad_IndexesTheNextPack_AfterOneThatCantBeRead()
        {
            var unreadable = PackFileServiceTestHelper.CreatePackFile("unreadable");
            unreadable.AddOrUpdateFile(@"animations\battle\gone\idle.anim", new PackFile("idle.anim", new UnreadableSource()));
            var good = PackFileServiceTestHelper.CreatePackFile("good");
            good.AddOrUpdateFile(LoadedAnimation, new PackFile("idle.anim", new MemorySource(AnimBytes("human_skeleton"))));
            var packFileService = new Mock<IPackFileService>(MockBehavior.Strict);
            packFileService.Setup(x => x.GetActiveGamePackFileContainers()).Returns([unreadable, good]);
            packFileService.Setup(x => x.FindAllWithExtention(It.IsAny<string>(), It.IsAny<IPackFileContainer>()))
                .Returns((string extension, IPackFileContainer pack) => ((PackFileContainer)pack).FindAllWithExtention(extension));
            using var helper = new SkeletonAnimationLookUpHelper(packFileService.Object, new Mock<IGlobalEventHub>().Object);

            await helper.WhenUpdatesDone().WaitAsync(CallLimit);

            Assert.That(helper.GetAnimationsForSkeleton("human_skeleton").Select(x => x.AnimationFile), Is.EqualTo(new[] { LoadedAnimation }));
        }

        const string ModSkeleton = @"animations\skeletons\mod_skeleton.anim";
        const string WalkAnimation = @"animations\battle\human\walk.anim";

        // Deleting one file used to unload every animation and skeleton of its pack
        [Test]
        public async Task DeletingAFile_RemovesOnlyThatFile()
        {
            using var setup = await PackSetup.Create();

            setup.PackFileService.DeleteFile(setup.Pack, setup.File(LoadedAnimation));
            await setup.UpdatesDone();

            Assert.That(setup.Animations("human_skeleton"), Is.EqualTo(new[] { WalkAnimation }));
            Assert.That(setup.Helper.GetAllSkeletonFileNames(), Is.EqualTo(new[] { ModSkeleton }));
        }

        [Test]
        public async Task DeletingAFolder_RemovesOnlyThatFolder()
        {
            using var setup = await PackSetup.Create();

            setup.PackFileService.DeleteFolder(setup.Pack, @"animations\battle");
            await setup.UpdatesDone();

            Assert.That(setup.Animations("human_skeleton"), Is.Empty);
            Assert.That(setup.Helper.GetAllSkeletonFileNames(), Is.EqualTo(new[] { ModSkeleton }));
        }

        [Test]
        public async Task RenamingAFile_IndexesItsNewPath()
        {
            using var setup = await PackSetup.Create();

            setup.PackFileService.RenameFile(setup.Pack, setup.File(LoadedAnimation), "idle_2.anim");
            await setup.UpdatesDone();

            Assert.That(setup.Animations("human_skeleton"), Is.EquivalentTo(new[] { WalkAnimation, @"animations\battle\human\idle_2.anim" }));
        }

        [Test]
        public async Task RenamingAnAnimationToAnotherType_RemovesIt()
        {
            using var setup = await PackSetup.Create();

            setup.PackFileService.RenameFile(setup.Pack, setup.File(LoadedAnimation), "idle.anim_backup");
            await setup.UpdatesDone();

            Assert.That(setup.Animations("human_skeleton"), Is.EqualTo(new[] { WalkAnimation }));
        }

        // MoveFile raises a removed and then an added event
        [Test]
        public async Task MovingAFile_IndexesItsNewPathAndKeepsTheRest()
        {
            using var setup = await PackSetup.Create();

            setup.PackFileService.MoveFile(setup.Pack, setup.File(LoadedAnimation), @"animations\battle\moved");
            await setup.UpdatesDone();

            Assert.That(setup.Animations("human_skeleton"), Is.EquivalentTo(new[] { WalkAnimation, @"animations\battle\moved\idle.anim" }));
            Assert.That(setup.Helper.GetAllSkeletonFileNames(), Is.EqualTo(new[] { ModSkeleton }));
        }

        // A list bound to the collection loses its selection when the selected item is removed, even if it's added back
        [Test]
        public async Task SavingAnAnimation_LeavesTheListsAlone()
        {
            using var setup = await PackSetup.Create();
            var animations = setup.Helper.GetAnimationsForSkeleton("human_skeleton");
            var skeletons = setup.Helper.GetAllSkeletonFileNames();
            var before = animations.ToList();
            var changes = 0;
            animations.CollectionChanged += (_, _) => changes++;
            skeletons.CollectionChanged += (_, _) => changes++;

            setup.PackFileService.SaveFile(setup.File(LoadedAnimation), AnimBytes("human_skeleton"));
            await setup.UpdatesDone();

            Assert.That(changes, Is.Zero);
            Assert.That(animations, Is.EqualTo(before));
        }

        [Test]
        public async Task SavingAnAnimationForAnotherSkeleton_MovesItBetweenTheLists()
        {
            using var setup = await PackSetup.Create();
            var human = setup.Helper.GetAnimationsForSkeleton("human_skeleton");
            var dwarf = setup.Helper.GetAnimationsForSkeleton("dwarf_skeleton");

            setup.PackFileService.SaveFile(setup.File(LoadedAnimation), AnimBytes("dwarf_skeleton"));
            await setup.UpdatesDone();

            Assert.That(human.Select(x => x.AnimationFile), Is.EqualTo(new[] { WalkAnimation }));
            Assert.That(dwarf.Select(x => x.AnimationFile), Is.EqualTo(new[] { LoadedAnimation }));
        }

        // Two packs with the same path each keep their own entry: unloading one must not take the other's
        [Test]
        public async Task UnloadingAPack_KeepsAnotherPacksFileAtTheSamePath()
        {
            using var setup = await PackSetup.Create();
            var other = PackFileServiceTestHelper.CreatePackFile("other");
            other.AddOrUpdateFile(LoadedAnimation, new PackFile("idle.anim", new MemorySource(AnimBytes("human_skeleton"))));
            setup.PackFileService.AddContainer(other);
            await setup.UpdatesDone();
            Assert.That(setup.Animations("human_skeleton"), Has.Exactly(2).EqualTo(LoadedAnimation), "both packs are indexed");

            setup.PackFileService.UnloadPackContainer(other);
            await setup.UpdatesDone();

            Assert.That(setup.Animations("human_skeleton"), Is.EquivalentTo(new[] { LoadedAnimation, WalkAnimation }));
            Assert.That(setup.Helper.GetAnimationsForSkeleton("human_skeleton").Select(x => x.Container), Is.All.SameAs(setup.Pack));
            Assert.That(setup.Helper.FindAnimationRefFromPackFile(setup.File(LoadedAnimation))!.Container, Is.SameAs(setup.Pack));
        }

        // An editable pack with a skeleton and two animations, in a real PackFileService whose events reach the helper
        sealed class PackSetup : IDisposable
        {
            public required PackFileService PackFileService { get; init; }
            public required PackFileContainer Pack { get; init; }
            public required SkeletonAnimationLookUpHelper Helper { get; init; }

            public static async Task<PackSetup> Create()
            {
                var hub = new DirectEventHub();
                var packFileService = PackFileServiceTestHelper.Create(hub, enforceGameFilesMustBeLoaded: false);
                var pack = PackFileServiceTestHelper.CreatePackFile("mod");
                foreach (var (path, skeleton) in new[] { (ModSkeleton, "mod_skeleton"), (LoadedAnimation, "human_skeleton"), (WalkAnimation, "human_skeleton") })
                    pack.AddOrUpdateFile(path, new PackFile(Path.GetFileName(path), new MemorySource(AnimBytes(skeleton))));
                packFileService.AddContainer(pack, true);

                var setup = new PackSetup { PackFileService = packFileService, Pack = pack, Helper = new SkeletonAnimationLookUpHelper(packFileService, hub) };
                await setup.UpdatesDone();
                return setup;
            }

            public PackFile File(string path) => PackFileService.FindFile(path, Pack)!;
            public List<string> Animations(string skeletonName) => Helper.GetAnimationsForSkeleton(skeletonName).Select(x => x.AnimationFile).ToList();
            public Task UpdatesDone() => Helper.WhenUpdatesDone().WaitAsync(CallLimit);
            public void Dispose() => Helper.Dispose();
        }

        sealed class DirectEventHub : IGlobalEventHub
        {
            readonly List<(object Owner, Delegate Callback)> _callbacks = [];

            public void Register<T>(object owner, Action<T> action) => _callbacks.Add((owner, action));
            public void UnRegister(object owner) => _callbacks.RemoveAll(x => x.Owner == owner);

            public void PublishGlobalEvent<T>(T e)
            {
                foreach (var callback in _callbacks.Select(x => x.Callback).OfType<Action<T>>().ToList())
                    callback(e);
            }
        }

        sealed class UnreadableSource : IDataSource
        {
            public long Size => 1000;
            public CompressionFormat CompressionFormat => CompressionFormat.None;
            public byte[] PeekData(int size) => throw new IOException("The pack changed on disk");
            public byte[] ReadData() => throw new IOException("The pack changed on disk");
            public ByteChunk ReadDataAsChunk() => throw new IOException("The pack changed on disk");
        }

        // An in-memory file whose read waits for Release, and says when it has started. Its events aren't disposed:
        // the background load may still be waking from Release when the test ends
        sealed class HeldSource(byte[] data) : IDataSource
        {
            public ManualResetEventSlim Entered { get; } = new(false);
            public ManualResetEventSlim Release { get; } = new(false);

            public long Size => data.Length;
            public CompressionFormat CompressionFormat => CompressionFormat.None;

            public byte[] PeekData(int size)
            {
                Entered.Set();
                Release.Wait();
                return data.Take(size).ToArray();
            }

            public byte[] ReadData() => PeekData(data.Length);
            public ByteChunk ReadDataAsChunk() => new(ReadData());
        }
    }
}
