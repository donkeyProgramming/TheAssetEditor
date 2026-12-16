namespace Shared.Core.Editors
{
    /// <summary>A saveable editor that can also save to a path the user picks in the active pack or project, and then
    /// works on that file, as Save As does in other programs. AE calls it from the File menu and the tab's context
    /// menu.</summary>
    public interface ISaveAsEditor : ISaveEditor
    {
        /// <summary>False when there is nothing to save, as in a tab opened from the Editors menu with no file. AE greys Save
        /// As out then.</summary>
        bool CanSaveAs { get; }

        /// <summary>Saves as the editor's own Save As does, asking where and showing its own errors. True when it saved,
        /// false when the user cancelled or the save failed.</summary>
        bool SaveAs();
    }
}
