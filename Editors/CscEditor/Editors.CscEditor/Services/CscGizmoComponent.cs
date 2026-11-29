using System;
using Editors.CscEditor.Data;
using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Services;
using GameWorld.Core.Utility;
using Microsoft.Xna.Framework;

namespace Editors.CscEditor.Services
{
    /// <summary>Moves, turns and scales the selected CSC element by editing its position, rotation and scale channels.</summary>
    public class CscGizmoComponent : TargetGizmoComponent
    {
        readonly CscPlaybackContext _context;
        readonly CscSceneGraphBuilder _sceneBuilder;

        CscElement? _element;
        bool _enabled;

        /// <summary>Raised after a drag changed element data (mark dirty, refresh details).</summary>
        public event Action? ElementModified;

        /// <summary>Raised when a drag starts and when it ends (or is interrupted), so the whole
        /// drag becomes one undo step.</summary>
        public event Action? DragStarted;
        public event Action? DragCompleted;

        public CscGizmoComponent(
            ArcBallCamera camera,
            IMouseComponent mouseComponent,
            IKeyboardComponent keyboardComponent,
            RenderEngineComponent renderEngine,
            IDeviceResolver deviceResolver,
            IGraphicsResourceCreator graphicsResourceCreator,
            CscPlaybackContext context,
            CscSceneGraphBuilder sceneBuilder)
            : base(camera, mouseComponent, keyboardComponent, renderEngine, deviceResolver, graphicsResourceCreator)
        {
            _context = context;
            _sceneBuilder = sceneBuilder;
        }

        public void SetMode(GizmoMode mode)
        {
            if (Gizmo == null)
                return;
            Gizmo.ActiveMode = mode;
            _enabled = true;
        }

        public void Disable()
        {
            InterruptDrag();
            _enabled = false;
        }

        public void SetTarget(CscElement? element)
        {
            InterruptDrag();
            _element = element != null && !element.IsLegacyRaw ? element : null;
            Gizmo?.ResetDeltas();
        }

        protected override bool HasTarget => _enabled && _element != null;

        protected override void OnDragStarted() => DragStarted?.Invoke();
        protected override void OnDragCompleted(bool cancelled) => DragCompleted?.Invoke();

        Matrix ElementWorld(CscElement element)
        {
            // The animation component's composed matrix (includes attach-bone transforms);
            // domain-only fallback when the node isn't built yet.
            if (_sceneBuilder.ElementNodes.TryGetValue(element.Id, out var node))
                return node.WorldMatrix;
            return element.WorldTransform(_context.CurrentTime);
        }

        protected override void SyncTarget()
        {
            var world = ElementWorld(_element!);
            Target.Position = world.Translation;
            world.Decompose(out _, out var rotation, out _);
            Target.Orientation = rotation;
        }

        /// <summary>
        /// Inverse of the frame the element's local transform lives in (parent world, including
        /// any attach-bone matrix). Recovered from the composed world: W = local * Frame, so
        /// Frame^-1 = W^-1 * local (row-vector convention).
        /// </summary>
        Matrix ParentFrameInverse()
        {
            if (_element!.Parent == null)
                return Matrix.Identity;

            var local = _element.LocalTransform(_context.CurrentTime);
            return Matrix.Invert(ElementWorld(_element)) * local;
        }

        protected override void ApplyTranslation(Vector3 worldDelta)
        {
            if (!IsActive)
                return;

            var localDelta = Vector3.TransformNormal(worldDelta, ParentFrameInverse());

            var channels = _element!.Position?.Channels;
            if (channels == null || channels.Count < 3)
                return;

            channels[0].OffsetAll(localDelta.X);
            channels[1].OffsetAll(localDelta.Y);
            channels[2].OffsetAll(localDelta.Z);

            Target.Position += worldDelta;
            ElementModified?.Invoke();
        }

        protected override void ApplyRotation(Matrix delta)
        {
            if (!IsActive)
                return;

            var euler = CscElement.ToEulerXyz(delta);

            var channels = _element!.Rotation?.Channels;
            if (channels == null || channels.Count < 3)
                return;

            channels[0].OffsetAll(euler.X);
            channels[1].OffsetAll(euler.Y);
            channels[2].OffsetAll(euler.Z);
            ElementModified?.Invoke();
        }

        protected override void ApplyScale(Vector3 delta)
        {
            if (!IsActive)
                return;

            var component = delta.X != 0 ? delta.X : delta.Y != 0 ? delta.Y : delta.Z;
            var factor = 1 + component;
            if (Math.Abs(factor) < 0.001f)
                return;

            var channels = _element!.Scale?.Channels;
            if (channels == null || channels.Count < 1)
                return;

            channels[0].ScaleAll(factor);
            ElementModified?.Invoke();
        }
    }
}
