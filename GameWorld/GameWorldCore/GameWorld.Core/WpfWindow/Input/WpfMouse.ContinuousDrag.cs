using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using GameWorld.Core.Components.Navigation;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Point = System.Windows.Point;
using Mouse = System.Windows.Input.Mouse;

namespace GameWorld.Core.WpfWindow.Input
{
    public partial class WpfMouse
    {
        private ViewportPointerCaptureMode? _captureMode;
        private Window? _captureWindow;
        private HwndSource? _captureSource;
        private nint _dpiContext;
        private NativeRectangle _previousClip;
        private NativeRectangle _activeClip;
        private bool _hasClip;
        private bool _sampling;
        private bool _cursorHidden;
        private Cursor? _previousCursor;
        private ContinuousPointerMotion _motion;

        internal event Action? CaptureInterrupted;

        internal long InputGeneration { get; private set; }
        internal bool IsWrapping => _captureMode == ViewportPointerCaptureMode.ContinuousWrap;

        internal bool TryBeginCapture(ViewportPointerCaptureMode mode)
        {
            if (_disposed || _captureMode.HasValue || !_focusElement.IsVisible || !_focusElement.IsKeyboardFocused ||
                _focusElement.ActualWidth <= 0 || _focusElement.ActualHeight <= 0)
                return false;

            var window = Window.GetWindow(_focusElement);
            var source = PresentationSource.FromVisual(_focusElement) as HwndSource;
            if (window?.IsActive != true || source == null || source.IsDisposed)
                return false;
            if (!_focusElement.CaptureMouse())
                return false;

            _captureMode = mode;
            _captureWindow = window;
            _captureSource = source;
            _dpiContext = GetWindowDpiAwarenessContext(source.Handle);
            window.Deactivated += OnWindowDeactivated;
            window.LocationChanged += OnCaptureLayoutUpdated;
            _focusElement.LayoutUpdated += OnCaptureLayoutUpdated;

            if (!IsWrapping)
                return true;

            var previousDpi = SetThreadDpiAwarenessContext(_dpiContext);
            try
            {
                if (!TryGetCaptureBounds(out _activeClip) || !GetClipCursor(out _previousClip) ||
                    !ClipCursor(ref _activeClip))
                {
                    EndCapture();
                    return false;
                }

                _hasClip = true;
                if (!GetCursorPos(out var cursor))
                {
                    EndCapture();
                    return false;
                }

                _motion = new ContinuousPointerMotion(ToLogical(cursor));
                _previousCursor = Mouse.OverrideCursor;
                Mouse.OverrideCursor = Cursors.None;
                _cursorHidden = true;
                source.AddHook(OnCapturedWindowMessage);
                return true;
            }
            catch
            {
                EndCapture();
                throw;
            }
            finally { RestoreDpi(previousDpi); }
        }

        internal void EndCapture(bool retainLeftCapture = false)
        {
            if (!_captureMode.HasValue)
                return;

            _captureMode = null;
            InputGeneration++;
            _motion = default;
            _focusElement.LayoutUpdated -= OnCaptureLayoutUpdated;
            if (_captureWindow != null)
            {
                _captureWindow.Deactivated -= OnWindowDeactivated;
                _captureWindow.LocationChanged -= OnCaptureLayoutUpdated;
            }
            if (_captureSource is { IsDisposed: false })
                _captureSource.RemoveHook(OnCapturedWindowMessage);

            var previousDpi = SetThreadDpiAwarenessContext(_dpiContext);
            try
            {
                if (_hasClip && GetClipCursor(out var current) && current.Equals(_activeClip))
                    ClipCursor(ref _previousClip);
            }
            finally
            {
                RestoreDpi(previousDpi);
                _hasClip = false;
                _captureWindow = null;
                _captureSource = null;
                if (_cursorHidden && Mouse.OverrideCursor == Cursors.None)
                    Mouse.OverrideCursor = _previousCursor;
                _cursorHidden = false;
                _previousCursor = null;
                if (!retainLeftCapture || Mouse.LeftButton != MouseButtonState.Pressed)
                    ReleaseWpfCapture();
            }
        }

        internal Vector2 DrainContinuousDelta()
        {
            if (IsWrapping)
                SampleContinuousPointer();
            return _motion.Drain();
        }

        private nint OnCapturedWindowMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
        {
            if (message == 0x0200)
                SampleContinuousPointer();
            return 0;
        }

