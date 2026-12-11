namespace Shared.Core.Plugins
{
    /// <summary>An icon the pack tree shows for files whose name ends with <paramref name="Extension"/>. Added with
    /// <see cref="IPluginRegistrar.AddFileIcon"/>.</summary>
    /// <param name="Extension">Lower case, starting with a dot. May have several parts, such as ".anm.meta.xml".</param>
    /// <param name="Icon">An absolute URI WPF can load an image from, such as
    /// <c>pack://application:,,,/MyPlugin;component/Icons/my.png</c>. A string, because a pack:// <see cref="Uri"/>
    /// can only be made once WPF has registered the scheme.</param>
    public sealed record FileIconRegistration(string PluginId, string Extension, string Icon);

    /// <summary>A kind of file the pack tree's Create menu can make. Added with
    /// <see cref="IPluginRegistrar.AddNewFileTemplate"/>.</summary>
    /// <param name="LanguageKey">The menu item's text.</param>
    /// <param name="Extension">Lower case, starting with a dot. Added to the name the user types when it's missing.</param>
    /// <param name="DefaultName">The name the dialog suggests, without the extension.</param>
    /// <param name="CreateContent">The new file's bytes. Called once for each file made.</param>
    public sealed record NewFileTemplate(string PluginId, string LanguageKey, string Extension, string DefaultName, Func<byte[]> CreateContent);

    internal static class FileExtensionRules
    {
        public static string Normalise(string extension, string paramName)
        {
            if (string.IsNullOrWhiteSpace(extension))
                throw new ArgumentException("The extension is empty", paramName);
            var normalised = extension.Trim().ToLowerInvariant();
            if (normalised.StartsWith('.') == false || normalised.Length < 2)
                throw new ArgumentException($"The extension '{extension}' must start with a dot, as \".hello\" does", paramName);
            return normalised;
        }
    }
}
