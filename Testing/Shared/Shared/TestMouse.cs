using GameWorld.Core.Components.Input;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Test.TestingUtility.Shared
{
    // A mouse for driving components in tests: an owner to take and a left button to hold or release
    public class TestMouse : IMouseComponent
    {
        public IGameComponent? MouseOwner { get; set; }
        public ButtonState LeftButton { get; set; } = ButtonState.Pressed;

        public MouseState State() => new(0, 0, 0, LeftButton, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        public MouseState LastState() => State();
        public bool IsMouseOwner(IGameComponent component) => MouseOwner == component;
        public bool IsMouseButtonDown(MouseButton button) => button == MouseButton.Left && LeftButton == ButtonState.Pressed;
        public bool IsMouseButtonPressed(MouseButton button) => false;
        public bool IsMouseButtonReleased(MouseButton button) => false;
        public int DeletaScrollWheel() => 0;
        public Vector2 DeltaPosition() => Vector2.Zero;
        public Vector2 Position() => Vector2.Zero;
        public Vector2 GetScreenSize() => Vector2.Zero;
        public void ClearStates() { }
        public void Initialize() { }
        public void Update(GameTime t) { }
        public void SetCursorPosition(int x, int y) { }
        public void SetModalCursor(ModalCursorType cursorType) { }
        public void ResetCursor() { }
    }
}
