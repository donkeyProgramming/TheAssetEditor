using CommunityToolkit.Mvvm.ComponentModel;
using Editors.KitbasherEditor.Events;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material
{
    public abstract class MaterialCapabilityViewModel(IEventHub eventHub, Rmv2MeshNode meshNode) : ObservableObject
    {
        // For the settings a save writes, not the ones that only change the preview
        protected void Edit(Action change)
        {
            change();
            eventHub.Publish(new KitbashPanelEditedEvent(meshNode));
        }
    }
}
