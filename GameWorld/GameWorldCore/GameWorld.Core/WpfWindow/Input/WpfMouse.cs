using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GameWorld.Core.Components.Navigation;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using MouseButton = GameWorld.Core.Components.Input.MouseButton;
using Point = System.Windows.Point;
using Mouse = System.Windows.Input.Mouse;

namespace GameWorld.Core.WpfWindow.Input
{
    public partial class WpfMouse : IDisposable
    {
        private readonly FrameworkElement _focusElement;
        private readonly List<ViewportButtonTransition> _buttonTransitions = [];
        private MouseState _mouseState;
        private Vector2 _position;
        private bool _disposed;
        private bool _captureMouseWithin;
        private bool _releasingCapture;
        private List<Window> _cachedWindowOrder = [];
        private DateTime _windowOrderCacheTime;
        private static readonly TimeSpan s_windowOrderCacheDuration = TimeSpan.FromMilliseconds(100);

        public WpfMouse(IWpfGame focusElement, bool captureMouseWithin)
        {
            _focusElement = focusElement.GetFocusElement();
            _captureMouseWithin = captureMouseWithin;
            _focusElement.MouseWheel += HandleMouse;
            _focusElement.MouseMove += HandleMouse;
            _focusElement.MouseEnter += HandleMouse;
            _focusElement.MouseLeave += HandleMouse;
            _focusElement.MouseDown += HandleMouse;
            _focusElement.MouseUp += HandleMouse;
            _focusElement.LostMouseCapture += OnCaptureLost;
            _focusElement.LostKeyboardFocus += OnInputFocusLost;
            _focusElement.Unloaded += OnInputUnloaded;
            if (_focusElement is D3D11Host viewport)
                viewport.Deactivated += OnViewportDeactivated;
        }

        public bool CaptureMouseWithin
        {
            get => _captureMouseWithin;
            set
            {
                _captureMouseWithin = value;
                if (!value && _captureMode == null)
                    ReleaseWpfCapture();
            }
        }

        public MouseState GetState() => _mouseState;
        internal Vector2 Position => _position;

        internal ViewportButtonTransition[] DrainButtonTransitions()
        {
            if (_buttonTransitions.Count == 0)
                return [];

            var result = _buttonTransitions.ToArray();
            _buttonTransitions.Clear();
            return result;
        }

        internal static ViewportButtons PhysicalButtons =>
            (Mouse.LeftButton == MouseButtonState.Pressed ? ViewportButtons.Left : ViewportButtons.None) |
            (Mouse.RightButton == MouseButtonState.Pressed ? ViewportButtons.Right : ViewportButtons.None) |
            (Mouse.MiddleButton == MouseButtonState.Pressed ? ViewportButtons.Middle : ViewportButtons.None) |
            (Mouse.XButton1 == MouseButtonState.Pressed ? ViewportButtons.XButton1 : ViewportButtons.None) |
            (Mouse.XButton2 == MouseButtonState.Pressed ? ViewportButtons.XButton2 : ViewportButtons.None);

        private void HandleMouse(object sender, MouseEventArgs e)
        {
            if (e.Handled || _disposed)
                return;

            var position = e.GetPosition(_focusElement);
            var captured = _focusElement.IsMouseCaptured;
            if (_captureMode == null)
            {
                if (!captured && !_focusElement.IsMouseDirectlyOver)
                    return;
                if (IsCoveredByAnotherWindow())
                {
                    if (captured)
                        InterruptInput();
                    return;
                }

                if (_focusElement.IsMouseDirectlyOver && e is MouseButtonEventArgs { ButtonState: MouseButtonState.Pressed })
                    _focusElement.Focus();
                if (!captured && _captureMouseWithin && e is MouseButtonEventArgs
                    { ChangedButton: System.Windows.Input.MouseButton.Left, ButtonState: MouseButtonState.Pressed })
                    _focusElement.CaptureMouse();
            }

            _position = new Vector2((float)position.X, (float)position.Y);
            if (e is MouseButtonEventArgs edge)
            {
                var button = edge.ChangedButton switch
                {
                    System.Windows.Input.MouseButton.Left => MouseButton.Left,
                    System.Windows.Input.MouseButton.Right => MouseButton.Right,
                    System.Windows.Input.MouseButton.Middle => MouseButton.Middle,
                    System.Windows.Input.MouseButton.XButton1 => MouseButton.XButton1,
                    _ => MouseButton.XButton2
                };
                _buttonTransitions.Add(new ViewportButtonTransition(button, edge.ButtonState == MouseButtonState.Pressed,
                    _position, WpfKeyboard.Modifiers));
            }

            if (_captureMode == ViewportPointerCaptureMode.ContinuousWrap)
                SampleContinuousPointer();

            _mouseState = new MouseState((int)_position.X, (int)_position.Y,
                _mouseState.ScrollWheelValue + ((e as MouseWheelEventArgs)?.Delta ?? 0),
                (ButtonState)e.LeftButton, (ButtonState)e.MiddleButton, (ButtonState)e.RightButton,
                (ButtonState)e.XButton1, (ButtonState)e.XButton2);

            if (_captureMode == null && e is MouseButtonEventArgs
                { ChangedButton: System.Windows.Input.MouseButton.Left, ButtonState: MouseButtonState.Released })
                ReleaseWpfCapture();
            e.Handled = true;
        }

