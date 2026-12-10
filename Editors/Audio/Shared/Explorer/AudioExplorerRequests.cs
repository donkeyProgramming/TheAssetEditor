using Shared.Core.ToolCreation;

namespace Editors.Audio.Shared.Explorer
{
    /// <summary>
    /// How another plugin asks Audio Explorer to show an event, without referencing the Audio Explorer plugin or its
    /// view model. Audio Explorer's editor implements <see cref="IShowsAudioEvent"/>.
    /// </summary>
    public static class AudioExplorerRequests
    {
        /// <summary>Audio Explorer's editor id. Open it with <see cref="IEditorManager.Create"/>; it is only
        /// registered while the Audio Explorer plugin is loaded.</summary>
        public static readonly EditorId AudioExplorerEditor = new("AudioExplorer_Editor");
    }

    /// <summary>An editor that can filter its list to an event name and select the first match.</summary>
    public interface IShowsAudioEvent
    {
        void ShowEvent(string eventName);
    }
}
