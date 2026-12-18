namespace Shared.Core.Editors
{
    /// <summary>An editor that can start a new file. AE lists its kind of file under File > New File, named by the language
    /// key MenuBar.File.NewFile.&lt;id&gt;, and starts one through <see cref="EditorNewFileService"/>.</summary>
    public interface INewFileEditor : IEditor
    {
        /// <summary>Starts a new file as the editor's own New does, asking the user what it has to and showing its own
        /// errors. File > New File calls it in a tab it has just opened. True when there is a new file, false when the user
        /// cancelled.</summary>
        bool NewFile();
    }
}
