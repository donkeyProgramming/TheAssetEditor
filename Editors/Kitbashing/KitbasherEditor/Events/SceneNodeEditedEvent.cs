using GameWorld.Core.SceneNodes;

namespace Editors.KitbasherEditor.Events
{
    // Something a save writes was changed other than by a command Undo can take back, so the undo stack doesn't report it
    public record SceneNodeEditedEvent(ISceneNode Node);
}
