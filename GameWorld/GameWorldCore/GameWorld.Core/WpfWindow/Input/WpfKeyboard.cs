using System.Windows;
using System.Windows.Input;
using GameWorld.Core.Components.Navigation;
using Microsoft.Xna.Framework.Input;
using Keyboard = System.Windows.Input.Keyboard;

namespace GameWorld.Core.WpfWindow.Input
{
    public sealed class WpfKeyboard : IDisposable
    {
        private static readonly (Key WpfKey, Keys Key)[] s_modifierKeys =
        [
            (Key.LeftAlt, Keys.LeftAlt), (Key.RightAlt, Keys.RightAlt),
            (Key.LeftShift, Keys.LeftShift), (Key.RightShift, Keys.RightShift),
            (Key.LeftCtrl, Keys.LeftControl), (Key.RightCtrl, Keys.RightControl),
        ];

        private readonly FrameworkElement _element;
        private readonly Func<Key, bool> _isKeyDown;
        private readonly HashSet<Keys> _held = [];
        private readonly List<ViewportKeyTransition> _transitions = [];

        public WpfKeyboard(IWpfGame focusElement) : this(focusElement, Keyboard.IsKeyDown) { }

        internal WpfKeyboard(IWpfGame focusElement, Func<Key, bool> isKeyDown)
        {
            _element = focusElement.GetFocusElement();
            _isKeyDown = isKeyDown;
            _element.PreviewKeyDown += OnKeyDown;
            _element.PreviewKeyUp += OnKeyUp;
            _element.GotKeyboardFocus += OnGotFocus;
            _element.LostKeyboardFocus += OnLostFocus;
            _element.Unloaded += OnUnloaded;
            if (_element is D3D11Host viewport)
                viewport.Deactivated += OnViewportDeactivated;
            if (_element.IsKeyboardFocused)
                SyncHeldModifiers();
        }

        public KeyboardState GetState() => new(_held.ToArray());

        internal ViewportKeyTransition[] DrainTransitions()
        {
            if (_transitions.Count == 0)
                return [];

            var result = _transitions.ToArray();
            _transitions.Clear();
            return result;
        }

        internal static ViewportModifiers Modifiers
        {
            get
            {
                var modifiers = Keyboard.Modifiers;
                var result = ViewportModifiers.None;
                if ((modifiers & ModifierKeys.Shift) != 0) result |= ViewportModifiers.Shift;
                if ((modifiers & ModifierKeys.Control) != 0) result |= ViewportModifiers.Control;
                if ((modifiers & ModifierKeys.Alt) != 0) result |= ViewportModifiers.Alt;
                if ((modifiers & ModifierKeys.Windows) != 0) result |= ViewportModifiers.Windows;
                return result;
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e) => Record(e, true);
        private void OnKeyUp(object sender, KeyEventArgs e) => Record(e, false);

        private void Record(KeyEventArgs e, bool pressed)
        {
            // Preview events from overlays must keep following WPF's normal routing.
            if (!_element.IsKeyboardFocused || !ReferenceEquals(e.OriginalSource, _element))
                return;

            var key = (Keys)KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key);
            var modifiers = Modifiers;
            RecordTransition(key, pressed, modifiers);

            // The viewport handles F4 on release. Keep Kitbash's WPF binding available outside the viewport.
            if (key == Keys.F4 && modifiers == ViewportModifiers.None)
                e.Handled = true;
        }

        internal void RecordTransition(Keys key, bool pressed, ViewportModifiers modifiers)
        {
            if (key != Keys.None && (pressed ? _held.Add(key) : _held.Remove(key)))
                _transitions.Add(new ViewportKeyTransition(key, pressed, modifiers));
        }

        private void SyncHeldModifiers()
        {
            foreach (var (wpfKey, key) in s_modifierKeys)
            {
                if (_isKeyDown(wpfKey))
                    _held.Add(key);
                else
                    _held.Remove(key);
            }
        }

        private void Clear()
        {
            _held.Clear();
            _transitions.Clear();
        }

        private void OnGotFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (ReferenceEquals(e.NewFocus, _element))
                SyncHeldModifiers();
        }

        private void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e) => Clear();
        private void OnUnloaded(object sender, RoutedEventArgs e) => Clear();
        private void OnViewportDeactivated(object? sender, EventArgs e) => Clear();

        public void Dispose()
        {
            _element.PreviewKeyDown -= OnKeyDown;
            _element.PreviewKeyUp -= OnKeyUp;
            _element.GotKeyboardFocus -= OnGotFocus;
            _element.LostKeyboardFocus -= OnLostFocus;
            _element.Unloaded -= OnUnloaded;
            if (_element is D3D11Host viewport)
                viewport.Deactivated -= OnViewportDeactivated;
            Clear();
        }
    }
}
