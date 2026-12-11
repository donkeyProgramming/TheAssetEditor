using System;
using Editors.BmdEditor.Exporting;
using Editors.BmdEditor.ViewModels;
using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Services;
using GameWorld.Core.Utility;
using Microsoft.Xna.Framework;

namespace Editors.BmdEditor.Services
{
    /// <summary>
    /// Moves, turns and scales the selected BMD element. Unlike <see cref="GizmoComponent"/>, which bakes transforms
    /// into the vertices, it applies the gizmo's deltas to the element's own transform.
    /// </summary>
    public class BmdGizmoComponent : TargetGizmoComponent
    {
        BmdElementViewModel? _element;
        bool _enabled;

        /// <summary>A drag started or ended (or was interrupted): the editor makes the whole drag one undo step.</summary>
        public event Action? DragStarted;
        public event Action? DragEnded;

        public BmdGizmoComponent(
            ArcBallCamera camera,
            IMouseComponent mouseComponent,
            IKeyboardComponent keyboardComponent,
            RenderEngineComponent renderEngine,
            IDeviceResolver deviceResolver,
            IGraphicsResourceCreator graphicsResourceCreator)
            : base(camera, mouseComponent, keyboardComponent, renderEngine, deviceResolver, graphicsResourceCreator)
        {
        }

        public void SetMode(GizmoMode mode)
        {
            if (Gizmo == null)
                return;
            if (mode == GizmoMode.Rotate && _element?.SupportsRotate != true)
                return;
            if (mode == GizmoMode.NonUniformScale && _element?.SupportsScale != true)
                return;
            Gizmo.ActiveMode = mode;
            _enabled = true;
        }

        public void Disable()
        {
            InterruptDrag();
            _enabled = false;
        }

        public void SetTarget(BmdElementViewModel? element)
        {
            InterruptDrag();
            _element = element;
            Gizmo?.ResetDeltas();
        }

        protected override bool HasTarget => _enabled && _element != null;

        protected override void OnDragStarted() => DragStarted?.Invoke();
        protected override void OnDragCompleted(bool cancelled) => DragEnded?.Invoke();

        protected override void SyncTarget()
        {
            Target.Position = _element!.GizmoPosition;
            Target.Orientation = _element.GizmoOrientation;
        }

        protected override void ApplyTranslation(Vector3 worldDelta)
        {
            if (!IsActive)
                return;

            _element!.ApplyTranslateDelta(worldDelta);
            Target.Position += worldDelta;
        }

        protected override void ApplyRotation(Matrix delta)
        {
            if (!IsActive || _element?.SupportsRotate != true)
                return;

            var deltaDegrees = TerryTransform.ExtractSmallRotationDeltaDegrees(delta);
            _element.ApplyRotateDelta(deltaDegrees);
        }

        protected override void ApplyScale(Vector3 delta)
        {
            if (!IsActive || _element?.SupportsScale != true)
                return;

            var component = delta.X != 0 ? delta.X : delta.Y != 0 ? delta.Y : delta.Z;
            var factor = 1 + component;
            if (Math.Abs(factor) < 0.001f)
                return;

            _element.ApplyScaleFactor(factor);
        }
    }
}
