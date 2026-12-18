using GameWorld.Core.SceneNodes;

namespace Editors.KitbasherEditor.Events
{
    // Something a save writes was changed directly, not by a command Undo can take back, so the undo stack doesn't
    // report it. Besides the side panels, it is sent by the menu items that change the model that way, such as
    // sorting the meshes and deleting LODs.
    public record KitbashPanelEditedEvent(ISceneNode Node);
}
