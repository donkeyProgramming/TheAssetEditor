using GameWorld.Core.Components.Navigation;
using GameWorld.Core.WpfWindow;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Shared.Core.ErrorHandling;

namespace GameWorld.Core.Components.Input
{
    public enum MouseButton
    {
        Left,
        Right,
        Middle,
        XButton1,
        XButton2,
    }

    /// <summary>
    /// Cursor types for modal transform operations (Blender-style)
    /// </summary>
    public enum ModalCursorType
    {
        Default,
        Move,       // Four arrows (G key - translate)
        Rotate,     // Circular arrows (R key - rotate)
        Scale,      // Diagonal arrows (S key - scale)
    }

    public interface IMouseComponent : IGameComponent
    {
        int DeletaScrollWheel();
        Vector2 DeltaPosition();
        Vector2 Position();

        bool IsMouseButtonDown(MouseButton button);
        bool IsMouseButtonPressed(MouseButton button);
        bool IsMouseButtonReleased(MouseButton button);

        bool IsMouseOwner(IGameComponent component);
        IGameComponent? MouseOwner { get; set; }

        void ClearStates();
        MouseState State();
        MouseState LastState();

        void Update(GameTime t);

        // Infinite drag support (Blender-style cursor wrapping)
        void SetCursorPosition(int x, int y);
        Vector2 GetScreenSize();

        // Cursor appearance for modal transforms
        void SetModalCursor(ModalCursorType cursorType);
        void ResetCursor();
    }

    public class MouseComponent : BaseComponent, IDisposable, IMouseComponent
    {
        readonly ILogger _logger;

        private MouseState _currentMouseState;
        private MouseState _lastMouseState;
        private readonly WpfMouse _wpfMouse;
        private Vector2 _position;
        private Vector2 _lastPosition;
        private Vector2 _wrappedDelta;
        private bool _hasSample;
        private long _sourceGeneration;
        private ViewportButtons _suppressed;
        private ViewportButtons _awaitingRepress;
        private ViewportButtons _physicalButtons;
        private ViewportButtonTransition[] _legacyTransitions = [];
        private MouseButton? _captureButton;
        private bool _disposed;
        private ViewportButtons _modelButtons;
        private ViewportButtons _modelButtonsHeld;
        private IGameComponent? _modelOwner;

        internal bool HasModelInput { get; set; }
        internal bool HasModelCapture => _modelOwner != null;
        internal ViewportButtonTransition[] ModelingTransitions { get; private set; } = [];
        internal bool NavigationBlocked { get; private set; }
        internal event Action? ModelCaptureLost;
        internal ViewportButtonTransition[] AvailableNavigationTransitions =>
            _modelButtons == ViewportButtons.None ? NavigationTransitions :
                NavigationTransitions.Where(edge => (_modelButtons & FlagOf(edge.Button)) == 0).ToArray();
        internal ViewportButtons AvailableNavigationButtons => NavigationButtons & ~_modelButtons;

        internal long InputGeneration { get; private set; }
        internal ViewportButtonTransition[] NavigationTransitions { get; private set; } = [];
        internal ViewportButtons NavigationButtons => ButtonsOf(_currentMouseState) & ~_awaitingRepress;
        internal Vector2 NavigationDelta => _wpfMouse.IsWrapping ? _wrappedDelta : _position - _lastPosition;
        internal int NavigationWheel => _currentMouseState.ScrollWheelValue - _lastMouseState.ScrollWheelValue;
        internal bool IsNavigationCaptured => _captureButton.HasValue;

        IGameComponent? _mouseOwner;
        public IGameComponent? MouseOwner
        {
            get { return _mouseOwner; }
            set
            {
                if (_mouseOwner != value)
                {
                    if (_mouseOwner != null && value != null)
                    {
                        var error = $"{value.GetType().Name} is trying to steal ownership {_mouseOwner.GetType().Name}";
                        _logger.Here().Error(error);
                        throw new Exception(error);
                    }

                    _mouseOwner = value;
                }
            }
        }

        public MouseComponent(IWpfGame game, IScopedLogger scopedLogger)
        {
            _logger = scopedLogger.ForContext<MouseComponent>();
            _wpfMouse = new WpfMouse(game, true);
            _wpfMouse.CaptureInterrupted += OnCaptureInterrupted;
            UpdateOrder = (int)ComponentUpdateOrderEnum.Input;
        }

        public bool IsMouseOwner(IGameComponent component)
        {
            if (MouseOwner == null || MouseOwner == component)
                return true;
            return false;
        }

        public override void Update(GameTime t)
        {
            _wrappedDelta = _wpfMouse.DrainContinuousDelta();
            UpdateFrame(_wpfMouse.GetState(), _wpfMouse.Position, _wpfMouse.DrainButtonTransitions(),
                WpfMouse.PhysicalButtons, _wpfMouse.InputGeneration);
        }

