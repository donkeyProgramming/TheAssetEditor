namespace Shared.Core.PackFiles.ErrorHandling
{
    /// <summary>The project was saved by a later AssetEditor, in a format this one doesn't know. Nothing was changed.</summary>
    public class NewerProjectFileException(string path) : Exception($"'{path}' was saved by a newer version of AssetEditor")
    {
        public string Path { get; } = path;
    }
}
