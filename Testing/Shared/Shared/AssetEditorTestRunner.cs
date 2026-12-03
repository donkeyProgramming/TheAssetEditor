using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using AssetEditor.Services;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Services;
using GameWorld.Core.WpfWindow;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Core.ToolCreation;
using Shared.Ui.BaseDialogs.StandardDialog;
using Shared.Ui.Common.MenuSystem;
using Test.TestingUtility.TestUtility;

namespace Test.TestingUtility.Shared
{
    public class AssetEditorTestRunner
    {
        private IServiceProvider _serviceProvider;

        public IServiceProvider ServiceProvider => _serviceProvider;
        public IPackFileService PackFileService { get; private set; }
        public IUiCommandFactory CommandFactory { get; private set; }
        public IScopeRepository ScopeRepository { get; private set; }
        public Mock<IStandardDialogs> Dialogs { get; private set; }
        public TestKeyboard Keyboard { get; private set; }


        /// <summary>Boots core and every built-in plugin, as the app does.</summary>
        public AssetEditorTestRunner(GameTypeEnum gameEnum = GameTypeEnum.Warhammer3, bool forceValidateServiceScopes = false)
        {
            Boot(null, gameEnum, forceValidateServiceScopes);
        }

        /// <summary>Boots core, <paramref name="plugins"/> and the plugins their assemblies reference, such as
        /// Editors.Shared.Core's, so an editor's tests also show it doesn't need the other editors.</summary>
        public AssetEditorTestRunner(IEnumerable<AssetEditorPlugin> plugins, GameTypeEnum gameEnum = GameTypeEnum.Warhammer3, bool forceValidateServiceScopes = false)
        {
            Boot(WithDependencies(plugins), gameEnum, forceValidateServiceScopes);
        }

        /// <summary>Boots core, every built-in plugin, and the plugins in <paramref name="pluginSearchPaths"/>' folders,
        /// as the app does with %USERPROFILE%\AssetEditor\Plugins. Other constructors load no plugin from a folder.</summary>
        public static AssetEditorTestRunner WithFolderPlugins(IReadOnlyList<string> pluginSearchPaths, GameTypeEnum gameEnum = GameTypeEnum.Warhammer3)
            => new(pluginSearchPaths, gameEnum);

        AssetEditorTestRunner(IReadOnlyList<string> pluginSearchPaths, GameTypeEnum gameEnum)
        {
            Boot(null, gameEnum, false, pluginSearchPaths);
        }

        /// <summary><paramref name="plugins"/> in order, each after the plugins its assembly references, directly
        /// or through a library that references Shared.Core.</summary>
        public static IReadOnlyList<AssetEditorPlugin> WithDependencies(IEnumerable<AssetEditorPlugin> plugins)
        {
            var ordered = new List<AssetEditorPlugin>();
            var visited = new HashSet<string>();

            foreach (var plugin in plugins)
                Visit(plugin.GetType().Assembly, plugin);
            return ordered;

            void Visit(Assembly assembly, AssetEditorPlugin? given)
            {
                if (visited.Add(assembly.GetName().Name!) == false)
                    return;

                foreach (var reference in assembly.GetReferencedAssemblies())
                {
                    if (visited.Contains(reference.Name!))
                        continue;
                    var referenced = Assembly.Load(reference);
                    if (referenced.GetReferencedAssemblies().Any(x => x.Name == "Shared.Core"))
                        Visit(referenced, null);
                }

                var toAdd = given ?? BuiltInPlugins.CreatePlugin(assembly);
                if (toAdd != null)
                    ordered.Add(toAdd);
            }
        }

        [MemberNotNull(nameof(_serviceProvider), nameof(PackFileService), nameof(CommandFactory), nameof(ScopeRepository), nameof(Keyboard))]
        void Boot(IReadOnlyList<AssetEditorPlugin>? plugins, GameTypeEnum gameEnum, bool forceValidateServiceScopes, IReadOnlyList<string>? pluginSearchPaths = null)
        {
            var config = new DependencyInjectionConfig(false, plugins, pluginSearchPaths);
            _serviceProvider = config.Build(forceValidateServiceScopes, MockServices);

            // The app carries on without a plugin that fails to register; a test shouldn't
            var failed = config.Catalog.Plugins.Where(x => x.Status == PluginStatus.Failed).ToList();
            if (failed.Count != 0)
                throw new InvalidOperationException("Plugins failed to register: " + string.Join("; ", failed.Select(x => $"{x.Id}: {x.Message}")));

            var settings = ServiceProvider.GetRequiredService<ApplicationSettingsService>();
            settings.CurrentSettings.CurrentGame = gameEnum;

            var game = ServiceProvider.GetRequiredService<IWpfGame>();
            var resourceLibrary = ServiceProvider.GetRequiredService<ResourceLibrary>();
            resourceLibrary.Initialize(game.GraphicsDevice, game.Content);

            PackFileService = ServiceProvider.GetRequiredService<IPackFileService>();
            CommandFactory = ServiceProvider.GetRequiredService<IUiCommandFactory>();
            ScopeRepository = ServiceProvider.GetRequiredService<IScopeRepository>();
            Keyboard = (TestKeyboard)ServiceProvider.GetRequiredService<IWindowsKeyboard>();
        }