        internal void UpdateFrame(MouseState current, Vector2 position, ViewportButtonTransition[] transitions,
            ViewportButtons physicalButtons, long sourceGeneration)
        {
            NavigationBlocked = HasModelCapture;
            _modelButtons = _modelButtonsHeld;
            _modelButtonsHeld &= physicalButtons;
            _physicalButtons = physicalButtons;
            _suppressed &= ButtonsOf(_currentMouseState) | _awaitingRepress;
            if (_sourceGeneration != sourceGeneration)
            {
                _sourceGeneration = sourceGeneration;
                InputGeneration++;
                _captureButton = null;
                _awaitingRepress |= physicalButtons;
                _suppressed |= physicalButtons;
                MouseOwner = null;
                _hasSample = false;
            }

            _lastMouseState = _hasSample ? _currentMouseState : current;
            _lastPosition = _hasSample ? _position : position;
            _currentMouseState = current;
            _position = position;
            _hasSample = true;

            _legacyTransitions = transitions;
            if (_awaitingRepress != ViewportButtons.None)
            {
                var filtered = new List<ViewportButtonTransition>(transitions.Length);
                foreach (var edge in transitions)
                {
                    var flag = FlagOf(edge.Button);
                    if ((_awaitingRepress & flag) == 0)
                        filtered.Add(edge);
                    else if (!edge.IsPressed)
                    {
                        _awaitingRepress &= ~flag;
                        _suppressed |= flag;
                    }
                }
                _awaitingRepress &= physicalButtons;
                transitions = filtered.ToArray();
            }
            NavigationTransitions = transitions;
            ModelingTransitions = transitions;
        }

        internal bool TryCaptureModel(IGameComponent owner, ViewportPointerCaptureMode mode) =>
            TryCaptureModel(owner, mode, _wpfMouse.TryBeginCapture);

        internal bool TryCaptureModel(IGameComponent owner, ViewportPointerCaptureMode mode, Func<ViewportPointerCaptureMode, bool> capture)
        {
            if (MouseOwner != null || IsNavigationCaptured || !Enum.IsDefined(mode) || !capture(mode))
                return false;
            MouseOwner = _modelOwner = owner;
            NavigationBlocked = true;
            return true;
        }

        internal void ReleaseModelCapture(bool retainLeftCapture = false)
        {
            if (_modelOwner is not { } owner)
                return;
            _modelOwner = null;
            if (ReferenceEquals(MouseOwner, owner))
                MouseOwner = null;
            foreach (var edge in ModelingTransitions)
                ConsumeModelButton(edge.Button);
            var held = _physicalButtons | WpfMouse.PhysicalButtons;
            foreach (var edge in _wpfMouse.DrainButtonTransitions())
                _modelButtons |= FlagOf(edge.Button);
            _modelButtonsHeld |= held;
            _modelButtons |= held;

            _wpfMouse.EndCapture(retainLeftCapture);
            _sourceGeneration = _wpfMouse.InputGeneration;
            _wrappedDelta = Vector2.Zero;
            _lastPosition = _position;
            NavigationBlocked = true;
        }

        private void OnCaptureInterrupted()
        {
            if (!HasModelCapture)
                return;
            ReleaseModelCapture();
            ModelCaptureLost?.Invoke();
        }

        internal void ConsumeModelButton(MouseButton button)
        {
            var flag = FlagOf(button);
            _modelButtons |= flag;
            _modelButtonsHeld |= _physicalButtons & flag;
        }

        internal bool TryCaptureNavigation(MouseButton button, ViewportPointerCaptureMode mode)
        {
            if (MouseOwner != null || _captureButton.HasValue || !Enum.IsDefined(mode) ||
                !AvailableNavigationTransitions.Any(edge => edge.Button == button && edge.IsPressed))
                return false;

            var flag = FlagOf(button);
            var held = (NavigationButtons & flag) != 0;
            if (held && !_wpfMouse.TryBeginCapture(mode))
                return false;

            _captureButton = button;
            _suppressed |= flag;
            return true;
        }

        internal void SuppressNavigationButton(MouseButton button) => _suppressed |= FlagOf(button);

        internal void FinishNavigationFrame()
        {
            if (_captureButton is { } button && (NavigationButtons & FlagOf(button)) == 0)
                ReleaseNavigationCapture();
        }

        internal void ReleaseNavigationCapture(bool interrupted = false)
        {
            if (!_captureButton.HasValue && !interrupted)
                return;
            _captureButton = null;
            if (interrupted)
                _wpfMouse.InterruptInput();
            else
                _wpfMouse.EndCapture();
            _sourceGeneration = _wpfMouse.InputGeneration;
            InputGeneration++;
            _lastPosition = _position;
        }

