namespace Shared.Core.Editors
{
    /// <summary>A file editor whose selected tab, while it has nothing in it, takes the next file of its kind that is opened,
    /// instead of that file getting a new tab.</summary>
    public interface IReusableFileEditor : IFileEditor
    {
        /// <summary>True when loading a file would replace nothing: none is open and there is nothing to save.</summary>
        bool IsEmpty { get; }
    }
}
