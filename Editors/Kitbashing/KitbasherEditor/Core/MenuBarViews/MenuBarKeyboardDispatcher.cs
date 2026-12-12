using System.Windows.Input;
using Editors.KitbasherEditor.Core.MenuSystem;

namespace Editors.KitbasherEditor.Core.MenuBarViews
{
    /// <summary>
    /// Encapsulates the keyboard event dispatch logic for MenuBarView.
    /// Extracted to enable unit testing of the visibility and source-filtering guards.
    /// </summary>
    public class MenuBarKeyboardDispatcher
    {
        private readonly Func<bool> _isVisible;
        private readonly Func<IKeyboardHandler?> _getHandler;
        private readonly Func<bool>? _suppressNativeToolHotkeys;

        public MenuBarKeyboardDispatcher(Func<bool> isVisible, Func<IKeyboardHandler?> getHandler)
            : this(isVisible, getHandler, null) { }

        internal MenuBarKeyboardDispatcher(Func<bool> isVisible, Func<IKeyboardHandler?> getHandler,
            Func<bool>? suppressNativeToolHotkeys)
        {
            _isVisible = isVisible;
            _getHandler = getHandler;
            _suppressNativeToolHotkeys = suppressNativeToolHotkeys;
        }

        private bool CanDispatch(Key key, Key systemKey, ModifierKeys modifiers, bool isSourceTextBox)
        {
            if (!_isVisible() || (isSourceTextBox && modifiers == ModifierKeys.None))
                return false;

            var virtualKey = key == Key.System ? systemKey : key;
            return modifiers != ModifierKeys.None || virtualKey is not (Key.Q or Key.W or Key.E or Key.R) ||
                _suppressNativeToolHotkeys?.Invoke() != true;
        }

        /// <summary>
        /// Returns true if the event was dispatched to the handler.
        /// </summary>
        public bool HandleKeyUp(Key key, Key systemKey, ModifierKeys modifiers, bool isSourceTextBox)
        {
            if (!CanDispatch(key, systemKey, modifiers, isSourceTextBox))
                return false;

            if (_getHandler() is IKeyboardHandler handler)
            {
                handler.OnKeyReleased(key, systemKey, modifiers);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Returns true if the event was dispatched to the handler.
        /// </summary>
        public bool HandleKeyDown(Key key, Key systemKey, ModifierKeys modifiers, bool isSourceTextBox)
        {
            if (!CanDispatch(key, systemKey, modifiers, isSourceTextBox))
                return false;

            if (_getHandler() is IKeyboardHandler handler)
            {
                handler.OnKeyDown(key, systemKey, modifiers);
                return true;
            }

            return false;
        }
    }
}
