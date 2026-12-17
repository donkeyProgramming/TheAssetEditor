using Editors.KitbasherEditor.Core.RootScene;
using GameWorld.Core.Components;
using Moq;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Test.KitbashEditor.Core
{
    internal class KitbasherRootSceneTests
    {
        [Test]
        public void SetSkeletonFromName_MalformedSkeletonAnimation_DoesNotThrowAndClearsSkeleton()
        {
            var packFileService = new Mock<IPackFileService>();
            packFileService
                .Setup(x => x.FindFile("animations\\skeletons\\trooper_base.anim"))
                .Returns(PackFile.CreateFromBytes("trooper_base.anim", [1, 2, 3, 4]));

            var standardDialogs = Mock.Of<IStandardDialogs>();
            var animations = new AnimationsContainerComponent(standardDialogs, new LocalizationManager());
            var root = new KitbasherRootScene(animations, packFileService.Object, Mock.Of<IEventHub>());

            Assert.DoesNotThrow(() => root.SetSkeletonFromName("trooper_base"));
            Assert.That(root.Skeleton, Is.Null);
        }
    }
}
