using System.Windows.Input;
using Editors.KitbasherEditor.Core.MenuSystem;

namespace Test.KitbashEditor.Keyboard
{
    /// <summary>
    /// Minimal <see cref="IKeyboardHandler"/> that mirrors the dispatch pattern used
    /// by <c>MenuBarViewModel</c>:
    /// <list type="bullet">
    ///   <item><description><see cref="OnKeyDown"/> → no hotkey dispatch.</description></item>
    ///   <item><description><see cref="OnKeyReleased"/> → hotkey dispatch via <see cref="ActionHotkeyHandler"/>.</description></item>
    /// </list>
    /// </summary>
    public sealed class TestableKeyboardHandler : IKeyboardHandler
    {
        private readonly ActionHotkeyHandler _hotkeys;

        public TestableKeyboardHandler(ActionHotkeyHandler hotkeys) => _hotkeys = hotkeys;

        public void OnKeyDown(Key key, Key systemKey, ModifierKeys modifiers) { /* intentionally empty */ }

        public bool OnKeyReleased(Key key, Key systemKey, ModifierKeys modifierKeys)
            => _hotkeys.TriggerCommand(key, modifierKeys);
    }
}
