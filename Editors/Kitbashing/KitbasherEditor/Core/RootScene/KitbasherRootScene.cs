using System.IO;
using Editors.KitbasherEditor.Events;
using GameWorld.Core.Animation;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.GameFormats.Animation;
using Shared.GameFormats.RigidModel.Transforms;
using Shared.GameFormats.RigidModel.Types;
using Microsoft.Extensions.Logging;

namespace Editors.KitbasherEditor.Core.RootScene
{
    public class KitbasherRootScene : ISkeletonProvider
    {
        private readonly AnimationsContainerComponent _animationsContainerComponent;
        private readonly IPackFileService _packFileService;
        private readonly IEventHub _eventHub;
        private readonly Serilog.ILogger _logger = Logging.Create<KitbasherRootScene>();

        public GameSkeleton Skeleton { get; private set; } = null!;
        public AnimationPlayer Player { get; private set; }
     
        public KitbasherRootScene(AnimationsContainerComponent animationsContainerComponent, IPackFileService packFileService, IEventHub eventHub)
        {
            _animationsContainerComponent = animationsContainerComponent;
            _packFileService = packFileService;
            _eventHub = eventHub;
            Player = _animationsContainerComponent.RegisterAnimationPlayer(new AnimationPlayer(), "MainPlayer");
        }

        public void SetSkeletonFromName(string skeletonName)
        {
            var cleanSkeletonName = "";
            if (!string.IsNullOrWhiteSpace(skeletonName))
                cleanSkeletonName = Path.GetFileNameWithoutExtension(skeletonName);

            var animationFolder = "animations\\skeletons\\";
            var skeletonFilePath = animationFolder + cleanSkeletonName + ".anim";
            var skeletonPfs = _packFileService.FindFile(skeletonFilePath);
            if (skeletonPfs != null)
            {
                try
                {
                    var animClip = AnimationFile.Create(skeletonPfs);
                    Skeleton = new GameSkeleton(animClip, Player);
                }
                catch (Exception ex)
                {
                    Skeleton = null!;
                    _logger.Here().Warning($"Unable to load skeleton animation '{skeletonFilePath}'; opening the mesh without a skeleton. {ex.Message}");
                }
            }
            else
            {
                Skeleton = null!;
            }

            _eventHub.Publish(new KitbasherSkeletonChangedEvent() { Skeleton = Skeleton, SkeletonName = skeletonName });
        }
    }
}
