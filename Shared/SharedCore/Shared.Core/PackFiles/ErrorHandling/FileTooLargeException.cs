namespace Shared.Core.PackFiles.ErrorHandling
{
    public class FileTooLargeException(string filePath, long fileSize, long maxFileSize)
        : IOException($"'{filePath}' is too large for AssetEditor to open: it is {fileSize:N0} bytes and the limit is {maxFileSize:N0}.")
    {
        public string FilePath { get; } = filePath;
        public long FileSize { get; } = fileSize;
    }
}
