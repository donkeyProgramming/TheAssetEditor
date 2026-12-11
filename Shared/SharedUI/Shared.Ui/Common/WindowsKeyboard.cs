using System.Windows.Input;

namespace Shared.Ui.Common
{
    public interface IWindowsKeyboard
    {
        bool IsKeyDown(Key key);
    }

    public class WindowKeyboard : IWindowsKeyboard
    {
        public bool IsKeyDown(Key key)
        {
            return Keyboard.IsKeyDown(key);
        }
    }
}
