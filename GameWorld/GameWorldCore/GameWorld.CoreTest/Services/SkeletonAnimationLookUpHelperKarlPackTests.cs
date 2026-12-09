using GameWorld.Core.Services;
using Moq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Serialization.CacheDatabase;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;
using Test.TestingUtility.TestUtility;

namespace GameWorld.Core.Test.Services
{
    internal class SkeletonAnimationLookUpHelperKarlPackTests
    {
        // Updates run in the background; waiting longer than this means one hangs
        static readonly TimeSpan UpdateLimit = TimeSpan.FromSeconds(60);

        [Test]
        public void LoadAndUnload_KarlPack_UpdatesSkeletonAndAnimationLookup()
        {
            var eventHub = new InMemoryGlobalEventHub();
            var containers = new List<IPackFileContainer>();

            var packFileService = new Mock<IPackFileService>(MockBehavior.Strict);
            packFileService.Setup(x => x.GetActiveGamePackFileContainers())
                .Returns(() => containers.ToList());
            packFileService.Setup(x => x.FindAllWithExtention(It.IsAny<string>(), It.IsAny<IPackFileContainer>()))
                .Returns((string extension, IPackFileContainer pack) => ((PackFileContainer)pack).FindAllWithExtention(extension));

            var settingsService = new ApplicationSettingsService(GameTypeEnum.Warhammer3);
            var loader = new PackFileContainerLoader(settingsService, new Mock<IStandardDialogs>().Object, new LocalizationManager(), new PackFileContainerCacheHelper(), new FolderSnapshotContainerFactory(settingsService));
            var karlPackPath = PathHelper.GetDataFile("Karl_and_celestialgeneral.pack");
            var karlContainer = loader.CreateFromPackFile(PackFileContainerType.Normal, karlPackPath, false);
            Assert.That(karlContainer, Is.Not.Null);

            using var helper = new SkeletonAnimationLookUpHelper(packFileService.Object, eventHub);

            containers.Add(karlContainer!);
            eventHub.PublishGlobalEvent(new PackFileContainerAddedEvent(karlContainer!));
            WaitForUpdates(helper);

            // humanoid01.anim, humanoid01e.anim and one humanoid01 animation
            Assert.That(helper.GetAllSkeletonFileNames(), Is.EquivalentTo(new[]
            {
                @"animations\skeletons\humanoid01.anim",
                @"animations\skeletons\humanoid01e.anim",
            }));
            Assert.That(helper.GetAnimationsForSkeleton("humanoid01").Select(x => x.AnimationFile), Is.EquivalentTo(new[]
            {
                @"animations\skeletons\humanoid01.anim",
                @"animations\battle\humanoid01\2handed_hammer\stand\hu1_2hh_stand_idle_01.anim",
            }));
            Assert.That(helper.GetAnimationsForSkeleton("humanoid01e").Select(x => x.AnimationFile), Is.EqualTo(new[] { @"animations\skeletons\humanoid01e.anim" }));

            containers.Remove(karlContainer!);
            eventHub.PublishGlobalEvent(new PackFileContainerRemovedEvent(karlContainer!));
            WaitForUpdates(helper);

            Assert.That(helper.GetAllSkeletonFileNames(), Is.Empty);
            Assert.That(helper.GetAnimationsForSkeleton("humanoid01"), Is.Empty);
            Assert.That(helper.GetAnimationsForSkeleton("humanoid01e"), Is.Empty);
        }

        static void WaitForUpdates(SkeletonAnimationLookUpHelper helper)
        {
            if (helper.WhenUpdatesDone().Wait(UpdateLimit) == false)
                Assert.Fail($"The lookup's background updates didn't finish within {UpdateLimit.TotalSeconds} s");
        }

        private sealed class InMemoryGlobalEventHub : IGlobalEventHub
        {
            private readonly object _lock = new object();
            private readonly Dictionary<Type, List<(object Owner, Delegate Callback)>> _subscriptions = [];

            public void PublishGlobalEvent<T>(T e)
            {
                List<(object Owner, Delegate Callback)> callbacks;
                lock (_lock)
                {
                    if (_subscriptions.TryGetValue(typeof(T), out var direct) == false)
                        return;

                    callbacks = direct.ToList();
                }

                foreach (var callback in callbacks)
                    ((Action<T>)callback.Callback).Invoke(e);
            }

            public void Register<T>(object owner, Action<T> action)
            {
                lock (_lock)
                {
                    if (_subscriptions.ContainsKey(typeof(T)) == false)
                        _subscriptions[typeof(T)] = [];

                    _subscriptions[typeof(T)].Add((owner, action));
                }
            }

            public void UnRegister(object owner)
            {
                lock (_lock)
                {
                    foreach (var (_, subscribers) in _subscriptions)
                    {
                        subscribers.RemoveAll(x => ReferenceEquals(x.Owner, owner));
                    }
                }
            }
        }
    }
}
