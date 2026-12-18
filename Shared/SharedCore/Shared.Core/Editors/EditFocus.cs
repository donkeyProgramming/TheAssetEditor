namespace Shared.Core.Editors
{
    public enum EditArea
    {
        Editor,
        FileExplorer,
        PluginPanel
    }

    public class EditFocus(IEditorManager editorManager)
    {
        public EditArea? Area { get; set; } = EditArea.Editor;

        public IEditor? FocusedEditor
        {
            get
            {
                if (Area != EditArea.Editor)
                    return null;

                return editorManager.GetCurrentEditor();
            }
        }
    }
}
