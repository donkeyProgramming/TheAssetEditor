using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace GameWorld.Core.WpfWindow.Input
{
    public enum MouseButton
    {
        Left,
        Right,
        Middle,
        XButton1,
        XButton2,
    }

    public enum ViewportPointerCaptureMode { UntilRelease, ContinuousWrap }

    [Flags]
    public enum ViewportModifiers { None = 0, Shift = 1, Control = 2, Alt = 4, Windows = 8 }

    [Flags]
    public enum ViewportButtons { None = 0, Left = 1, Right = 2, Middle = 4, XButton1 = 8, XButton2 = 16 }

    public readonly record struct ViewportButtonTransition(
        MouseButton Button, bool IsPressed, Vector2 LogicalPosition, ViewportModifiers Modifiers);

    public readonly record struct ViewportKeyTransition(Keys Key, bool IsPressed, ViewportModifiers Modifiers);
}
