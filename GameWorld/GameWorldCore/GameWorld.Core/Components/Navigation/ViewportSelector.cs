using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Shared.Core.Events;

namespace GameWorld.Core.Components.Navigation
{
    public class ViewportSelector : BaseComponent
    {
        private readonly ArcBallCamera _camera;
        private readonly IKeyboardComponent _keyboard;
        private readonly IMouseComponent _mouse;
        private readonly FocusSelectableObjectService _focusService;
        private readonly ViewportGizmo _navigationGizmo;
        private readonly CameraTransitionAnimation _cameraTransition;
        private readonly ViewportNavigationState _navigation;

        public ViewportSelector(ArcBallCamera camera, IKeyboardComponent keyboard, IMouseComponent mouse,
            FocusSelectableObjectService focusService, ViewportGizmo viewportGizmo, IEventHub eventHub, ViewportNavigationState navigation)
        {
            _navigation = navigation;
            _camera = camera;
            _keyboard = keyboard;
            _mouse = mouse;
            _focusService = focusService;
            _navigationGizmo = viewportGizmo;
            _cameraTransition = new CameraTransitionAnimation(camera);
            UpdateOrder = (int)ComponentUpdateOrderEnum.ViewportSelection;
            eventHub.Register<ChangeViewportEvent>(this, e => RequestView(e.Type));
        }

        public override void Update(GameTime gameTime)
        {
            if (_navigation.IsExternalActive || (_mouse as MouseComponent)?.NavigationBlocked == true)
                return;

            HandleAxisClick();
            _cameraTransition.Update(gameTime);
            if (!_cameraTransition.IsTransitioning)
                HandleNumpadShortcuts();
        }

        private void HandleAxisClick()
        {
            if (!_mouse.IsMouseOwner(this))
                return;

            var pressedOverAxis = _mouse is MouseComponent pointer
                ? pointer.AvailableNavigationTransitions.Any(edge => edge.Button == MouseButton.Left && edge.IsPressed &&
                    _navigationGizmo.HitTestAxis(edge.LogicalPosition) != NavigationAxis.None)
                : _mouse.IsMouseButtonPressed(MouseButton.Left) &&
                    _navigationGizmo.HitTestAxis(_mouse.Position()) != NavigationAxis.None;

            if (_mouse.MouseOwner == null && pressedOverAxis)
                _mouse.MouseOwner = this;
            if (_mouse.MouseOwner != this)
                return;

            if (_mouse.IsMouseButtonReleased(MouseButton.Left))
            {
                var position = _mouse is MouseComponent mouse ? mouse.ButtonPosition(MouseButton.Left, pressed: false) : _mouse.Position();
                _navigationGizmo.HandleClick(position);
                if (_mouse is MouseComponent input)
                    input.SuppressNavigationButton(MouseButton.Left);
                _mouse.MouseOwner = null;
                _mouse.ClearStates();
            }
            else if (!_mouse.IsMouseButtonDown(MouseButton.Left))
                _mouse.MouseOwner = null;
        }

        private void HandleNumpadShortcuts()
        {
            if (Released(Keys.NumPad1))
                RequestView(ControlOnRelease(Keys.NumPad1) ? ViewPresetType.Back : ViewPresetType.Front);
            if (Released(Keys.NumPad3))
                RequestView(ControlOnRelease(Keys.NumPad3) ? ViewPresetType.Left : ViewPresetType.Right);
            if (Released(Keys.NumPad7))
                RequestView(ControlOnRelease(Keys.NumPad7) ? ViewPresetType.Bottom : ViewPresetType.Top);
            if (Released(Keys.NumPad5))
            {
                // The camera's applied projection is authoritative after a handoff or outside edit.
                var view = _camera.CurrentProjectionType == ProjectionType.Orthographic
                    ? ViewPresetType.Perspective
                    : ViewPresets.DetectViewPreset(_camera.Yaw, _camera.Pitch) ?? ViewPresetType.Front;
                RequestView(view);
            }
            if (Released(Keys.Decimal))
                _focusService.FocusSelection();
        }

        private bool Released(Keys key) => _navigation.AllowsNativeKey(key) && _keyboard.IsKeyReleased(key);

        private bool ControlOnRelease(Keys key) => _keyboard is KeyboardComponent keyboard
            ? keyboard.IsKeyReleased(key, ViewportModifiers.Control)
            : _keyboard.IsKeyDownOrReleased(Keys.LeftControl) || _keyboard.IsKeyDownOrReleased(Keys.RightControl);

        private void RequestView(ViewPresetType view)
        {
            if ((_mouse as MouseComponent)?.NavigationBlocked == true || _navigation.TryRequestView(view))
                return;
            _cameraTransition.StartTransition(view, _camera.LookAt);
        }

        internal void CancelTransition() => _cameraTransition.CancelTransition();

    }
}
