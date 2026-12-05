using GameWorld.Core.Animation;
using GameWorld.Core.Services;
using Microsoft.Xna.Framework;
using Moq;
using Shared.ByteParsing;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Utility;
using Shared.GameFormats.Animation;
using Shared.GameFormats.RigidModel.Transforms;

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

        static SkeletonAnimationLookUpHelper Create(HeldSource held)
        {
            var loaded = PackFileContainer.CreatePackFile("loaded");
            loaded.AddOrUpdateFile(LoadedAnimation, new PackFile("idle.anim", new MemorySource(AnimBytes("human_skeleton"))));
            var heldPack = PackFileContainer.CreatePackFile("held");
            heldPack.AddOrUpdateFile(HeldAnimation, new PackFile("idle.anim", held));

            var packFileService = new Mock<IPackFileService>(MockBehavior.Strict);
            packFileService.Setup(x => x.GetAllPackfileContainers()).Returns([loaded, heldPack]);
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

            // The helper peeks at an animation's first 100 bytes, and MemorySource.PeekData throws for a shorter file.
            // Only the header is read, so trailing zeros don't matter
            return [.. bytes, .. new byte[100]];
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
