namespace Shared.Core.Editors
{
    /// <summary>An editor that can have unsaved changes and save them. AE asks before closing or reloading it while it has
    /// any, and saves it through <see cref="EditorSaveService"/> from the File menu and the tab's context menu.</summary>
    public interface ISaveEditor : IEditor
    {
        bool HasUnsavedChanges { get; }

        /// <summary>Saves as the editor's own Save does, asking the user what it has to and showing its own errors. True
        /// when it saved, false when the user cancelled or the save failed.</summary>
        bool Save();
    }
}
