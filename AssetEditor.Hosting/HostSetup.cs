using Shared.Core.DependencyInjection;

namespace AssetEditor.Hosting
{
    /// <summary>What the program adds to core: AssetEditor.exe's own services and the plugins built with it. Tests that
    /// choose their plugins boot without one.</summary>
    /// <param name="Container">The program's services. Registered after core's and before the plugins'.</param>
    /// <param name="Version">The program's version, such as 0.79.0, which built-in plugins have and folder plugins are
    /// compared against.</param>
    /// <param name="AssemblyNames">The built-in plugins inside the program, in registration order. Assemblies without a
    /// plugin are skipped.</param>
    /// <param name="PluginAssemblyNames">The built-in plugins in the program's Plugins folder, registered after those.</param>
    public sealed record HostSetup(DependencyContainer Container, string Version, IReadOnlyList<string> AssemblyNames, IReadOnlyList<string> PluginAssemblyNames);
}
