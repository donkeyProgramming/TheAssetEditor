using GameWorld.Core.Animation;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using GameWorld.Core.WpfWindow;
using Microsoft.Xna.Framework;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.Animation;

namespace Editors.Shared.Core.Common
{
    public record SceneObjectUpdateEvent(SceneObject Owner, bool MeshChanged, bool SkeletonChanged, bool AnimationChanged, bool MetaDataChanged);

    public class SceneObjectEditor
    {
        private readonly ILogger _logger = Logging.Create<SceneObjectEditor>();
        private readonly IWpfGame _mainScene;
        private readonly SceneManager _sceneManager;
        private readonly IPackFileService _packFileService;
        private readonly AnimationsContainerComponent _animationsContainerComponent;
        private readonly ComplexMeshLoader _complexMeshLoader;
        private readonly SceneNodeBuilder _sceneNodeBuilder;
        private readonly IEventHub _eventHub;

        public SceneObjectEditor(IWpfGame mainScene,
            SceneManager sceneManager, 
            IPackFileService packFileService,
            AnimationsContainerComponent animationsContainerComponent,
            ComplexMeshLoader complexMeshLoader,
            SceneNodeBuilder sceneNodeBuilder,
            IEventHub eventHub)
        {
            _mainScene = mainScene;
            _sceneManager = sceneManager;
            _packFileService = packFileService;
            _animationsContainerComponent = animationsContainerComponent;
            _complexMeshLoader = complexMeshLoader;
            _sceneNodeBuilder = sceneNodeBuilder;
            _eventHub = eventHub;
        }

        public SceneObject CreateAsset(string uniqeId, string description, Color skeletonColour)
        {
            var instance = new SceneObject(uniqeId);
            var rootNode = _sceneManager.RootNode;
            var parentNode = rootNode.AddObject(new GroupNode(description));

            // Create skeleton
            var skeletonSceneNode = new SkeletonNode(instance.Skeleton);
            skeletonSceneNode.NodeColour = skeletonColour;
            parentNode.AddObject(skeletonSceneNode);

            var animationPlayer = _animationsContainerComponent.RegisterAnimationPlayer(new GameWorld.Core.Animation.AnimationPlayer(), description);
            instance.Player = animationPlayer;
            instance.ParentNode = parentNode;
            instance.SkeletonSceneNode = skeletonSceneNode;
            instance.Description = description;

            return _mainScene.AddComponent(instance);
        }

        // askBeforeDroppingAnimation: the user picked this mesh, so a skeleton change (which drops the animation and its META files) asks the scene object first
        public void SetMesh(SceneObject sceneObject, PackFile file, bool updateSkeleton = true, bool askBeforeDroppingAnimation = false)
        {
            _logger.Here().Information($"Loading reference model - {_packFileService.GetFullPath(file)}");

            var metadata = _complexMeshLoader.Load(file, onlyLoadFirstMesh: true);

            PackFile? skeletonFile = null;
            if (updateSkeleton)
            {
                var skeletonName = metadata.GetSkeletonName();
                skeletonFile = _packFileService.FindFile($"animations\\skeletons\\{skeletonName}.anim");
            }

            var dropsAnimation = updateSkeleton && WouldChangeSkeleton(sceneObject, skeletonFile);
            var hasSomethingToDrop = sceneObject.AnimationClip != null || sceneObject.MetaData != null || sceneObject.PersistMetaData != null;

            // Avoid allocating geometry if the user declines the skeleton change.
            if (askBeforeDroppingAnimation && dropsAnimation && hasSomethingToDrop && sceneObject.CanReplaceAnimation() == false)
                return;

            var loadedNode = _sceneNodeBuilder.CreateFromComplexMesh(metadata, sceneObject.Player, onlyLoadRootNode: true);
            if (sceneObject.MainNode != null)
            {
                foreach (var t in sceneObject.MetaDataItems)
                    t.CleanUp();

                sceneObject.MetaDataItems.Clear();
                sceneObject.Player.AnimationRules.Clear();
                sceneObject.ParentNode.RemoveObject(sceneObject.ModelNode);
            }

            sceneObject.ModelNode = loadedNode;
            sceneObject.ParentNode.AddObject(loadedNode);

            var skeletonChanged = false;
            var metaDataChanged = false;
            if (updateSkeleton)
            {
                skeletonChanged = true;
                // On the same skeleton the animation stays, and so do the META files that belong to it
                metaDataChanged = dropsAnimation;
                if (dropsAnimation)
                    SetMetaFile(sceneObject, null, null);
                SetSkeleton(sceneObject, skeletonFile, false);
            }
            sceneObject.MeshName.Value = file.Name;
            sceneObject.ShowMesh.Value = sceneObject.ShowMesh.Value;
            sceneObject.ShowSkeleton.Value = sceneObject.ShowSkeleton.Value;

            WireAttachmentResolvers(sceneObject);

            _eventHub.Publish(new SceneObjectUpdateEvent(sceneObject, true, skeletonChanged, skeletonChanged, metaDataChanged));
            sceneObject.TriggerMeshChanged();
        }

