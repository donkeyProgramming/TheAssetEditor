using Editors.Shared.Core.Common;
using GameWorld.Core.Animation;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Utility;
using Microsoft.Xna.Framework;
using Shared.GameFormats.AnimationMeta.Parsing;

namespace Editors.AnimationMeta.SuperView.Visualisation.Instances
{
    // A tag drawn as lines and labels: IMPACT_POS, TARGET_POS, FIRE_POS and SPLASH_ATTACK, drawn where their values put
    // them, and the markers for BLOOD, CREW_LOCATION and the like, drawn in the tag's own frame and placed from its values
    // on every update. Its points are read from the tag each time they are asked for, so they follow an edit before the
    // drawing is rebuilt.
    public class DrawableMetaInstance : IMetaDataInstance, IMetaDataMarkerPreview
    {
        private readonly ILogger _logger = Logging.Create<MetaDataBuilder>();
        private bool _hasError = false;

        private readonly SceneNode _node;
        private readonly Func<IReadOnlyList<MetaDataMarkerHitTarget>> _localPoints;
        private readonly Func<Matrix>? _localTransform;
        public AnimationPlayer Player => null;
        public ParsedMetadataAttribute Source { get; }

        private SkeletonBoneAnimationResolver? _animationResolver;
        private ISkeletonProvider? _boneSkeleton;
        private bool _tagMovesItsBone;

        public DrawableMetaInstance(ParsedMetadataAttribute source, SceneNode node, Func<IReadOnlyList<MetaDataMarkerHitTarget>> localPoints, Func<Matrix>? localTransform = null)
        {
            Source = source;
            _node = node;
            _localPoints = localPoints;
            _localTransform = localTransform;
            if (_localTransform != null)
                _node.ModelMatrix = _localTransform();
        }

        /// <param name="tagMovesItsBone">The tag's own values move the bone (TRANSFORM, through TransformBoneRule on the
        /// main player), so the frame its values are in is the bone before that move.</param>
        public void FollowBone(ISkeletonProvider skeleton, int boneIndex, bool tagMovesItsBone = false)
        {
            if (boneIndex == -1)
                return;
            _animationResolver = new SkeletonBoneAnimationResolver(skeleton, boneIndex);
            _boneSkeleton = skeleton;
            _tagMovesItsBone = tagMovesItsBone;
        }

        public bool IsHitTestVisible => _node.IsVisible && _node.Parent != null;
        public float HitTestRadius => 0.3f;
        public bool FollowsTagLive => _localTransform != null;

        // The bone it follows, if any, inside the node it is drawn under.
        public Matrix ReferenceWorldTransform => BoneWorld() * MetaDataPreviewMath.WorldOf(_node.Parent);

        // The bone the tag's values are in. A rule only runs on a sampled frame: on the bind pose the bone has not moved.
        Matrix BoneWorld()
        {
            if (_animationResolver == null)
                return Matrix.Identity;

            var bone = _animationResolver.GetWorldTransform();
            if (_tagMovesItsBone && _localTransform != null && _boneSkeleton?.Skeleton?.HasAnimationFrame == true)
                return Matrix.Invert(_localTransform()) * bone;
            return bone;
        }

        public IReadOnlyList<MetaDataMarkerHitTarget> HitTargets
        {
            get
            {
                var reference = ReferenceWorldTransform;
                return _localPoints().Select(x => x with { Position = Vector3.Transform(x.Position, reference) }).ToArray();
            }
        }

        public Vector3 FocusPosition => HitTargets.FirstOrDefault().Position;

        public void Update(float currentTime)
        {
            if (_hasError)
                return;

            try
            {
                if (_localTransform != null)
                    _node.ModelMatrix = _localTransform() * BoneWorld();
                else if (_animationResolver != null)
                    _node.ModelMatrix = _animationResolver.GetWorldTransform();
            }
            catch (Exception e)
            {
                _logger.Here().Error($"Error in {nameof(DrawableMetaInstance)} - {e.Message}");
                _hasError = true;
            }
        }

        public void CleanUp()
        {
            _node.Parent.RemoveObject(_node);
        }
    }
}
