using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Shared.Core.Settings;

namespace GameWorld.Core.Components.Navigation
{
    public class CameraController : BaseComponent
    {
        private readonly ArcBallCamera _camera;
        private readonly IMouseComponent _mouse;
        private readonly IKeyboardComponent _keyboard;
        private readonly ViewportNavigationState _navigation;
        // Settings > Viewport's camera speeds, read each frame so a saved change applies straight away
        private readonly ApplicationSettingsService? _settingsService;

        public CameraController(ArcBallCamera camera, IMouseComponent mouse, IKeyboardComponent keyboard, ViewportNavigationState navigation,
            ApplicationSettingsService? settingsService = null)
        {
            _settingsService = settingsService;
            _navigation = navigation;
            _camera = camera;
            _mouse = mouse;
            _keyboard = keyboard;
            UpdateOrder = (int)ComponentUpdateOrderEnum.Camera;
        }

        public override void Update(GameTime gameTime) => Update(_mouse, _keyboard);

        public void Update(IMouseComponent mouse, IKeyboardComponent keyboard)
        {
            var pointer = mouse as MouseComponent;
            if (_navigation.IsExternalActive || pointer?.NavigationBlocked == true)
                return;

            var reset = keyboard is KeyboardComponent input
                ? input.Transitions.Any(edge => edge.Key == Keys.F4 && !edge.IsPressed && edge.Modifiers == ViewportModifiers.None)
                : keyboard.IsKeyReleased(Keys.F4);
            if (reset && _navigation.AllowsNativeKey(Keys.F4))
            {
                _navigation.CancelTransition();
                _camera.LookAt = Vector3.Zero;
                _camera.Zoom = 10;
            }

            var settings = _settingsService?.CurrentSettings;
            var zoomSpeed = settings?.CameraZoomSpeed ?? 1;
            var orbitSpeed = settings?.CameraOrbitSpeed ?? 1;
            var panSpeed = settings?.CameraPanSpeed ?? 1;

            var wheel = Math.Clamp(mouse.DeletaScrollWheel(), -250, 250);
            if (settings?.InvertCameraZoom == true)
                wheel = -wheel;
            if (wheel != 0)
            {
                _navigation.CancelTransition();
                // A step can't shrink the view to nothing or turn it inside out, however fast the zoom is set
                if (_camera.CurrentProjectionType == ProjectionType.Orthographic)
                    _camera.OrthoSize += Math.Max(wheel * 0.001f * zoomSpeed, -0.9f) * _camera.OrthoSize;
                else
                    _camera.Zoom += Math.Max(wheel * 0.0005f * zoomSpeed, -0.9f) * _camera.Zoom;
            }

            if (!mouse.IsMouseOwner(this))
                return;

            if (!keyboard.IsKeyDown(Keys.LeftAlt) || !_navigation.AllowsNativeKey(Keys.LeftAlt))
            {
                if (mouse.MouseOwner == this)
                {
                    mouse.MouseOwner = null;
                    mouse.ClearStates();
                }
                return;
            }

            if (pointer?.HasModelInput == true &&
                (pointer.AvailableNavigationButtons & (ViewportButtons.Left | ViewportButtons.Right)) == 0)
            {
                if (mouse.MouseOwner == this)
                    mouse.MouseOwner = null;
                return;
            }

            mouse.MouseOwner = this;
            var delta = mouse.DeltaPosition();
            var buttons = pointer?.AvailableNavigationButtons;
            if (mouse.IsMouseButtonDown(MouseButton.Left) && (buttons == null || (buttons.Value & ViewportButtons.Left) != 0) && delta != Vector2.Zero)
            {
                _navigation.CancelTransition();
                _camera.UseNativeOrbit();
                _camera.Yaw -= delta.X * 0.01f * orbitSpeed;
                _camera.Pitch += delta.Y * 0.01f * orbitSpeed;
                _camera.CurrentProjectionType = ProjectionType.Perspective;
            }
            if (mouse.IsMouseButtonDown(MouseButton.Right) && (buttons == null || (buttons.Value & ViewportButtons.Right) != 0) && delta != Vector2.Zero)
            {
                _navigation.CancelTransition();
                _camera.MoveCameraRight(-delta.X * 0.001f * panSpeed * _camera.Zoom);
                _camera.MoveCameraUp(-delta.Y * 0.001f * panSpeed * _camera.Zoom);
            }
        }
    }
}
