using GameWorld.Core.Components.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Shared.Core.ToolCreation;

namespace GameWorld.Core.Components.Navigation
{
    /// <summary>What the navigation built into the view has to know of a plugin's. <see cref="ViewportNavigationHost"/>
    /// implements it.</summary>
    internal interface IExternalNavigation
    {
        bool IsExternalActive { get; }
        bool AllowsNativeKey(Keys key);
        void CancelTransition();

        // Each is false when no plugin's navigation is active, or it failed: then the built-in one does it
        bool TryRequestView(ViewPresetType view);
        bool TryReset();
        bool TryFrameBounds(BoundingBox bounds);
    }

    /// <summary>
    /// Stands between the built-in navigation and <see cref="ViewportNavigationHost"/>, which need each other. Without a
    /// host, as before the view is initialised, the built-in navigation does everything.
    /// Every editor's scope builds this to tell it its owner, also one without a 3D view, so it must not need the view.
    /// </summary>
    public sealed class ViewportNavigationState : IScopeOwnerAware
    {
        internal IExternalNavigation? Host { private get; set; }
        internal Type? OwnerType { get; private set; }

        public void SetScopeOwner(Type ownerType) => OwnerType = ownerType;

        internal bool IsExternalActive => Host?.IsExternalActive == true;
        internal bool AllowsNativeKey(Keys key) => Host?.AllowsNativeKey(key) != false;
        internal void CancelTransition() => Host?.CancelTransition();
        internal bool TryRequestView(ViewPresetType view) => Host?.TryRequestView(view) == true;
        internal bool TryReset() => Host?.TryReset() == true;
        internal bool TryFrameBounds(BoundingBox bounds) => Host?.TryFrameBounds(bounds) == true;
    }
}
