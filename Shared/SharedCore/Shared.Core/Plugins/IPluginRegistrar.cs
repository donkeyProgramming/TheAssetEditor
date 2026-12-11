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
        void AddMenuItem<TCommand>(string menu, string languageKey, Action<TCommand>? execute = null, string group = "") where TCommand : class, IAeCommand;

        /// <summary>Shows <paramref name="icon"/> in the pack tree for files whose name ends with
        /// <paramref name="extension"/>. The longest matching extension wins; for the same extension, the first plugin
        /// to register one.</summary>
        /// <param name="extension">Starts with a dot, and may have several parts (".anm.meta.xml").</param>
        /// <param name="icon">The path of an image built into the plugin's DLL as a Resource, such as
        /// <c>"Icons/my.png"</c>, or an absolute URI such as <c>pack://...</c> or <c>file:///...</c>. A small image (12
        /// pixels shown) works best.</param>
        void AddFileIcon(string extension, string icon);

        /// <summary>Adds an item to the pack tree's Create menu, on folders and packs that can be edited, that makes a
        /// new file of this kind in that folder.</summary>
        /// <param name="languageKey">The menu item's text.</param>
        /// <param name="extension">Starts with a dot. Added to the name the user types when it's missing.</param>
        /// <param name="createContent">The new file's bytes, called once for each file made.</param>
        /// <param name="defaultName">The name the dialog suggests, without the extension.</param>
        void AddNewFileTemplate(string languageKey, string extension, Func<byte[]> createContent, string defaultName = "new");
    }

    /// <param name="assemblyName">The plugin's assembly, which <see cref="AddFileIcon"/> finds a relative icon path in.
    /// The host passes it; a test that adds icons by path passes its own.</param>
    public sealed class PluginRegistrar(IServiceCollection services, string pluginId, string? assemblyName = null) : IPluginRegistrar
    {
        private readonly List<EditorInfo> _editors = [];
        private readonly List<MainMenuItemRegistration> _menuItems = [];
        private readonly List<FileIconRegistration> _fileIcons = [];
        private readonly List<NewFileTemplate> _newFileTemplates = [];
        private Type? _settingsType;

        public IReadOnlyList<EditorInfo> Editors => _editors;
        public IReadOnlyList<MainMenuItemRegistration> MenuItems => _menuItems;
        public IReadOnlyList<FileIconRegistration> FileIcons => _fileIcons;
        public IReadOnlyList<NewFileTemplate> NewFileTemplates => _newFileTemplates;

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

        public void AddMenuItem<TCommand>(string menu, string languageKey, Action<TCommand>? execute = null, string group = "") where TCommand : class, IAeCommand
        {
            if (string.IsNullOrWhiteSpace(menu))
                throw new ArgumentException($"{typeof(TCommand).Name} was added to the menu bar without a menu", nameof(menu));
            if (string.IsNullOrWhiteSpace(languageKey))
                throw new ArgumentException($"{typeof(TCommand).Name} was added to the menu bar without a language key", nameof(languageKey));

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
            };
            services.AddSingleton(item);
            _menuItems.Add(item);
        }

        public void AddFileIcon(string extension, string icon)
        {
            var normalised = FileExtensionRules.Normalise(extension, nameof(extension));
            if (string.IsNullOrWhiteSpace(icon))
                throw new ArgumentException($"The icon for '{normalised}' is empty", nameof(icon));

            var uri = icon.Trim();
            if (uri.Contains("://") == false)
            {
                if (assemblyName == null)
                    throw new ArgumentException($"The icon '{icon}' for '{normalised}' is a path, but the plugin's assembly isn't known; pass an absolute URI", nameof(icon));
                uri = $"pack://application:,,,/{assemblyName};component/{uri.Replace('\\', '/').TrimStart('/')}";
            }

            var registration = new FileIconRegistration(pluginId, normalised, uri);
            services.AddSingleton(registration);
            _fileIcons.Add(registration);
        }

        public void AddNewFileTemplate(string languageKey, string extension, Func<byte[]> createContent, string defaultName = "new")
        {
            ArgumentNullException.ThrowIfNull(createContent);
            if (string.IsNullOrWhiteSpace(languageKey))
                throw new ArgumentException("A new file template needs a language key for its name", nameof(languageKey));
            var normalised = FileExtensionRules.Normalise(extension, nameof(extension));
            if (string.IsNullOrWhiteSpace(defaultName))
                defaultName = "new";

            var template = new NewFileTemplate(pluginId, languageKey, normalised, defaultName.Trim(), createContent);
            services.AddSingleton(template);
            _newFileTemplates.Add(template);
        }
    }
}
