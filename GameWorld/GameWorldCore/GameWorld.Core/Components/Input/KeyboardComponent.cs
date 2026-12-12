using GameWorld.Core.Components.Navigation;
using GameWorld.Core.WpfWindow;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace GameWorld.Core.Components.Input
{
    public interface IKeyboardComponent : IGameComponent
    {
        bool IsKeyComboReleased(Keys key, Keys modificationKey);
        bool IsKeyDown(Keys key);
        bool IsKeyDownOrReleased(Keys key);
        bool IsKeyReleased(Keys key);
        bool IsKeyUp(Keys key);
        void Update(GameTime t);
    }

    public class KeyboardComponent : BaseComponent, IKeyboardComponent, IDisposable
    {
        private readonly WpfKeyboard _wpfKeyboard;
        private KeyboardState _currentKeyboardState;

        internal WpfKeyboard WpfInput => _wpfKeyboard;
        internal ViewportKeyTransition[] Transitions { get; private set; } = [];
        internal ViewportModifiers Modifiers { get; private set; }
        internal Keys[] HeldKeys => _currentKeyboardState.GetPressedKeys();

        public KeyboardComponent(IWpfGame game)
        {
            _wpfKeyboard = new WpfKeyboard(game);
            UpdateOrder = (int)ComponentUpdateOrderEnum.Input;
        }

        public override void Update(GameTime t)
        {
            _currentKeyboardState = _wpfKeyboard.GetState();
            Transitions = _wpfKeyboard.DrainTransitions();
            Modifiers = WpfKeyboard.Modifiers;
        }

        public bool IsKeyReleased(Keys key) => Transitions.Any(edge => edge.Key == key && !edge.IsPressed);

        internal bool IsKeyReleased(Keys key, ViewportModifiers modifiers) =>
            Transitions.Any(edge => edge.Key == key && !edge.IsPressed && (edge.Modifiers & modifiers) == modifiers);

        public bool IsKeyComboReleased(Keys key, Keys modificationKey) => modificationKey switch
        {
            Keys.LeftControl or Keys.RightControl => IsKeyReleased(key, ViewportModifiers.Control),
            Keys.LeftAlt or Keys.RightAlt => IsKeyReleased(key, ViewportModifiers.Alt),
            Keys.LeftShift or Keys.RightShift => IsKeyReleased(key, ViewportModifiers.Shift),
            _ => IsKeyReleased(key) && IsKeyDownOrReleased(modificationKey)
        };

        public bool IsKeyDown(Keys key) => _currentKeyboardState.IsKeyDown(key);
        public bool IsKeyDownOrReleased(Keys key) => IsKeyDown(key) || IsKeyReleased(key);
        public bool IsKeyUp(Keys key) => _currentKeyboardState.IsKeyUp(key);
        public void Dispose() => _wpfKeyboard.Dispose();
    }
}
