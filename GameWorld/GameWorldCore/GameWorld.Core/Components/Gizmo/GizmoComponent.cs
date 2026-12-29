using GameWorld.Core.Commands;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;

namespace GameWorld.Core.Components.Gizmo
{
    public class GizmoComponent : BaseComponent, IDisposable
    {
        private readonly IMouseComponent _mouse;
        private readonly IEventHub _eventHub;

        private readonly IKeyboardComponent _keyboard;
        private readonly SelectionManager _selectionManager;
        private readonly CommandManager _commandManager;
        private readonly ArcBallCamera _camera;
        private readonly RenderEngineComponent _resourceLibary;
        private readonly IDeviceResolver _deviceResolverComponent;
        private readonly IUiCommandFactory _commandFactory;
        private readonly IGraphicsResourceCreator _graphicsResourceCreator;
        private readonly IScopedLogger _scopedLogger;
        Gizmo _gizmo;
        bool _isEnabled = false;
        TransformGizmoWrapper _activeTransformation;
        bool _isCtrlPressed = false;


        public GizmoComponent(IEventHub eventHub,
            IKeyboardComponent keyboardComponent, IMouseComponent mouseComponent, ArcBallCamera camera, CommandManager commandExecutor,
            RenderEngineComponent resourceLibary, IDeviceResolver deviceResolverComponent, IUiCommandFactory commandFactory,
            SelectionManager selectionManager, IGraphicsResourceCreator graphicsResourceCreator, IScopedLogger scopedLogger)
        {
            UpdateOrder = (int)ComponentUpdateOrderEnum.Gizmo;
            DrawOrder = (int)ComponentDrawOrderEnum.Gizmo;
            _eventHub = eventHub;
            _keyboard = keyboardComponent;
            _mouse = mouseComponent;
            _camera = camera;
            _commandManager = commandExecutor;
            _resourceLibary = resourceLibary;
            _deviceResolverComponent = deviceResolverComponent;
            _commandFactory = commandFactory;
            _selectionManager = selectionManager;
            _graphicsResourceCreator = graphicsResourceCreator;
            _scopedLogger = scopedLogger;

            _eventHub.Register<SelectionChangedEvent>(this, Handle);
        }

        public override void Initialize()
        {
            _gizmo = new Gizmo(_camera, _mouse, _deviceResolverComponent.Device, _resourceLibary, _graphicsResourceCreator);
            _gizmo.ActivePivot = PivotType.ObjectCenter;
            _gizmo.TranslateEvent += GizmoTranslateEvent;
            _gizmo.RotateEvent += GizmoRotateEvent;
            _gizmo.ScaleEvent += GizmoScaleEvent;
            _gizmo.StartEvent += GizmoTransformStart;
            _gizmo.StopEvent += GizmoTransformEnd;
            if (_activeTransformation != null)
                _gizmo.Selection.Add(_activeTransformation);
        }

        private void OnSelectionChanged(ISelectionState state)
        {
            // The selection can change before Initialize, which then picks up the transformation
            _gizmo?.FinishDragIfNeeded();
            _activeTransformation = TransformGizmoWrapper.CreateFromSelectionState(state, _commandFactory, _scopedLogger);
            if (_gizmo == null)
                return;

            _gizmo.Selection.Clear();
            if (_activeTransformation != null)
                _gizmo.Selection.Add(_activeTransformation);

            _gizmo.ResetDeltas();
        }

        private void GizmoTransformStart()
        {
            _mouse.MouseOwner = this;
            _activeTransformation.Start(_commandManager);
        }

        private void GizmoTransformEnd()
        {
            _activeTransformation?.Stop(_commandManager);
            if (_mouse.MouseOwner == this)
            {
                _mouse.MouseOwner = null;
                _mouse.ClearStates();
            }
        }


        private void GizmoTranslateEvent(ITransformable transformable, TransformationEventArgs e)
        {
            _activeTransformation.GizmoTranslateEvent((Vector3)e.Value, e.Pivot);
        }