        private void SampleContinuousPointer()
        {
            if (!IsWrapping || _sampling)
                return;

            _sampling = true;
            var previousDpi = SetThreadDpiAwarenessContext(_dpiContext);
            try
            {
                if (!GetCursorPos(out var cursor) || !GetClipCursor(out var current) || !current.Equals(_activeClip))
                {
                    InterruptInput();
                    return;
                }

                _motion.Observe(ToLogical(cursor));
                var x = WrapCoordinate(cursor.X, _activeClip.Left, _activeClip.Right);
                var y = WrapCoordinate(cursor.Y, _activeClip.Top, _activeClip.Bottom);
                if (x == cursor.X && y == cursor.Y)
                    return;
                if (!SetCursorPos(x, y) || !GetCursorPos(out var landed))
                {
                    InterruptInput();
                    return;
                }

                // Rebase at the actual landing point so the warp and its queued event contribute no motion.
                _position = ToLogical(landed);
                _motion.Rebase(_position);
            }
            finally
            {
                RestoreDpi(previousDpi);
                _sampling = false;
            }
        }

        internal struct ContinuousPointerMotion(Vector2 position)
        {
            private Vector2 _position = position;
            private Vector2 _delta;

            internal void Observe(Vector2 sample)
            {
                _delta += sample - _position;
                _position = sample;
            }

            internal void Rebase(Vector2 sample) => _position = sample;

            internal Vector2 Drain()
            {
                var delta = _delta;
                _delta = Vector2.Zero;
                return delta;
            }
        }

        internal static int WrapCoordinate(int value, int minimum, int maximum)
        {
            const int margin = 2;
            var first = minimum + margin;
            var last = maximum - margin - 1;
            if (last <= first || (value >= first && value <= last))
                return value;

            var length = (long)last - first + 1;
            return first + (int)((((long)value - first) % length + length) % length);
        }

        private Vector2 ToLogical(POINT cursor)
        {
            var point = _focusElement.PointFromScreen(new Point(cursor.X, cursor.Y));
            return new Vector2((float)point.X, (float)point.Y);
        }

        private bool TryGetCaptureBounds(out NativeRectangle bounds)
        {
            bounds = default;
            if (!_focusElement.IsVisible || _captureSource?.IsDisposed != false ||
                PresentationSource.FromVisual(_focusElement) != _captureSource)
                return false;
            var topLeft = _focusElement.PointToScreen(new Point());
            var bottomRight = _focusElement.PointToScreen(new Point(_focusElement.ActualWidth, _focusElement.ActualHeight));
            bounds.Left = Math.Max((int)Math.Ceiling(topLeft.X), GetSystemMetrics(76));
            bounds.Top = Math.Max((int)Math.Ceiling(topLeft.Y), GetSystemMetrics(77));
            bounds.Right = Math.Min((int)Math.Floor(bottomRight.X), GetSystemMetrics(76) + GetSystemMetrics(78));
            bounds.Bottom = Math.Min((int)Math.Floor(bottomRight.Y), GetSystemMetrics(77) + GetSystemMetrics(79));
            return bounds.Right - bounds.Left >= 8 && bounds.Bottom - bounds.Top >= 8;
        }

        private void OnCaptureLayoutUpdated(object? sender, EventArgs e)
        {
            var previousDpi = SetThreadDpiAwarenessContext(_dpiContext);
            try
            {
                if (!TryGetCaptureBounds(out var bounds) || (_hasClip && !bounds.Equals(_activeClip)))
                    InterruptInput();
            }
            finally { RestoreDpi(previousDpi); }
        }

        private void OnCaptureLost(object sender, MouseEventArgs e)
        {
            if (!_releasingCapture && !_focusElement.IsMouseCaptured)
                InterruptInput();
        }

        private void OnInputFocusLost(object sender, KeyboardFocusChangedEventArgs e) => InterruptInput();
        private void OnInputUnloaded(object sender, RoutedEventArgs e) => InterruptInput();
        private void OnWindowDeactivated(object? sender, EventArgs e) => InterruptInput();
        private void OnViewportDeactivated(object? sender, EventArgs e) => InterruptInput();

        internal void InterruptInput()
        {
            var hadCapture = _captureMode.HasValue;
            if (hadCapture)
                EndCapture();
            else
            {
                InputGeneration++;
                ReleaseWpfCapture();
            }
            _motion = default;
            _buttonTransitions.Clear();
            _mouseState = new MouseState((int)_position.X, (int)_position.Y, _mouseState.ScrollWheelValue,
                ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            if (hadCapture)
                CaptureInterrupted?.Invoke();
        }

        private static void RestoreDpi(nint previous)
        {
            if (previous != 0)
                SetThreadDpiAwarenessContext(previous);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRectangle
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")] private static extern bool GetClipCursor(out NativeRectangle rectangle);
        [DllImport("user32.dll")] private static extern bool ClipCursor(ref NativeRectangle rectangle);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] private static extern nint GetWindowDpiAwarenessContext(nint hwnd);
        [DllImport("user32.dll")] private static extern nint SetThreadDpiAwarenessContext(nint context);
    }
}
