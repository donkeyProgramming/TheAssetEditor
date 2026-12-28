using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Misc;
using Shared.Core.Services;
using Editors.KitbasherEditor.UvEditor.Presentation;
using Editors.KitbasherEditor.UvEditor.Topology;

namespace Editors.KitbasherEditor.UvEditor
{
    public static class UvEditorServiceRegistration
    {
        /// <summary>Registers the UV editor with the Kitbash host. The host still adds <see cref="OpenUvEditorCommand"/> to its menu.</summary>
        public static IServiceCollection AddUvEditor(this IServiceCollection services)
        {
            // The assembly embeds its own Language_<code>.json. LocalizationManager merges it with the host's strings
            services.AddSingleton(new LanguageResources("kitbash.uveditor", typeof(UvEditorServiceRegistration).Assembly));

            services.AddScoped<OpenUvEditorCommand>();

            // Lives as long as the Kitbash editor, so the UV topology of a mesh survives closing and reopening the UV editor
            services.AddScoped<UvTopologyMemory>();
            services.AddTransient<UvEditorViewModel>();
            services.AddTransient<UvEditorWindow>();
            services.AddScoped<Func<UvEditorWindow>>(x => () => x.GetRequiredService<UvEditorWindow>());
            services.AddScoped<IAbstractFormFactory<UvEditorWindow>, AbstractFormFactory<UvEditorWindow>>();
            return services;
        }
    }
}