        private bool IsCoveredByAnotherWindow()
        {
            if (!GetCursorPos(out var cursor))
                return false;
            var now = DateTime.UtcNow;
            if (now - _windowOrderCacheTime > s_windowOrderCacheDuration)
            {
                _cachedWindowOrder = SortWindowsTopToBottom(Application.Current?.Windows.OfType<Window>() ?? []).ToList();
                _windowOrderCacheTime = now;
            }
            var ownWindow = Window.GetWindow(_focusElement);
            foreach (var window in _cachedWindowOrder)
            {
                var position = window.PointFromScreen(new Point(cursor.X, cursor.Y));
                if (window.InputHitTest(position) != null)
                    return window != ownWindow;
            }
            return false;
        }

        public void SetCursor(int x, int y)
        {
            var point = _focusElement.PointToScreen(new Point(x, y));
            SetCursorPos((int)point.X, (int)point.Y);
            _position = new Vector2(x, y);
            var state = _mouseState;
            _mouseState = new MouseState(x, y, state.ScrollWheelValue, state.LeftButton, state.MiddleButton,
                state.RightButton, state.XButton1, state.XButton2);
        }

        public void SetCursorType(Cursor? cursor)
        {
            _focusElement.Cursor = cursor ?? Cursors.Arrow;
            Mouse.OverrideCursor = cursor;
        }

        public void ResetCursor() => SetCursorType(null);
        public Vector2 GetElementSize() => new((float)_focusElement.ActualWidth, (float)_focusElement.ActualHeight);

        private void ReleaseWpfCapture()
        {
            if (!_focusElement.IsMouseCaptured)
                return;
            _releasingCapture = true;
            try { _focusElement.ReleaseMouseCapture(); }
            finally { _releasingCapture = false; }
        }

        public IEnumerable<Window> SortWindowsTopToBottom(IEnumerable<Window> unsorted)
        {
            var byHandle = unsorted.Where(window => window.IsVisible)
                .Where(IsInputOccludingWindow)
                .Select(window => (window, handle: (PresentationSource.FromVisual(window) as HwndSource)?.Handle))
                .Where(item => item.handle.HasValue)
                .ToDictionary(item => item.handle!.Value, item => item.window);

            for (var handle = GetTopWindow(0); handle != 0; handle = GetWindow(handle, 2))
                if (byHandle.TryGetValue(handle, out var window))
                    yield return window;
        }

        internal static bool IsInputOccludingWindow(Window window) =>
            window.ToString() != "Microsoft.VisualStudio.DesignTools.WpfTap.WpfVisualTreeService.Adorners.AdornerWindow";

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            InterruptInput();
            _focusElement.MouseWheel -= HandleMouse;
            _focusElement.MouseMove -= HandleMouse;
            _focusElement.MouseEnter -= HandleMouse;
            _focusElement.MouseLeave -= HandleMouse;
            _focusElement.MouseDown -= HandleMouse;
            _focusElement.MouseUp -= HandleMouse;
            _focusElement.LostMouseCapture -= OnCaptureLost;
            _focusElement.LostKeyboardFocus -= OnInputFocusLost;
            _focusElement.Unloaded -= OnInputUnloaded;
            if (_focusElement is D3D11Host viewport)
                viewport.Deactivated -= OnViewportDeactivated;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
        [DllImport("user32.dll")] private static extern nint GetTopWindow(nint hwnd);
        [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    }
}