        private void GizmoRotateEvent(ITransformable transformable, TransformationEventArgs e)
        {
            _activeTransformation.GizmoRotateEvent((Matrix)e.Value, e.Pivot);
        }

        private void GizmoScaleEvent(ITransformable transformable, TransformationEventArgs e)
        {
            var value = (Vector3)e.Value;
            if (_isCtrlPressed)
            {
                if (value.X != 0)
                    value = new Vector3(value.X);
                else if (value.Y != 0)
                    value = new Vector3(value.Y);
                else if (value.Z != 0)
                    value = new Vector3(value.Z);
            }

            _activeTransformation.GizmoScaleEvent(value, e.Pivot);
        }

        internal bool IsModelSuppressed { get; private set; }
        private bool _toolLocked;

        /// <summary>Hides the gizmo and ignores it completely, until unlocked. Independent of the interaction routing suppression.</summary>
        public void SetToolLocked(bool locked)
        {
            if (_toolLocked == locked)
                return;
            _toolLocked = locked;
            if (locked && _gizmo != null)
            {
                _gizmo.FinishDragIfNeeded(force: true);
                _gizmo.ActiveAxis = GizmoAxis.None;
            }
        }

        private bool IsHidden => IsModelSuppressed || _toolLocked;

        internal void SetModelSuppressed(bool suppressed)
        {
            if (IsModelSuppressed == suppressed)
                return;
            IsModelSuppressed = suppressed;
            if (suppressed && _gizmo != null)
            {
                _gizmo.FinishDragIfNeeded(force: true);
                _gizmo.ActiveAxis = GizmoAxis.None;
            }
        }

        public override void Update(GameTime gameTime)
        {
            if (IsHidden)
                return;

            _gizmo.FinishDragIfNeeded();
            var selectionMode = _selectionManager.GetState().Mode;
            switch (selectionMode)
            {
                case GeometrySelectionMode.Object:
                case GeometrySelectionMode.Face:
                case GeometrySelectionMode.Vertex:
                case GeometrySelectionMode.Bone:
                    break;
                default:
                    return;
            }

            if (!_isEnabled)
                return;

            _isCtrlPressed = _keyboard.IsKeyDown(Keys.LeftControl);
            if (_gizmo.ActiveMode == GizmoMode.NonUniformScale && _isCtrlPressed)
                _gizmo.ActiveMode = GizmoMode.UniformScale;
            else if (_gizmo.ActiveMode == GizmoMode.UniformScale && !_isCtrlPressed)
                _gizmo.ActiveMode = GizmoMode.NonUniformScale;

            var isCameraMoving = _keyboard.IsKeyDown(Keys.LeftAlt);
            _gizmo.Update(gameTime, !isCameraMoving);
        }

        internal (GizmoAxis Axis, GizmoMode Mode, Vector3 Pivot) HitTestHandle(Vector2 position) =>
            !IsHidden && _isEnabled && _gizmo != null ? _gizmo.HitTestHandle(position) : (GizmoAxis.None, default, default);

        public void SetGizmoMode(GizmoMode mode)
        {
            _gizmo.ActiveMode = mode;
            _isEnabled = true;
        }

        public void SetGizmoPivot(PivotType type)
        {
            _gizmo.ActivePivot = type;
        }

        public void Disable()
        {
            _isEnabled = false;
        }

        public override void Draw(GameTime gameTime)
        {
            if (IsHidden)
                return;

            var selectionMode = _selectionManager.GetState().Mode;

            switch (selectionMode)
            {
                case GeometrySelectionMode.Object:
                case GeometrySelectionMode.Face:
                case GeometrySelectionMode.Vertex:
                case GeometrySelectionMode.Bone:
                    break;
                default:
                    return;
            }

            if (!_isEnabled)
                return;

            _gizmo.Draw();
        }

        public void ResetScale()
        {
            _gizmo.ScaleModifier = 1;
        }

        public void ModifyGizmoScale(float v)
        {
            _gizmo.ScaleModifier += v;
        }

        public void Dispose()
        {
            _gizmo?.Dispose();
        }

        public void Handle(SelectionChangedEvent notification) => OnSelectionChanged(notification.NewState);
    }
}