        // loadAsGamePack: the pack stands in for the game's own packs, as when AE loads the game's data
        public IPackFileContainer? LoadPackFile(string path, bool createOutputPackFile = true, bool loadAsGamePack = false)
        {
            var loader = ServiceProvider.GetRequiredService<IPackFileContainerLoader>();
            var container = loader.CreateFromPackFile(PackFileContainerType.Normal, path, false);
            container.IsCaPackFile = loadAsGamePack;
            PackFileService.AddContainer(container);

            if (createOutputPackFile)
                return PackFileService.CreateNewPackFileContainer("TestOutput", PackFileVersion.PFH5, PackFileCAType.MOD, true);
            return null;
        }

        public IPackFileContainer? CreateCaContainer()
        {
            var caConainter = PackFileContainer.CreateCaPackFile("CA", @"c:\files\game\ca.pack");
            PackFileService.AddContainer(caConainter, false);
            return caConainter;
        }

        public T GetRequiredServiceInCurrentEditorScope<T>()
        {
            var handle = ScopeRepository.GetEditorHandles().First();
            return ScopeRepository.GetRequiredService<T>(handle);
        }

        public IPackFileContainer LoadFolderPackFile(string path)
        {
            var loader = ServiceProvider.GetRequiredService<IPackFileContainerLoader>();
            var container = loader.CreateFromSystemFolder(path);

            PackFileService.AddContainer(container);
            return container;
        }

        public IPackFileContainer CreateOutputPack()
        {
            return PackFileService.CreateNewPackFileContainer("TestOutput", PackFileVersion.PFH5, PackFileCAType.MOD, true);
        }


        public IPackFileContainer CreateEmptyPackFile(string packFileName, bool setAsEditable)
        {
            return PackFileService.CreateNewPackFileContainer(packFileName, PackFileVersion.PFH5, PackFileCAType.MOD, setAsEditable);
        }

        void MockServices(IServiceCollection services)
        {
            // Find a way to disable the whole rendering loop, we dont want it! 

            var gameDescriptor = new ServiceDescriptor(typeof(IWpfGame), typeof(WpfGame), ServiceLifetime.Scoped);
            services.Remove(gameDescriptor);
            services.AddScoped<IWpfGame, WpfGameMock>();

            var keyboardDescriptor = new ServiceDescriptor(typeof(IKeyboardComponent), typeof(KeyboardComponent), ServiceLifetime.Scoped);
            services.Remove(keyboardDescriptor);
            services.AddScoped(x => new Mock<IKeyboardComponent>().Object);

            var mouseDescriptor = new ServiceDescriptor(typeof(IMouseComponent), typeof(MouseComponent), ServiceLifetime.Scoped);
            services.Remove(mouseDescriptor);
            services.AddScoped(x => new Mock<IMouseComponent>().Object);

            var windowsd = new ServiceDescriptor(typeof(IWindowsKeyboard), typeof(WindowKeyboard), ServiceLifetime.Scoped);
            services.Remove(mouseDescriptor);
            services.AddScoped<IWindowsKeyboard>(x => new TestKeyboard());

            var fileaccess = new ServiceDescriptor(typeof(ISystemFolderContainerFactory), typeof(SystemFolderContainerFactory), ServiceLifetime.Singleton);
            services.Remove(fileaccess);
            services.AddScoped<ISystemFolderContainerFactory>(x => new SimpleSystemFolderContainerFactory());

            Dialogs = new Mock<IStandardDialogs>();
            var dialogDescriptor = new ServiceDescriptor(typeof(IStandardDialogs), typeof(StandardDialogs), ServiceLifetime.Scoped);
            services.Remove(dialogDescriptor);
            services.AddScoped(x => Dialogs.Object);
        }
    }
}
