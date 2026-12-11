using System.Windows.Input;

namespace Editors.KitbasherEditor.Core.MenuSystem
{
    public interface IKeyboardHandler
    {
        bool OnKeyReleased(Key key, Key systemKey, ModifierKeys modifierKeys);
        void OnKeyDown(Key key, Key systemKey, ModifierKeys modifiers);
    }
}
