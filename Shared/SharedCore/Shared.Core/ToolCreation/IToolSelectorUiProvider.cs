namespace Shared.Core.ToolCreation
{
    public interface IToolSelectorUiProvider
    {
        /// <summary>Asks which of the editors to open a file with; null opens none.</summary>
        public EditorInfo? CreateAndShow(IReadOnlyList<EditorInfo> editors);
    }
}
