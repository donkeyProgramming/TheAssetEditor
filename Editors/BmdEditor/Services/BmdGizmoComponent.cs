using System;
using Editors.BmdEditor.Exporting;
using Editors.BmdEditor.ViewModels;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Services;
using GameWorld.Core.Utility;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Editors.BmdEditor.Services
{
    /// <summary>
    /// Ported from <c>CscGizmoComponent</c>. Unlike <see cref="GizmoComponent"/>, which bakes transforms into the
    /// vertices, it applies the gizmo's deltas to the selected element's own transform.
    /// </summary>
    public class BmdGizmoComponent : BaseComponent, IDisposable
    {
        readonly ArcBallCamera _camera;
        readonly IMouseComponent _mouse;
        readonly IKeyboardComponent _keyboard;
        readonly RenderEngineComponent _renderEngine;
        readonly IDeviceResolver _deviceResolver;
        readonly IGraphicsResourceCreator _graphicsResourceCreator;

        Gizmo? _gizmo;
        readonly TargetAdapter _adapter = new();
        BmdElementViewModel? _element;
        bool _enabled;

        /// <summary>A drag started or ended: the editor makes the whole drag one undo step.</summary>
        public event Action? DragStarted;
        public event Action? DragEnded;

        public BmdGizmoComponent(
            ArcBallCamera camera,
            IMouseComponent mouseComponent,
            IKeyboardComponent keyboardComponent,
            RenderEngineComponent renderEngine,
            IDeviceResolver deviceResolver,
            IGraphicsResourceCreator graphicsResourceCreator)
        {
            _camera = camera;
            _mouse = mouseComponent;
            _keyboard = keyboardComponent;
            _renderEngine = renderEngine;
            _deviceResolver = deviceResolver;
            _graphicsResourceCreator = graphicsResourceCreator;

            UpdateOrder = (int)ComponentUpdateOrderEnum.Gizmo;
            DrawOrder = (int)ComponentDrawOrderEnum.Gizmo;
        }

        public override void Initialize()
        {
            _gizmo = new Gizmo(_camera, _mouse, _deviceResolver.Device, _renderEngine, _graphicsResourceCreator);
            _gizmo.ActivePivot = PivotType.ObjectCenter;
            _gizmo.TranslateEvent += OnTranslate;
            _gizmo.RotateEvent += OnRotate;
            _gizmo.ScaleEvent += OnScale;
            _gizmo.StartEvent += OnDragStart;
            _gizmo.StopEvent += OnDragEnd;
            _gizmo.Selection.Add(_adapter);
        }

        public void SetMode(GizmoMode mode)
        {
            if (_gizmo == null)
                return;
            if (mode == GizmoMode.Rotate && _element?.SupportsRotate != true)
                return;
            if (mode == GizmoMode.NonUniformScale && _element?.SupportsScale != true)
                return;
            _gizmo.ActiveMode = mode;
            _enabled = true;
        }

        public void Disable() => _enabled = false;

        public void SetTarget(BmdElementViewModel? element)
        {
            _gizmo?.FinishDragIfNeeded();
            _element = element;
            _gizmo?.ResetDeltas();
        }

        bool IsActive => _enabled && _element != null && _gizmo != null;

        public override void Update(GameTime gameTime)
        {
            _gizmo?.FinishDragIfNeeded();
            if (!IsActive)
                return;

            SyncAdapter();
            var isCameraMoving = _keyboard.IsKeyDown(Keys.LeftAlt);
            _gizmo!.Update(gameTime, !isCameraMoving);
        }

        public override void Draw(GameTime gameTime)
        {
            if (IsActive)
                _gizmo!.Draw();
        }

        void SyncAdapter()
        {
            _adapter.Position = _element!.GizmoPosition;
            _adapter.Orientation = _element.GizmoOrientation;
        }

        void OnDragStart()
        {
            _mouse.MouseOwner = this;
            DragStarted?.Invoke();
        }

        void OnDragEnd()
        {
            if (_mouse.MouseOwner == this)
            {
                _mouse.MouseOwner = null;
                _mouse.ClearStates();
            }
            DragEnded?.Invoke();
        }

        void OnTranslate(ITransformable transformable, TransformationEventArgs e)
        {
            if (!IsActive)
                return;

            var worldDelta = (Vector3)e.Value!;
            _element!.ApplyTranslateDelta(worldDelta);
            _adapter.Position += worldDelta;
        }

        void OnRotate(ITransformable transformable, TransformationEventArgs e)
        {
            if (!IsActive || _element?.SupportsRotate != true)
                return;

            var deltaMatrix = (Matrix)e.Value!;
            var deltaDegrees = TerryTransform.ExtractSmallRotationDeltaDegrees(deltaMatrix);
            _element.ApplyRotateDelta(deltaDegrees);
        }

        void OnScale(ITransformable transformable, TransformationEventArgs e)
        {
            if (!IsActive || _element?.SupportsScale != true)
                return;

            var value = (Vector3)e.Value!;
            var component = value.X != 0 ? value.X : value.Y != 0 ? value.Y : value.Z;
            var factor = 1 + component;
            if (Math.Abs(factor) < 0.001f)
                return;

            _element.ApplyScaleFactor(factor);
        }

        public void Dispose()
        {
            _gizmo?.Dispose();
        }

        class TargetAdapter : ITransformable
        {
            public Vector3 Position { get; set; }
            public Vector3 Scale { get; set; } = Vector3.One;
            public Quaternion Orientation { get; set; } = Quaternion.Identity;
            public Vector3 GetObjectCentre() => Position;
        }
    }
}
