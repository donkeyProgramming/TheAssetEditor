using Shared.Core.Plugins;

namespace AssetEditor.Services
{
    /// <summary>The startup notice for plugins that failed to load. Without it they are only marked Failed under
    /// Settings > Plugins.</summary>
    public static class PluginFailureNotice
    {
        /// <summary>A line per plugin that failed to load, with the first line of why, or null if none did.</summary>
        public static string? FailedPluginLines(PluginCatalog catalog)
        {
            var lines = catalog.Plugins
                .Where(x => x.Status == PluginStatus.Failed)
                .Select(x => string.IsNullOrWhiteSpace(x.Message) ? $"{x.Name} {x.Version}" : $"{x.Name} {x.Version}: {FirstLine(x.Message)}")
                .ToList();
            return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
        }

        static string FirstLine(string text) => text.Split('\n', 2)[0].TrimEnd('\r');
    }
}
