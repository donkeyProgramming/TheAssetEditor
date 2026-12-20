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

namespace AssetEditor
{
    internal class DependencyInjectionContainer : DependencyContainer
    {
        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddScoped<MainWindow>();
            serviceCollection.AddScoped<MainViewModel>();

            serviceCollection.AddTransient<CreateNewProjectCommand>();
            serviceCollection.AddTransient<OpenPackForEditingCommand>();
            serviceCollection.AddTransient<CreateNewPackCommand>();
            serviceCollection.AddTransient<OpenGamePackCommand>();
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

            serviceCollection.AddScoped<IExceptionInformationProvider, CurrentEditorExceptionInfoProvider>();
            serviceCollection.AddScoped<IExceptionInformationProvider, PluginExceptionInfoProvider>();


            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }
    }
}
