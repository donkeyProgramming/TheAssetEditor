using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Services;
using GameWorld.Core.Utility;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Editors.AnimationMeta.SuperView.Editing
{
    /// <summary>
    /// Moves and turns the META tag the <see cref="CombatMetaDataEditSession"/> is on, in the frame the tag's values are
    /// stored in: the move handles lie along that frame's axes, the turn handles along the tag's own. Escape during a
    /// drag puts the tag back as it was.
    /// </summary>
    public class CombatMetaDataGizmoComponent : TargetGizmoComponent
    {
        readonly CombatMetaDataEditSession _session;

        bool _enabled;
        CombatMetaDataTransformMode _transformMode;

        // The pointer is over one of the gizmo's handles, so a click there is the gizmo's and not a marker pick.
        public bool IsHandleHovered => IsActive && !Keyboard.IsKeyDown(Keys.LeftAlt) && Gizmo!.ActiveAxis != GizmoAxis.None;

        public CombatMetaDataGizmoComponent(
            ArcBallCamera camera,
            IMouseComponent mouseComponent,
            IKeyboardComponent keyboardComponent,
            RenderEngineComponent renderEngine,
            IDeviceResolver deviceResolver,
            IGraphicsResourceCreator graphicsResourceCreator,
            CombatMetaDataEditSession session)
            : base(camera, mouseComponent, keyboardComponent, renderEngine, deviceResolver, graphicsResourceCreator)
        {
            _session = session;
        }

        protected override void OnGizmoCreated(Gizmo gizmo)
        {
            gizmo.GizmoDisplaySpace = TransformSpace.Local;
            gizmo.ActiveMode = ToGizmoMode(_transformMode);
        }

        public bool IsEnabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value)
                    return;
                if (!value)
                    InterruptDrag();
                _enabled = value;
            }
        }

        public CombatMetaDataTransformMode TransformMode
        {
            get => _transformMode;
            set
            {
                if (_transformMode == value)
                    return;
                InterruptDrag();
                _transformMode = value;
                if (Gizmo != null)
                {
                    Gizmo.ActiveMode = ToGizmoMode(value);
                    Gizmo.ResetDeltas();
                }
            }
        }

        static GizmoMode ToGizmoMode(CombatMetaDataTransformMode mode) => mode == CombatMetaDataTransformMode.Rotate ? GizmoMode.Rotate : GizmoMode.Translate;

        protected override bool HasTarget => _enabled && _session.CurrentWorldPosition != null;

        protected override bool ShouldCancelDrag => Keyboard.IsKeyDown(Keys.Escape);

        protected override void SyncTarget()
        {
            if (IsDragActive)
                return;
            Target.Position = _session.CurrentWorldPosition ?? Vector3.Zero;
            // Moving goes along the axes Position is stored in (the bone before the tag turns it), so one handle changes
            // one of its values; turning goes around the tag's own axes, the ones its marker draws.
            Target.Orientation = (_transformMode == CombatMetaDataTransformMode.Rotate ? _session.CurrentWorldOrientation : _session.CurrentFrameOrientation)
                ?? Quaternion.Identity;
        }

        protected override bool CanStartDrag() =>
            HasTarget && (Mouse.MouseOwner == null || Mouse.MouseOwner == this) && _session.BeginGesture(_transformMode);

        protected override void OnDragCompleted(bool cancelled)
        {
            if (cancelled)
                _session.CancelGesture();
            else
                _session.EndGesture();
            SyncTarget();
        }

        protected override void ApplyTranslation(Vector3 worldDelta)
        {
            if (_session.Translate(worldDelta))
                Target.Position += worldDelta;
        }

        protected override void ApplyRotation(Matrix delta)
        {
            if (_session.Rotate(delta) && _session.CurrentWorldOrientation is { } orientation)
                Target.Orientation = orientation;
        }
    }
}
