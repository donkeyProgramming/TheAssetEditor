using Microsoft.Extensions.DependencyInjection;
using Shared.Core.ToolCreation;

namespace Shared.Core.Plugins
{
    public interface IPluginRegistrar
    {
        /// <summary>Adds an editor, and registers <typeparamref name="TViewModel"/> as scoped unless it's already
        /// registered, by this plugin or one registered before it.</summary>
        /// <param name="displayName">The English name. MenuBar.Tools.&lt;id&gt; translates it.</param>
        EditorInfoBuilder AddEditor<TViewModel, TView>(EditorId id, string displayName) where TViewModel : class, IEditorInterface;
    }

    public sealed class PluginRegistrar(IServiceCollection services) : IPluginRegistrar
    {
        private readonly List<EditorInfo> _editors = [];

        public IReadOnlyList<EditorInfo> Editors => _editors;

        public EditorInfoBuilder AddEditor<TViewModel, TView>(EditorId id, string displayName) where TViewModel : class, IEditorInterface
        {
            if (services.Any(x => x.ServiceType == typeof(TViewModel) && !x.IsKeyedService) == false)
                services.AddScoped<TViewModel>();

            var editor = new EditorInfo(id, displayName, typeof(TView), typeof(TViewModel));
            _editors.Add(editor);
            return new EditorInfoBuilder(editor, services);
        }
    }
}
