using System.Windows.Controls;
using System.Windows.Media;
using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles.Models;

namespace Shared.Ui.BaseDialogs.PackFileTree
{
    /// <summary>Gives the tooltip a file shows in the pack tree. Register it in a plugin's ConfigureServices
    /// (<c>services.AddTransient&lt;IPackFileTooltipProvider, MyTooltips&gt;()</c>); the tree asks each provider in
    /// registration order and shows the first content it gets.</summary>
    /// <remarks>Nothing is asked while the tree is built: only when the mouse rests on a file, each time it does.
    /// Called on the UI thread, so keep it quick, for example by reading only the start of a big file.</remarks>
    public interface IPackFileTooltipProvider
    {
        /// <summary>Whether this provider describes the file at this path, such as by its extension. Called before
        /// the file is looked up, so it should be cheap.</summary>
        /// <param name="fullPath">The path in its pack, with backslashes, such as <c>hello\greeting.hello</c>.</param>
        bool CanDescribe(string fullPath);

        /// <summary>The tooltip: a string, an <see cref="ImageSource"/> (shown at most 256 pixels square), any other
        /// WPF content, or null for none.</summary>
        object? GetTooltip(PackFile file, string fullPath);
    }

    /// <summary>Asks the registered <see cref="IPackFileTooltipProvider"/>s for a file's tooltip. A provider that
    /// throws is logged and skipped.</summary>
    public sealed class PackFileTooltipService(IEnumerable<IPackFileTooltipProvider> providers)
    {
        private readonly ILogger _logger = Logging.Create<PackFileTooltipService>();
        private readonly IReadOnlyList<IPackFileTooltipProvider> _providers = [.. providers];

        public bool IsEmpty => _providers.Count == 0;

        /// <summary>The first content a provider gives, or null.</summary>
        /// <param name="findFile">Looks the file up; called only once a provider wants it.</param>
        public object? GetTooltip(string fullPath, Func<PackFile?> findFile)
        {
            PackFile? file = null;
            var looked = false;
            foreach (var provider in _providers)
            {
                try
                {
                    if (provider.CanDescribe(fullPath) == false)
                        continue;

                    if (looked == false)
                    {
                        file = findFile();
                        looked = true;
                    }
                    if (file == null)
                        return null;

                    var content = provider.GetTooltip(file, fullPath);
                    if (content is ImageSource image)
                        return new Image { Source = image, MaxWidth = 256, MaxHeight = 256, Stretch = Stretch.Uniform };
                    if (content is string text && string.IsNullOrWhiteSpace(text))
                        continue;
                    if (content != null)
                        return content;
                }
                catch (Exception e)
                {
                    _logger.Here().Error($"Tooltip provider {provider.GetType().FullName} failed for '{fullPath}': {e.Message}");
                }
            }
            return null;
        }
    }
}
