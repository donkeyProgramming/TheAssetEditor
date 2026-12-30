using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Editors;
using Shared.Core.ErrorHandling;
using Shared.Core.ErrorHandling.Exceptions;
using Shared.Core.Events;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.History;
using Shared.Core.PackFiles.Serialization.CacheDatabase;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace Shared.Core
{
    public class DependencyInjectionContainer : DependencyContainer
    {
        public DependencyInjectionContainer()
        {
        }

        public override IReadOnlyList<Type> ExtensionPoints =>
        [
            typeof(IScopeOwnerAware),
            typeof(IDeveloperConfiguration),
            typeof(IExceptionInformationProvider),
            typeof(MainMenuItemRegistration),
            typeof(StartupTaskRegistration),
            typeof(LanguageResources),
            typeof(FileIconRegistration),
            typeof(NewFileTemplate),
            typeof(IFileOpenInterceptor),
        ];

        public override void ConfigureServices(IServiceCollection services)
        {
            services.AddSingleton<ApplicationSettingsService>();
            services.AddSingleton<IEditorDatabase, EditorDatabase>();
            services.AddSingleton<MainMenuRegistry>();
            services.AddSingleton<PanelRegistry>();
            services.AddSingleton<CopyPasteManager>();
            services.AddSingleton<IPackFileService, PackFileService>();
            services.AddSingleton<FileExplorerHistory>();
            services.AddScoped<IFileSaveService, FileSaveService>();
            services.AddScoped<PackSaveService>();
            services.AddScoped<EditorNewFileService>();
            services.AddScoped<EditorOpenFileService>();
            services.AddScoped<EditorSaveService>();
            services.AddScoped<EditFocus>();
            services.AddScoped<EditorUndoRedoService>();
            services.AddScoped<EditorCopyPasteService>();
            services.AddScoped<EditorDeleteService>();
            services.AddSingleton<PackExportService>();
            services.AddScoped<ScopeToken>();
            services.AddScoped<IScopedLogger, ScopedLogger>();
            services.AddSingleton<IScopeRepository, ScopeRepository>();
            services.AddScoped<IUiCommandFactory, UiCommandFactory>();
            services.AddScoped<CommandManager>();


          
            services.AddScoped<IEventHub, LocalScopeEventHub>();
            services.AddSingleton<IGlobalEventHub, GlobalEventHub>();
            services.AddSingleton<IScopedEventHubs, ScopedEventHubs>();
            services.AddScoped<IExceptionService, ExceptionService>();
            services.AddScoped<IExceptionInformationProvider, BasicExceptionInformationProvider>();
            services.AddScoped<IExceptionInformationProvider, PackFileExceptionInformationProvider>();
            services.AddTransient<DevelopmentConfigurationManager>();


            services.AddSingleton<LocalizationManager>();
            services.AddSingleton<UnsavedChangesGuard>();
            services.AddScoped<IPackFileContainerCacheHelper, PackFileContainerCacheHelper>();
            services.AddTransient<IPackFileContainerLoader, PackFileContainerLoader>();
            services.AddTransient<PackReloader>();
            services.AddTransient<IFileSystemWatcher, FileSystemWatcherWrapper>();
            services.AddSingleton<Func<IFileSystemWatcher>>(sp => () => sp.GetRequiredService<IFileSystemWatcher>());
            services.AddSingleton<IFileSystemAccess, FileSystemAccess>();
            services.AddSingleton<AssetEditorProjectFileService>();
            services.AddSingleton<ISystemFolderContainerFactory, SystemFolderContainerFactory>();
            services.AddSingleton<PackEditingContainerFactory>();
        }
    }

}

