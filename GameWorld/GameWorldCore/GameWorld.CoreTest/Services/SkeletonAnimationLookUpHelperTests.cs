using System.Collections.ObjectModel;
using System.Reflection;
using GameWorld.Core.Services;
using Moq;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;

namespace GameWorld.Core.Test.Services
{
    internal class SkeletonAnimationLookUpHelperTests
    {
        // A call that waited for the initial load would never return here: the load is held until the end of the test
        static readonly TimeSpan CallLimit = TimeSpan.FromSeconds(10);

        [Test]
        public void GetAnimationsForSkeleton_DoesNotWaitForInitialLoad_WhenDataAlreadyExists()
        {
            var releaseInitialLoad = new ManualResetEventSlim(false);
            var packFileService = CreatePackFileServiceThatBlocksInitialLoad(releaseInitialLoad);
            var eventHub = new Mock<IGlobalEventHub>();
            var helper = new SkeletonAnimationLookUpHelper(packFileService.Object, eventHub.Object);
            try
            {
                var container = new Mock<IPackFileContainer>().Object;
                var expected = new ObservableCollection<AnimationReference>
                {
                    new AnimationReference("animations\\battle\\unit\\idle.anim", container)
                };

                SetAnimationLookupEntry(helper, "human_skeleton", expected);

                var call = Task.Run(() => helper.GetAnimationsForSkeleton("human_skeleton"));

                Assert.That(call.Wait(CallLimit), Is.True, "returned while the initial load was still held");
                Assert.That(call.Result, Is.SameAs(expected));
            }
            finally
            {
                releaseInitialLoad.Set();
                helper.Dispose();
            }
        }

        [Test]
        public async Task GetAnimationsForSkeleton_WaitsForInitialLoad_WhenDataMissing()
        {
            var releaseInitialLoad = new ManualResetEventSlim(false);
            var packFileService = CreatePackFileServiceThatBlocksInitialLoad(releaseInitialLoad);
            var eventHub = new Mock<IGlobalEventHub>();
            var helper = new SkeletonAnimationLookUpHelper(packFileService.Object, eventHub.Object);
            try
            {
                var pendingCall = Task.Run(() => helper.GetAnimationsForSkeleton("missing_skeleton"));
                await Task.Delay(100);

                Assert.That(pendingCall.IsCompleted, Is.False);

                releaseInitialLoad.Set();

                var completed = await Task.WhenAny(pendingCall, Task.Delay(CallLimit));
                Assert.That(completed, Is.SameAs(pendingCall));

                var result = await pendingCall;
                Assert.That(result, Is.Not.Null);
                Assert.That(result.Count, Is.EqualTo(0));
            }
            finally
            {
                releaseInitialLoad.Set();
                helper.Dispose();
            }
        }

        private static Mock<IPackFileService> CreatePackFileServiceThatBlocksInitialLoad(ManualResetEventSlim releaseInitialLoad)
        {
            var packFileService = new Mock<IPackFileService>(MockBehavior.Strict);
            packFileService.Setup(x => x.GetAllPackfileContainers())
                .Returns(() =>
                {
                    releaseInitialLoad.Wait();
                    return [];
                });

            return packFileService;
        }

        private static void SetAnimationLookupEntry(
            SkeletonAnimationLookUpHelper helper,
            string skeletonName,
            ObservableCollection<AnimationReference> entries)
        {
            var field = typeof(SkeletonAnimationLookUpHelper)
                .GetField("_skeletonNameToAnimationMap", BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.That(field, Is.Not.Null);

            var map = field!.GetValue(helper) as Dictionary<string, ObservableCollection<AnimationReference>>;
            Assert.That(map, Is.Not.Null);

            map![skeletonName] = entries;
        }
    }
}
