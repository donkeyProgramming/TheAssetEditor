using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using AssetEditor.Hosting;
using AssetEditor.Hosting.Plugins;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Rendering;
using GameWorld.Core.WpfWindow;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Core.ToolCreation;
using Shared.Ui.BaseDialogs.StandardDialog;
using Shared.Ui.Common;
using Test.TestingUtility.TestUtility;

namespace Test.TestingUtility.Shared
{
    // Dispose it when the test is done: that disposes the service provider, and with it the singletons the run created
    public class AssetEditorTestRunner : IDisposable
    {
        private IServiceProvider _serviceProvider;

        public IServiceProvider ServiceProvider => _serviceProvider;
        public IPackFileService PackFileService { get; private set; }
        public IUiCommandFactory CommandFactory { get; private set; }
        public IScopeRepository ScopeRepository { get; private set; }
        public Mock<IStandardDialogs> Dialogs { get; private set; }
        public Mock<IPackFileDialogs> PackFileDialogs { get; private set; }
        public TestKeyboard Keyboard { get; private set; }
        /// <summary>Runs long work inline instead of behind the progress window, and records each run.</summary>
        public TestLongRunningTaskRunner TaskRunner { get; } = new();


        /// <summary>Boots core, <paramref name="plugins"/> and the plugins their assemblies reference, such as
        /// Editors.Shared.Core's, so an editor's tests also show it doesn't need the other editors. The exe's own windows
        /// and commands aren't registered; Test.E2EVerification's AppTestRunner boots those too.</summary>
        public AssetEditorTestRunner(IEnumerable<AssetEditorPlugin> plugins, Game game = Game.Warhammer3,
            bool forceValidateServiceScopes = true, Action<IServiceCollection>? configureServices = null)
        {
            Boot(null, WithDependencies(plugins), game, forceValidateServiceScopes, configureServices: configureServices);
        }

        /// <summary>Boots core and all of <paramref name="host"/>, and the plugins in <paramref name="pluginSearchPaths"/>'
        /// folders.</summary>
        protected AssetEditorTestRunner(HostSetup host, IReadOnlyList<string>? pluginSearchPaths, Game game, bool forceValidateServiceScopes)
        {
            Boot(host, null, game, forceValidateServiceScopes, pluginSearchPaths);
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

                var toAdd = given ?? PluginActivator.CreatePlugin(assembly);
                if (toAdd != null)
                    ordered.Add(toAdd);
            }
        }

        [MemberNotNull(nameof(_serviceProvider), nameof(PackFileService), nameof(CommandFactory), nameof(ScopeRepository), nameof(Keyboard))]
        void Boot(HostSetup? host, IReadOnlyList<AssetEditorPlugin>? plugins, Game game, bool forceValidateServiceScopes,
            IReadOnlyList<string>? pluginSearchPaths = null, Action<IServiceCollection>? configureServices = null)
        {
            var config = new DependencyInjectionConfig(host, false, plugins, pluginSearchPaths);
            _serviceProvider = config.Build(forceValidateServiceScopes, services =>
            {
                MockServices(services);
                configureServices?.Invoke(services);
            });

            // The app carries on without a plugin that fails to register; a test shouldn't
            var failed = config.Catalog.Plugins.Where(x => x.Status == PluginStatus.Failed).ToList();
            if (failed.Count != 0)
                throw new InvalidOperationException("Plugins failed to register: " + string.Join("; ", failed.Select(x => $"{x.Id}: {x.Message}")));

            var settings = ServiceProvider.GetRequiredService<ApplicationSettingsService>();
            settings.CurrentSettings.CurrentGame = game;

            var wpfGame = ServiceProvider.GetRequiredService<IWpfGame>();
            var resourceLibrary = ServiceProvider.GetRequiredService<ResourceLibrary>();
            resourceLibrary.Initialize(wpfGame.GraphicsDevice, wpfGame.Content);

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
            AddContainer(container);

            if (createOutputPackFile)
                return PackFileService.CreateNewPackFileContainer("TestOutput", PackFileCAType.MOD, true);
            return null;
        }

        public IPackFileContainer? CreateCaContainer()
        {
            var game = ServiceProvider.GetRequiredService<ApplicationSettingsService>().GameInformation.Game;
            var caConainter = PackFileContainer.CreateCaPackFile("CA", game, @"c:\files\game\ca.pack");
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

            AddContainer(container);
            return container;
        }

        // The service refuses a pack with a message box, which is a mock here, so say it some other way
        void AddContainer(IPackFileContainer container)
        {
            if (PackFileService.AddContainer(container) == null)
                throw new InvalidOperationException($"The pack file service didn't accept {container.Name}. Is there a game pack loaded?");
        }

        public IPackFileContainer CreateOutputPack()
        {
            return PackFileService.CreateNewPackFileContainer("TestOutput", PackFileCAType.MOD, true);
        }


        public IPackFileContainer CreateEmptyPackFile(string packFileName, bool setAsEditable)
        {
            return PackFileService.CreateNewPackFileContainer(packFileName, PackFileCAType.MOD, setAsEditable);
        }

        public void Dispose()
        {
            (_serviceProvider as IDisposable)?.Dispose();
            GC.SuppressFinalize(this);
        }

        void MockServices(IServiceCollection services)
        {
            Replace<IWpfGame>(services, _ => new WpfGameMock());
            Replace<IKeyboardComponent>(services, _ => new Mock<IKeyboardComponent>().Object);
            Replace<IMouseComponent>(services, _ => new Mock<IMouseComponent>().Object);
            Replace<IWindowsKeyboard>(services, _ => new TestKeyboard());
            Replace<ISystemFolderContainerFactory>(services, provider => new FolderSnapshotContainerFactory(provider.GetRequiredService<ApplicationSettingsService>()));

            Dialogs = new Mock<IStandardDialogs>();
            PackFileDialogs = new Mock<IPackFileDialogs>();
            Replace<IStandardDialogs>(services, _ => Dialogs.Object);
            Replace<IPackFileDialogs>(services, _ => PackFileDialogs.Object);
            Replace<IMessageDialogs>(services, _ => Dialogs.Object);
            Replace<ILongRunningTaskRunner>(services, _ => TaskRunner);
        }

        // Takes every registration of T out, so nothing resolves the real one, and adds the test's in its place with
        // the same lifetime
        static void Replace<T>(IServiceCollection services, Func<IServiceProvider, object> create)
        {
            var registered = services.Where(x => x.ServiceType == typeof(T)).ToList();
            if (registered.Count == 0)
                throw new InvalidOperationException($"{typeof(T).Name} isn't registered, so there is nothing to replace");

            services.RemoveAll<T>();
            services.Add(new ServiceDescriptor(typeof(T), create, registered[0].Lifetime));
        }
    }
}