        // Mirrors SetSkeleton's early-outs: only a different skeleton, or none, clears the animation
        private bool WouldChangeSkeleton(SceneObject sceneObject, PackFile? skeletonFile)
        {
            if (skeletonFile == null)
                return sceneObject.Skeleton != null;
            return _packFileService.GetFullPath(skeletonFile) != sceneObject.SkeletonName.Value;
        }

        public void CopyMeshFromOther(SceneObject assetViewModel, SceneObject other)
        {
            if (assetViewModel.ModelNode != null)
                assetViewModel.ParentNode.RemoveObject(assetViewModel.ModelNode);

            // Nothing to copy: drop the old mesh rather than leave it pointing at the removed node, and follow the skeleton
            if (other.ModelNode == null)
            {
                assetViewModel.ModelNode = null;
                SetSkeleton(assetViewModel, _packFileService.FindFile(other.SkeletonName.Value));
                return;
            }

            assetViewModel.ModelNode = SceneNodeHelper.CloneNodeAndChildren(other.ModelNode);

            var cloneMeshes = SceneNodeHelper.GetChildrenOfType<Rmv2MeshNode>(assetViewModel.ModelNode);
            foreach (var mesh in cloneMeshes)
                mesh.AnimationPlayer = assetViewModel.Player;

            assetViewModel.ParentNode.AddObject(assetViewModel.ModelNode);
            var skeletonFile = _packFileService.FindFile(other.SkeletonName.Value);
            SetSkeleton(assetViewModel, skeletonFile);
            WireAttachmentResolvers(assetViewModel);   // the clones' weapon slots follow this object's skeleton, not the other's

            assetViewModel.ShowMesh.Value = assetViewModel.ShowMesh.Value;
            assetViewModel.ShowSkeleton.Value = assetViewModel.ShowSkeleton.Value;
            assetViewModel.SetMeshVisability(assetViewModel.ShowMesh.Value);

            //_eventHub.Publish(new SceneObjectUpdateEvent(assetViewModel, true, true, true, true));
            assetViewModel.TriggerMeshChanged();
        }

        public void SetSkeleton(SceneObject assetViewModel, PackFile skeletonPackFile, bool sendUpdateEvent = true)
        {
            if (skeletonPackFile != null)
            {
                var newSkeletonName = _packFileService.GetFullPath(skeletonPackFile);
                if (newSkeletonName == assetViewModel.SkeletonName.Value)
                    return;

                var skeleton = AnimationFile.Create(skeletonPackFile);

                assetViewModel.SkeletonName.Value = newSkeletonName;
                assetViewModel.Skeleton = new GameSkeleton(skeleton, assetViewModel.Player);

                assetViewModel.AnimationClip = null;
                assetViewModel.AnimationFile = null;
                assetViewModel.SkeletonSceneNode.Skeleton = assetViewModel.Skeleton;
                assetViewModel.Player.SetAnimation(null, assetViewModel.Skeleton);
            }
            else
            {
                if (assetViewModel.Skeleton == null)
                    return;
                assetViewModel.SkeletonName.Value = "";
                assetViewModel.Skeleton = null;
                assetViewModel.AnimationClip = null;
                assetViewModel.AnimationFile = null;
                assetViewModel.Player.SetAnimation(null, assetViewModel.Skeleton);
            }

            if(sendUpdateEvent)
                _eventHub.Publish(new SceneObjectUpdateEvent(assetViewModel, false, true, true, false));

            assetViewModel.TriggerSkeletonChanged();
        }

