namespace Shared.Core.PackFiles.ErrorHandling
{
    /// <summary>A file or folder can't be renamed or moved to a path that another one has, or a file added where a
    /// project has its project file. Nothing was changed.</summary>
    public class PackPathTakenException(string path) : Exception($"There is already a file or folder '{path}'")
    {
        public string Path { get; } = path;
    }
}
