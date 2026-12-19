namespace Shared.Core.PackFiles.ErrorHandling
{
    /// <summary>The path leads outside the project's folder, or Windows would store the file or folder under another name.
    /// Nothing was changed. The message is shown to the user without the rest of an error report.</summary>
    public class InvalidProjectPathException(string path) : Exception($"'{path}' can't be used in the project. It leads outside the project's folder, or has a name that Windows can't use.")
    {
        public string Path { get; } = path;
    }
}