        internal void RebaseNavigationInput()
        {
            var captured = _captureButton;
            ReleaseNavigationCapture();
            InputGeneration++;
            _awaitingRepress |= _physicalButtons | ButtonsOf(_currentMouseState);
            if (captured.HasValue)
                _suppressed |= FlagOf(captured.Value);
            NavigationTransitions = [];
            _lastPosition = _position;
            _lastMouseState = _currentMouseState;
        }

        public bool IsMouseButtonReleased(MouseButton button) =>
            ((_suppressed | _modelButtons) & FlagOf(button)) == 0 &&
            _legacyTransitions.Any(edge => edge.Button == button && !edge.IsPressed);

        public bool IsMouseButtonDown(MouseButton button) => (ButtonsOf(_currentMouseState) & ~(_suppressed | _modelButtons) & FlagOf(button)) != 0;

        public bool IsMouseButtonPressed(MouseButton button) =>
            ((_suppressed | _modelButtons) & FlagOf(button)) == 0 &&
            _legacyTransitions.Any(edge => edge.Button == button && edge.IsPressed);

        internal ViewportButtonTransition? ButtonTransition(MouseButton button, bool pressed)
        {
            foreach (var edge in _legacyTransitions)
                if (edge.Button == button && edge.IsPressed == pressed)
                    return edge;
            return null;
        }

        internal Vector2 ButtonPosition(MouseButton button, bool pressed) =>
            ButtonTransition(button, pressed)?.LogicalPosition ?? _position;

        public Vector2 Position() => _position;
        public Vector2 DeltaPosition() => _lastPosition - _position;
        public int DeletaScrollWheel() => -NavigationWheel;

        public MouseState State() => MaskButtons(_currentMouseState);
        public MouseState LastState() => MaskButtons(_lastMouseState);

        private MouseState MaskButtons(MouseState state)
        {
            var buttons = ButtonsOf(state) & ~(_suppressed | _modelButtons);
            ButtonState Get(ViewportButtons flag) => (buttons & flag) != 0 ? ButtonState.Pressed : ButtonState.Released;
            return new MouseState(state.X, state.Y, state.ScrollWheelValue, Get(ViewportButtons.Left), Get(ViewportButtons.Middle),
                Get(ViewportButtons.Right), Get(ViewportButtons.XButton1), Get(ViewportButtons.XButton2));
        }

        private static ViewportButtons FlagOf(MouseButton button) => (ViewportButtons)(1 << (int)button);

        private static ViewportButtons ButtonsOf(MouseState state) =>
            (state.LeftButton == ButtonState.Pressed ? ViewportButtons.Left : ViewportButtons.None) |
            (state.RightButton == ButtonState.Pressed ? ViewportButtons.Right : ViewportButtons.None) |
            (state.MiddleButton == ButtonState.Pressed ? ViewportButtons.Middle : ViewportButtons.None) |
            (state.XButton1 == ButtonState.Pressed ? ViewportButtons.XButton1 : ViewportButtons.None) |
            (state.XButton2 == ButtonState.Pressed ? ViewportButtons.XButton2 : ViewportButtons.None);

        /// <summary>
        /// Set cursor position in window coordinates (for infinite drag)
        /// </summary>
        public void SetCursorPosition(int x, int y)
        {
            _wpfMouse.SetCursor(x, y);
        }

        /// <summary>
        /// Get the screen/render area size for infinite drag calculations
        /// </summary>
        public Vector2 GetScreenSize()
        {
            return _wpfMouse.GetElementSize();
        }

        /// <summary>
        /// Set cursor appearance for modal transform (Blender-style)
        /// </summary>
        public void SetModalCursor(ModalCursorType cursorType)
        {
            System.Windows.Input.Cursor cursor = cursorType switch
            {
                ModalCursorType.Move => System.Windows.Input.Cursors.SizeAll,      // Four-way arrows
                ModalCursorType.Rotate => System.Windows.Input.Cursors.Hand,       // Hand for rotation (closest to circular)
                ModalCursorType.Scale => System.Windows.Input.Cursors.SizeNWSE,    // Diagonal arrows for scale
                _ => System.Windows.Input.Cursors.Arrow
            };
            _wpfMouse.SetCursorType(cursor);
        }

        /// <summary>
        /// Reset cursor to default arrow
        /// </summary>
        public void ResetCursor()
        {
            _wpfMouse.ResetCursor();
        }

        public void ClearStates()
        {
            _suppressed |= ButtonsOf(_currentMouseState);
            _legacyTransitions = [];
            NavigationTransitions = [];
            _lastMouseState = _currentMouseState;
            _lastPosition = _position;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            ReleaseModelCapture();
            ReleaseNavigationCapture();
            _wpfMouse.CaptureInterrupted -= OnCaptureInterrupted;
            _wpfMouse.Dispose();
            _mouseOwner = null;
        }
    }
}
