using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Rendering;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace GameWorld.Core.Components.Gizmo
{
    /// <summary>
    /// A gizmo whose deltas the subclass applies to its own data (a CSC element's channels, a META tag), where
    /// <see cref="GizmoComponent"/> bakes them into mesh vertices. It holds the mouse from press to release. The
    /// <see cref="Gizmo"/> widget can't abort a drag, so a drag cut short (the target changed, the mouse was taken)
    /// keeps what it did and ignores the rest until the button is released.
    /// </summary>
    public abstract class TargetGizmoComponent : BaseComponent, IDisposable
    {
        readonly ArcBallCamera _camera;
        readonly RenderEngineComponent _renderEngine;
        readonly IDeviceResolver _deviceResolver;
        readonly IGraphicsResourceCreator _graphicsResourceCreator;
        bool _ignoreUntilRelease;

        protected IMouseComponent Mouse { get; }
        protected IKeyboardComponent Keyboard { get; }
        protected Gizmo? Gizmo { get; private set; }

        // What the widget is drawn on and moves; SyncTarget keeps it on the edited thing
        protected GizmoTarget Target { get; } = new();

        public bool IsDragActive { get; private set; }

        protected TargetGizmoComponent(ArcBallCamera camera, IMouseComponent mouse, IKeyboardComponent keyboard, RenderEngineComponent renderEngine,
            IDeviceResolver deviceResolver, IGraphicsResourceCreator graphicsResourceCreator)
        {
            _camera = camera;
            Mouse = mouse;
            Keyboard = keyboard;
            _renderEngine = renderEngine;
            _deviceResolver = deviceResolver;
            _graphicsResourceCreator = graphicsResourceCreator;

            UpdateOrder = (int)ComponentUpdateOrderEnum.Gizmo;
            DrawOrder = (int)ComponentDrawOrderEnum.Gizmo;
        }

        public override void Initialize()
        {
            Gizmo = new Gizmo(_camera, Mouse, _deviceResolver.Device, _renderEngine, _graphicsResourceCreator) { ActivePivot = PivotType.ObjectCenter };
            Gizmo.TranslateEvent += OnTranslate;
            Gizmo.RotateEvent += OnRotate;
            Gizmo.ScaleEvent += OnScale;
            Gizmo.StartEvent += OnDragStart;
            Gizmo.StopEvent += OnDragEnd;
            Gizmo.Selection.Add(Target);
            OnGizmoCreated(Gizmo);
        }

        // There is something to edit and editing is on
        protected abstract bool HasTarget { get; }
        protected bool IsActive => HasTarget && Gizmo != null;

        // Called every frame the gizmo is active
        protected abstract void SyncTarget();

        protected virtual void OnGizmoCreated(Gizmo gizmo) { }
        // False refuses the drag, which then leaves the mouse alone
        protected virtual bool CanStartDrag() => true;
        protected virtual void OnDragStarted() { }
        protected virtual void OnDragCompleted(bool cancelled) { }
        protected virtual bool ShouldCancelDrag => false;
        protected virtual void ApplyTranslation(Vector3 worldDelta) { }
        protected virtual void ApplyRotation(Matrix delta) { }
        protected virtual void ApplyScale(Vector3 delta) { }

        public override void Update(GameTime gameTime)
        {
            if (_ignoreUntilRelease && Mouse.State().LeftButton == ButtonState.Released)
                _ignoreUntilRelease = false;
            if (IsDragActive && Mouse.MouseOwner != this)
                InterruptDrag(); // another component took the mouse mid-drag
            if (IsDragActive && ShouldCancelDrag)
                CancelDrag();

            if (!IsActive)
                return;

            SyncTarget();
            var isCameraMoving = Keyboard.IsKeyDown(Keys.LeftAlt);
            Gizmo!.Update(gameTime, !isCameraMoving);
        }

        public override void Draw(GameTime gameTime)
        {
            if (IsActive)
                Gizmo!.Draw();
        }

        /// <summary>Ends a drag still held: what it did is kept as its own step, the rest is ignored so it can't move the next target.</summary>
        public void InterruptDrag() => StopDrag(cancelled: false);

        // Ends a drag still held, and the subclass puts its target back
        protected void CancelDrag() => StopDrag(cancelled: true);

        void StopDrag(bool cancelled)
        {
            if (!IsDragActive)
                return;

            _ignoreUntilRelease = true;
            CompleteDrag(cancelled);
            Gizmo?.ResetDeltas();
        }

        protected void OnDragStart()
        {
            if (_ignoreUntilRelease || IsDragActive || !CanStartDrag())
                return;

            Mouse.MouseOwner = this;
            IsDragActive = true;
            OnDragStarted();
        }

        protected void OnDragEnd() => CompleteDrag(cancelled: false);

        void CompleteDrag(bool cancelled)
        {
            if (!IsDragActive)
                return;

            IsDragActive = false;
            if (Mouse.MouseOwner == this)
            {
                Mouse.MouseOwner = null;
                Mouse.ClearStates();
            }
            OnDragCompleted(cancelled);
        }

        bool AcceptsDeltas => IsDragActive && !_ignoreUntilRelease;

        protected void OnTranslate(ITransformable transformable, TransformationEventArgs e)
        {
            if (AcceptsDeltas)
                ApplyTranslation((Vector3)e.Value!);
        }

        protected void OnRotate(ITransformable transformable, TransformationEventArgs e)
        {
            if (AcceptsDeltas)
                ApplyRotation((Matrix)e.Value!);
        }

        protected void OnScale(ITransformable transformable, TransformationEventArgs e)
        {
            if (AcceptsDeltas)
                ApplyScale((Vector3)e.Value!);
        }

        public void Dispose()
        {
            InterruptDrag();
            Gizmo?.Dispose();
        }

        protected sealed class GizmoTarget : ITransformable
        {
            public Vector3 Position { get; set; }
            public Vector3 Scale { get; set; } = Vector3.One;
            public Quaternion Orientation { get; set; } = Quaternion.Identity;
            public Vector3 GetObjectCentre() => Position;
        }
    }
}
