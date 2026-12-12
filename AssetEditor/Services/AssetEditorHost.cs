using AssetEditor.Hosting;

namespace AssetEditor.Services
{
    /// <summary>What AssetEditor.exe adds to <see cref="DependencyInjectionConfig"/>.</summary>
    public static class AssetEditorHost
    {
        /// <summary>The running AssetEditor's version, such as 0.79.0, which folder plugins record as the version they
        /// were built against.</summary>
        public static string Version { get; } = typeof(AssetEditorHost).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

        public static HostSetup CreateSetup() => new(new DependencyInjectionContainer(), Version, BuiltInPlugins.AssemblyNames, BuiltInPlugins.PluginAssemblyNames);
    }
}
