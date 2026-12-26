using AssetEditor.Hosting.Plugins;
using AssetEditor.Services;
using AssetEditor.UiCommands;
using AssetEditor.ViewModels;
using AssetEditor.Views;
using AssetEditor.Views.About;
using AssetEditor.Views.Settings;
using AssetEditor.Views.Updater;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.ErrorHandling.Exceptions;
using Shared.Core.Plugins;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;

namespace AssetEditor
{
    internal class DependencyInjectionContainer : DependencyContainer
    {
        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddScoped<MainWindow>();
            serviceCollection.AddScoped<MainViewModel>();

            serviceCollection.AddTransient<CreateNewProjectCommand>();
            serviceCollection.AddTransient<SetPackAsEditableCommand>();
            serviceCollection.AddTransient<SetPackAsReadOnlyCommand>();
            serviceCollection.AddTransient<CreateProjectFromPackCommand>();
            serviceCollection.AddTransient<OpenPackForEditingCommand>();
            serviceCollection.AddTransient<CreateNewPackCommand>();
            serviceCollection.AddTransient<OpenGamePackCommand>();
            serviceCollection.AddTransient<OpenPackCommand>();
            serviceCollection.AddTransient<ImportPackAsAsProjectCommand>();
            serviceCollection.AddTransient<ImportReferencePackCommand>();
            serviceCollection.AddTransient<OpenProjectCommand>();
            serviceCollection.AddTransient<OpenSettingsDialogCommand>();
            serviceCollection.AddTransient<OpenAboutWindowCommand>();
            serviceCollection.AddTransient<OpenUpdaterWindowCommand>();
            serviceCollection.AddTransient<OpenWebpageCommand>();
            serviceCollection.AddTransient<PrintScopesCommand>();
            serviceCollection.AddTransient<PrintTrackedGraphicsResourcesCommand>();

            // The app replaces the installer with the one that made the last session's changes
            serviceCollection.AddSingleton(_ => PluginInstaller.CreateDefault());
            serviceCollection.AddSingleton(x => PluginListService.CreateDefault(x.GetRequiredService<PluginInstaller>()));

            serviceCollection.AddTransient<SettingsWindow>();
            serviceCollection.AddTransient<SettingsViewModel>();
            serviceCollection.AddTransient<UpdaterWindow>();
            serviceCollection.AddTransient<UpdaterViewModel>();
            serviceCollection.AddTransient<AboutWindow>();
            serviceCollection.AddTransient<AboutViewModel>();
            serviceCollection.AddScoped<MenuBarViewModel>();

            // Nothing asks for these three; running them at startup is what creates them
            serviceCollection.AddSingleton<RecentFilesTracker>();
            serviceCollection.AddSingleton(new StartupTaskRegistration(typeof(RecentFilesTracker)));
            serviceCollection.AddScoped<PackChangedOnDiskChecker>();
            serviceCollection.AddSingleton(new StartupTaskRegistration(typeof(PackChangedOnDiskChecker)));
            serviceCollection.AddTransient<PackEditingFolderCleaner>();
            serviceCollection.AddSingleton(new StartupTaskRegistration(typeof(PackEditingFolderCleaner)));

            serviceCollection.AddSingleton<TouchedFilesRecorder>();
            serviceCollection.AddSingleton<IPackFileContextMenuRegistration, PackFileContextMenuRegistration>();

            serviceCollection.AddScoped<IExceptionInformationProvider, CurrentEditorExceptionInfoProvider>();
            serviceCollection.AddScoped<IExceptionInformationProvider, PluginExceptionInfoProvider>();


            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }
    }

    public class PackFileContextMenuRegistration : IPackFileContextMenuRegistration
    {
        public void Register(PackFileContextMenuRegistry registry)
        {
            registry.RegisterPackFileContextMenuItem<SetPackAsEditableCommand>(ContextMenuType.MainApplication, path: "", priority: 15, ContextMenuCluster.PackFileOperation);
            registry.RegisterPackFileContextMenuItem<SetPackAsReadOnlyCommand>(ContextMenuType.MainApplication, path: "", priority: 15, ContextMenuCluster.PackFileOperation);
            registry.RegisterPackFileContextMenuItem<CreateProjectFromPackCommand>(ContextMenuType.MainApplication, path: "", priority: 16, ContextMenuCluster.PackFileOperation);
        }
    }
}
