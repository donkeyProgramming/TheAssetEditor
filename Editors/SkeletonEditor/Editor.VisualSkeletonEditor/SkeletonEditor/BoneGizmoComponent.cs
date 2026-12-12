using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Editor.VisualSkeletonEditor.SkeletonEditor
{
    public enum BoneEditTool
    {
        Select,
        Move,
        Rotate,
    }

    /// <summary>The axes a bone gizmo's handles lie along.</summary>
    public enum BoneGizmoFrame
    {
        // The skeleton's axes
        World,
        // The parent bone's, the axes the bone's local translation is stored in
        Parent,
        // The bone's own
        Bone,
    }

    /// <summary>The bone the gizmo is on, and what a drag does to it.</summary>
    public interface IBoneGizmoTarget
    {
        // Where the selected bone is drawn; null when no bone is selected
        Vector3? SelectedBoneDisplayPosition { get; }
        Quaternion GetHandleOrientation(BoneEditTool tool);

        bool BeginBoneGesture();
        void MoveSelectedBone(Vector3 displayDelta);
        void TurnSelectedBone(Matrix displayDelta);
        // Cancelled puts the bone back as it was when the gesture began
        void EndBoneGesture(bool cancelled);
    }

    /// <summary>
    /// Moves and turns the Skeleton Tool's selected bone in the 3D view. Escape during a drag puts the bone back as it was.
    /// </summary>
    public class BoneGizmoComponent : TargetGizmoComponent
    {
        IBoneGizmoTarget? _target;
        bool _enabled;
        BoneEditTool _tool = BoneEditTool.Select;

        public BoneGizmoComponent(
            ArcBallCamera camera,
            IMouseComponent mouseComponent,
            IKeyboardComponent keyboardComponent,
            RenderEngineComponent renderEngine,
            IDeviceResolver deviceResolver,
            IGraphicsResourceCreator graphicsResourceCreator)
            : base(camera, mouseComponent, keyboardComponent, renderEngine, deviceResolver, graphicsResourceCreator)
        {
        }

        public void Connect(IBoneGizmoTarget target) => _target = target;

        public void Disconnect()
        {
            InterruptDrag();
            _target = null;
        }

        protected override void OnGizmoCreated(Gizmo gizmo)
        {
            gizmo.GizmoDisplaySpace = TransformSpace.Local;
            gizmo.ActiveMode = ToGizmoMode(_tool);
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

        public BoneEditTool Tool
        {
            get => _tool;
            set
            {
                if (_tool == value)
                    return;
                InterruptDrag();
                _tool = value;
                if (Gizmo != null)
                {
                    Gizmo.ActiveMode = ToGizmoMode(value);
                    Gizmo.ResetDeltas();
                }
            }
        }

        static GizmoMode ToGizmoMode(BoneEditTool tool) => tool == BoneEditTool.Rotate ? GizmoMode.Rotate : GizmoMode.Translate;

        protected override bool HasTarget => _enabled && _tool != BoneEditTool.Select && _target?.SelectedBoneDisplayPosition != null;

        protected override bool ShouldCancelDrag => Keyboard.IsKeyDown(Keys.Escape);

        protected override void SyncTarget()
        {
            if (IsDragActive || _target == null)
                return;
            Target.Position = _target.SelectedBoneDisplayPosition ?? Vector3.Zero;
            Target.Orientation = _target.GetHandleOrientation(_tool);
        }

        protected override bool CanStartDrag() =>
            HasTarget && (Mouse.MouseOwner == null || Mouse.MouseOwner == this) && _target!.BeginBoneGesture();

        protected override void OnDragCompleted(bool cancelled)
        {
            _target?.EndBoneGesture(cancelled);
            SyncTarget();
        }

        protected override void ApplyTranslation(Vector3 worldDelta)
        {
            if (_tool != BoneEditTool.Move || _target == null)
                return;
            _target.MoveSelectedBone(worldDelta);
            Target.Position += worldDelta;
        }

        protected override void ApplyRotation(Matrix delta)
        {
            if (_tool != BoneEditTool.Rotate || _target == null)
                return;
            _target.TurnSelectedBone(delta);
            Target.Orientation = _target.GetHandleOrientation(_tool);
        }
    }
}
