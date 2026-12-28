using CommunityToolkit.Mvvm.ComponentModel;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using Editors.KitbasherEditor.Interactions;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Core.SceneExplorer
{
    // This object only exists to handle the context menu and passing 
    // the needed attributes the SceneExplorerTreeView
    public partial class SceneExplorerViewModel : ObservableObject
    {
        [ObservableProperty] SceneManager _sceneManager;
        [ObservableProperty] IEventHub _eventHub;
        [ObservableProperty] SelectionManager _selectionManager;
        [ObservableProperty] SceneExplorerContextMenuHandler _contextMenu;

        /// <summary>The tree changes the selection directly, so it is switched off while a tool owns the editor.</summary>
        [ObservableProperty] bool _isTreeEnabled = true;

        public SceneExplorerViewModel(
            SelectionManager selectionManager,
            SceneManager sceneManager,
            IEventHub eventHub,
            SceneExplorerContextMenuHandler contextMenuHandler,
            KitbashToolLock toolLock)
        {
            _sceneManager = sceneManager;
            _eventHub = eventHub;
            _selectionManager = selectionManager;
            _contextMenu = contextMenuHandler;
            toolLock.Changed += () => IsTreeEnabled = !toolLock.IsLocked;
        }
    }
}
