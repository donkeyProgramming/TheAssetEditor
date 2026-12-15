namespace Shared.Core.ToolCreation
{
    public static class EditorManagerExtensions
    {
        /// <summary>The selected tab's editor, or null when there is none.</summary>
        public static IEditorInterface? GetSelectedEditor(this IEditorManager editorManager)
        {
            var editors = editorManager.GetAllEditors();
            var index = editorManager.GetCurrentEditor();
            return index >= 0 && index < editors.Count ? editors[index] : null;
        }
    }
}
