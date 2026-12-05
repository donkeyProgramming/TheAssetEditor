namespace Shared.Core.Plugins
{
    /// <summary>Marks an assembly as a plugin and names its <see cref="AssetEditorPlugin"/> class, which needs a
    /// public parameterless constructor.</summary>
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class AssetEditorPluginAttribute(Type pluginType) : Attribute
    {
        public Type PluginType { get; } = pluginType;
    }
}