        /*public void SetSkeleton(SceneObject assetViewModel, AnimationFile animFile, string skeletonName, bool sendUpdateEvent = true)
        {
            assetViewModel.SkeletonName.Value = skeletonName;
            assetViewModel.Skeleton = new GameSkeleton(animFile, assetViewModel.Player);

            assetViewModel.AnimationClip = null;
            assetViewModel.SkeletonSceneNode.Skeleton = assetViewModel.Skeleton;
            assetViewModel.Player.SetAnimation(null, assetViewModel.Skeleton);

            if(sendUpdateEvent)
                assetViewModel.TriggerSkeletonChanged();
        }*/

        public void SetMetaFile(SceneObject sceneObject, PackFile? metaFile, PackFile? persistantFile)
        {
            sceneObject.MetaData = metaFile;
            sceneObject.PersistMetaData = persistantFile;
            _eventHub.Publish(new SceneObjectUpdateEvent(sceneObject, false, false, false, true));
            sceneObject.TriggerMetaDataChanged();
        }

        public void SetAnimation(SceneObject assetViewModel, string animationFileName)
        {
            if (animationFileName == null)
            {
                SetAnimationClip(assetViewModel, null, "");
                return;
            }
            
            SetAnimation(assetViewModel, _packFileService.FindFile(animationFileName), animationFileName);
        }

        public void SetAnimation(SceneObject assetViewModel, PackFile file, string animationFileName)
        {
            var animation = AnimationFile.Create(file);

            if (assetViewModel.Skeleton == null)
            {
                // Ad-hoc skeleton ("building" destruction anims etc.): no skeleton file exists
                // under animations/skeletons, the anim's own bone table is the only definition.
                assetViewModel.Skeleton = GameSkeleton.CreateFromAnimationFile(animation, assetViewModel.Player);
                assetViewModel.SkeletonSceneNode.Skeleton = assetViewModel.Skeleton;
            }

            WireAttachmentResolvers(assetViewModel);

            var animationClip = new AnimationClip(animation, assetViewModel.Skeleton);
            SetAnimationClip(assetViewModel, animationClip, animationFileName, file);
        }

        /// <summary>Points every attach_point mesh (variantmesh SLOT weapons/shields, loaded with
        /// <see cref="Rmv2MeshNode.AttachmentPointName"/> set) at its bone on this model's current
        /// skeleton, and every rigid-bone mesh (RMV2's own <see cref="Rmv2MeshNode.AnimationMatrixOverride"/>
        /// - "building" destruction pieces) at the same bone on this model's OWN skeleton, so its
        /// origin becomes the bone regardless of where its vertices were authored. Called both
        /// after the mesh loads and after the skeleton changes (e.g. an ad-hoc "building" skeleton
        /// created lazily the first time an animation binds), since either can happen first.</summary>
        internal static void WireAttachmentResolvers(SceneObject sceneObject)
        {
            if (sceneObject.ModelNode == null)
                return;

            sceneObject.ModelNode.ForeachNodeRecursive(node =>
            {
                if (node is not Rmv2MeshNode mesh)
                    return;

                if (!string.IsNullOrWhiteSpace(mesh.AttachmentPointName))
                {
                    var boneIndex = sceneObject.Skeleton?.GetBoneIndexByName(mesh.AttachmentPointName) ?? -1;
                    mesh.AttachmentBoneResolver = boneIndex >= 0
                        ? new SkeletonBoneAnimationResolver(sceneObject, boneIndex)
                        : null;
                }
                else if (mesh.AnimationMatrixOverride >= 0)
                {
                    mesh.AttachmentBoneResolver = sceneObject.Skeleton != null && mesh.AnimationMatrixOverride < sceneObject.Skeleton.BoneCount
                        ? new SkeletonBoneAnimationResolver(sceneObject, mesh.AnimationMatrixOverride)
                        : null;
                }
            });
        }

        public void SetAnimationClip(SceneObject assetViewModel, AnimationClip? clip, string animationName, PackFile? file = null)
        {
            var frame = assetViewModel.Player.CurrentFrame;
            assetViewModel.AnimationClip = clip;
            assetViewModel.AnimationFile = file;
            assetViewModel.AnimationName.Value = animationName;
            assetViewModel.Player.SetAnimation(assetViewModel.AnimationClip, assetViewModel.Skeleton);
            assetViewModel.TriggerAnimationChanged();
            assetViewModel.Player.CurrentFrame = frame;
        }
    }
}
