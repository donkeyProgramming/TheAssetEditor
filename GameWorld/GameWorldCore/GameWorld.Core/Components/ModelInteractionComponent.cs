using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace GameWorld.Core.Components
{
    /// <summary>
    /// An editor's model tool runs after input sampling and before navigation. Keep capture, key ownership
    /// and interaction with the native gizmo in the viewport that owns them.
    /// </summary>
    public abstract class ModelInteractionComponent : BaseComponent, IDisposable
    {
        private readonly MouseComponent? _mouse;
        private readonly WpfKeyboard? _keyboard;
        private readonly GizmoComponent _gizmo;
        private readonly RenderEngineComponent _render;
        private IDisposable? _edges;
        private IDisposable? _lines;
        private bool _routing;

        protected ModelInteractionComponent(IMouseComponent mouse, IKeyboardComponent keyboard, GizmoComponent gizmo,
            SelectionManager selection, RenderEngineComponent render)
        {
            Pointer = mouse;
            _mouse = mouse as MouseComponent;
            _keyboard = (keyboard as KeyboardComponent)?.WpfInput;
            _gizmo = gizmo;
            Selection = selection;
            _render = render;
            UpdateOrder = (int)ComponentUpdateOrderEnum.ModelInteraction;
            DrawOrder = (int)ComponentDrawOrderEnum.ModelOverlay;
        }

        protected SelectionManager Selection { get; }
        protected ISpriteResources Sprites => _render;
        protected IMouseComponent Pointer { get; }
        protected bool NavigationHasPointer => _mouse?.IsNavigationCaptured == true ||
            (Pointer.MouseOwner != null && !ReferenceEquals(Pointer.MouseOwner, this));
        protected ReadOnlySpan<ViewportButtonTransition> PointerTransitions => _mouse?.ModelingTransitions;
        protected Vector2 PointerDelta => _mouse?.NavigationDelta ?? Vector2.Zero;
        protected static ViewportModifiers Modifiers => WpfKeyboard.Modifiers;
        protected bool ForgetConsumedKey(Keys key) => _keyboard?.ForgetConsumedKey(key) == true;

        protected void ConnectToViewport()
        {
            if (_edges != null)
                return;
            _edges = Selection.RegisterEdgeSelectionRestorer(RestoreEdgeSelection);
            _lines = _render.RegisterModelOverlayLines(GetDepthTestedLines);
            Selection.BeforeSelectionChanged += OnSelectionChanged;
            if (_mouse != null)
                _mouse.ModelCaptureLost += OnCaptureLost;
        }

        protected abstract ISelectionState? RestoreEdgeSelection(EdgeSelectionState state);
        protected abstract VertexPositionColor[]? GetDepthTestedLines();
        protected abstract void OnSelectionChanged();
        protected abstract void OnCaptureLost();

        protected void StartRoutingInput(Func<ViewportKeyTransition, Vector2, bool> key, Func<string, Vector2, bool> text)
        {
            if (_routing)
                return;
            if (_keyboard?.RouteKey != null || _mouse?.HasModelInput == true)
                throw new InvalidOperationException("Another model tool already owns viewport input.");
            _routing = true;
            if (_mouse != null)
                _mouse.HasModelInput = true;
            if (_keyboard != null)
            {
                _keyboard.RouteKey = key;
                _keyboard.SetTextRoute(text);
            }
        }

        protected void StopRoutingInput()
        {
            if (!_routing)
                return;
            _routing = false;
            _gizmo.SetModelSuppressed(false);
            if (_mouse != null)
                _mouse.HasModelInput = false;
            if (_keyboard != null)
            {
                _keyboard.RouteKey = null;
                _keyboard.SetTextRoute(null);
            }
        }

        protected bool GizmoSuppressed
        {
            get => _gizmo.IsModelSuppressed;
            set
            {
                if (_routing)
                    _gizmo.SetModelSuppressed(value);
            }
        }

        protected (GizmoAxis Axis, GizmoMode Mode, Vector3 Pivot) HitTestHandle(Vector2 position) =>
            _gizmo.HitTestHandle(position);

        protected void ConsumeButton(MouseButton button) => _mouse?.ConsumeModelButton(button);
        protected bool TryCapturePointer(ViewportPointerCaptureMode mode) =>
            _routing && _mouse?.TryCaptureModel(this, mode) == true;

        protected void ReleasePointerCapture(bool retainLeftCapture)
        {
            if (_mouse?.HasModelCaptureFor(this) == true)
                _mouse.ReleaseModelCapture(retainLeftCapture);
        }

        public virtual void Dispose()
        {
            StopRoutingInput();
            ReleasePointerCapture(false);
            _edges?.Dispose();
            _lines?.Dispose();
            Selection.BeforeSelectionChanged -= OnSelectionChanged;
            if (_mouse != null)
                _mouse.ModelCaptureLost -= OnCaptureLost;
        }
    }
}
