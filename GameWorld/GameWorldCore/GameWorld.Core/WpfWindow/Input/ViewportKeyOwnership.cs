using Microsoft.Xna.Framework.Input;

namespace GameWorld.Core.WpfWindow.Input
{
    internal sealed class ViewportKeyOwnership
    {
        private readonly HashSet<Keys> _consumed = [];

        internal bool Forget(Keys key) => _consumed.Remove(key);

        internal bool Route(Keys key, bool pressed, bool repeat, Func<bool> offer)
        {
            if (key == Keys.None)
                return false;

            if (!pressed)
            {
                if (!_consumed.Remove(key))
                    return false;
                offer();
                return true;
            }

            if (repeat)
                return _consumed.Contains(key);

            // The last release may have occurred outside this viewport after focus left it.
            _consumed.Remove(key);
            if (!offer())
                return false;
            _consumed.Add(key);
            return true;
        }
    }
}
