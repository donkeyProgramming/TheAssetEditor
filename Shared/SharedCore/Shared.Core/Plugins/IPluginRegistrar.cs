using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Settings;
using Shared.Core.Events;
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

        /// <summary>Adds an item to the menu bar that creates <typeparamref name="TCommand"/> and runs it, and registers
        /// the command as transient unless it's already registered.</summary>
        /// <param name="menu">One of <see cref="MainMenu"/>'s constants, or a new menu's name.</param>
        /// <param name="languageKey">The item's text.</param>
        /// <param name="execute">What to call on the command. By default, <see cref="IAeCommand.Execute"/>.</param>
        /// <param name="group">Items keep their registration order, with a rule between groups.</param>
        /// <param name="shortcut">A key that runs the item from anywhere in the main window, such as "Ctrl+Shift+H" or
        /// "F6", unless the focused control uses that key itself. Text WPF can't bind (a letter needs Ctrl or Alt) fails
        /// the plugin's registration. If core or an earlier item already has the key, the item keeps working without
        /// it, and Settings &gt; Plugins says so.</param>
        void AddMenuItem<TCommand>(string menu, string languageKey, Action<TCommand>? execute = null, string group = "", string? shortcut = null) where TCommand : class, IAeCommand;
    }

    public sealed class PluginRegistrar(IServiceCollection services, string pluginId) : IPluginRegistrar
    {
        private readonly List<EditorInfo> _editors = [];
        private readonly List<MainMenuItemRegistration> _menuItems = [];
        private Type? _settingsType;

        public IReadOnlyList<EditorInfo> Editors => _editors;
        public IReadOnlyList<MainMenuItemRegistration> MenuItems => _menuItems;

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

        public void AddMenuItem<TCommand>(string menu, string languageKey, Action<TCommand>? execute = null, string group = "", string? shortcut = null) where TCommand : class, IAeCommand
        {
            if (string.IsNullOrWhiteSpace(menu))
                throw new ArgumentException($"{typeof(TCommand).Name} was added to the menu bar without a menu", nameof(menu));
            if (string.IsNullOrWhiteSpace(languageKey))
                throw new ArgumentException($"{typeof(TCommand).Name} was added to the menu bar without a language key", nameof(languageKey));
            var gesture = string.IsNullOrWhiteSpace(shortcut) ? null : MainMenuShortcuts.Parse(shortcut);

            if (services.Any(x => x.ServiceType == typeof(TCommand) && !x.IsKeyedService) == false)
                services.AddTransient<TCommand>();

            var run = execute ?? (x => x.Execute());
            var item = new MainMenuItemRegistration
            {
                Menu = menu,
                Group = group ?? string.Empty,
                LanguageKey = languageKey,
                CommandType = typeof(TCommand),
                Execute = factory => run(factory.Create<TCommand>()),
                Shortcut = gesture,
            };
            services.AddSingleton(item);
            _menuItems.Add(item);
        }
    }
}
