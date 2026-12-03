using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Settings;
using Shared.Core.ToolCreation;

namespace Shared.Core.Plugins
{
    public interface IPluginRegistrar
    {
        /// <summary>Adds an editor, and registers <typeparamref name="TViewModel"/> as scoped unless it's already
        /// registered, by this plugin or one registered before it.</summary>
        /// <param name="displayName">The English name. MenuBar.Tools.&lt;id&gt; translates it.</param>
        EditorInfoBuilder AddEditor<TViewModel, TView>(EditorId id, string displayName) where TViewModel : class, IEditorInterface;

        /// <summary>Gives the plugin its own section of ApplicationSettings.json, keyed by its id. Inject
        /// <typeparamref name="TSettings"/> to read and change it, and save with
        /// <see cref="ApplicationSettingsService.Save"/>. Implement <see cref="IMigratesRetiredSettings"/> to take
        /// over fields core settings used to have. One settings type per plugin.</summary>
        void AddSettings<TSettings>() where TSettings : class, new();

        /// <summary>Runs <typeparamref name="TTask"/> once the main window is showing. See <see cref="IStartupTask"/>.</summary>
        void AddStartupTask<TTask>() where TTask : class, IStartupTask;
    }

    public sealed class PluginRegistrar(IServiceCollection services, string pluginId) : IPluginRegistrar
    {
        private readonly List<EditorInfo> _editors = [];
        private Type? _settingsType;

        public IReadOnlyList<EditorInfo> Editors => _editors;

        public EditorInfoBuilder AddEditor<TViewModel, TView>(EditorId id, string displayName) where TViewModel : class, IEditorInterface
        {
            if (services.Any(x => x.ServiceType == typeof(TViewModel) && !x.IsKeyedService) == false)
                services.AddScoped<TViewModel>();

            var editor = new EditorInfo(id, displayName, typeof(TView), typeof(TViewModel));
            _editors.Add(editor);
            return new EditorInfoBuilder(editor, services);
        }

        public void AddSettings<TSettings>() where TSettings : class, new()
        {
            if (_settingsType != null)
                throw new InvalidOperationException($"Plugin '{pluginId}' already added settings ({_settingsType.Name}); a plugin has one settings type");
            _settingsType = typeof(TSettings);

            // Transient, so a resolve after the settings are loaded again gets the new object.
            // ApplicationSettingsService keeps it the same object until then.
            services.AddTransient(sp => sp.GetRequiredService<ApplicationSettingsService>().GetPluginSettings<TSettings>(pluginId));
        }

        public void AddStartupTask<TTask>() where TTask : class, IStartupTask
        {
            services.AddTransient<TTask>();
            services.AddSingleton(new StartupTaskRegistration(typeof(TTask)));
        }
    }
}
