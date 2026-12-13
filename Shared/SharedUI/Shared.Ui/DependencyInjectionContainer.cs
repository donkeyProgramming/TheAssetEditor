using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.PackFiles;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;
using Shared.Ui.BaseDialogs.StandardDialog;
using Shared.Ui.BaseDialogs.StandardDialog.LongRunningTask;
using Shared.Ui.BaseDialogs.ToolSelector;
using Shared.Ui.Common;

namespace Shared.Ui
{
    public class DependencyInjectionContainer : DependencyContainer
    {
        public DependencyInjectionContainer()
        {
        }

        public override IReadOnlyList<Type> ExtensionPoints => [typeof(IPackFileContextMenuRegistration), typeof(IPackFileTooltipProvider)];

        public override void ConfigureServices(IServiceCollection services)
        {
            // Implement required interfaces
            services.AddScoped<IWindowsKeyboard, WindowKeyboard>();
            services.AddSingleton<IMessageDialogs, MessageDialogs>();
            services.AddScoped<IStandardDialogs, StandardDialogs>();
            services.AddScoped<IPackFileDialogs, PackFileDialogs>();
            services.AddSingleton<ILongRunningTaskRunner, LongRunningTaskRunner>();
            services.AddTransient<IToolSelectorUiProvider, ToolSelectorUiProvider>();
            services.AddScoped<PackFileTreeViewFactory>();
            services.AddSingleton<PackFileIconLookup>();
            // Scoped, so a plugin's provider may be any lifetime
            services.AddScoped(provider => new PackFileTooltipService(GetPluginServices<IPackFileTooltipProvider>(provider)));

            // Context menu
            services.AddSingleton(provider =>
            {
                var registry = new PackFileContextMenuRegistry();
                RegisterPackFileContextMenuItems(registry);
                RegisterNewFileTemplates(registry, provider.GetServices<NewFileTemplate>());

                foreach (var registration in GetPluginServices<IPackFileContextMenuRegistration>(provider))
                {
                    try
                    {
                        registration.Register(registry);
                    }
                    catch (Exception e)
                    {
                        Logging.CreateStatic(typeof(DependencyInjectionContainer)).Here().Error(e, $"The pack tree menu items of {registration.GetType().FullName} couldn't be added");
                    }
                }

                return registry;
            });
            services.AddScoped<PackFileContextMenuComposer>();

            // Transient: each menu item's command holds the node its menu was opened on
            services.AddTransient<CopyNodePathCommand>();
            services.AddTransient<ChangeOutputLocationCommand>();
            services.AddTransient<ClosePackContainerFileCommand>();
            services.AddTransient<CopyToEditablePackCommand>();
            services.AddTransient<CreateFolderCommand>();
            services.AddTransient<CollapseNodeCommand>();
            services.AddTransient<DuplicateFileCommand>();
            services.AddTransient<DeleteNodeCommand>();
            services.AddTransient<ExportToDirectoryCommand>();
            services.AddTransient<ExpandNodeCommand>();
            services.AddTransient<ImportDirectoryCommand>();
            services.AddTransient<ImportFileCommand>();
            services.AddTransient<RenameNodeCommand>();
            services.AddTransient<OpenNodeInNotepadCommand>();
            services.AddTransient<OpenNodeInHxDCommand>();
            services.AddTransient<OpenPackInFileExplorerCommand>();
            services.AddTransient<ReloadPackFromDiskCommand>();
            services.AddTransient<SaveAsPackFileContainerCommand>();
            services.AddTransient<SavePackFileContainerCommand>();
            services.AddTransient<SetAsEditablePackCommand>();
            services.AddTransient<ToggleIgnoredForSerializationCommand>();
        }

        // Each plugin template is an item under Create, after Create Folder, in registration order
        // The main window has the pack tree in it, so a plugin whose service can't be built must not stop the tree from being
        // made. The container builds them all or none, so then the tree goes without any.
        private static IReadOnlyList<T> GetPluginServices<T>(IServiceProvider provider)
        {
            try
            {
                return [.. provider.GetServices<T>()];
            }
            catch (Exception e)
            {
                Logging.CreateStatic(typeof(DependencyInjectionContainer)).Here().Error(e, $"One of the {typeof(T).Name}s couldn't be built, so none of them is used");
                return [];
            }
        }

        private static void RegisterNewFileTemplates(PackFileContextMenuRegistry registry, IEnumerable<NewFileTemplate> templates)
        {
            var priority = 100;
            foreach (var template in templates)
            {
                registry.RegisterPackFileContextMenuItem(sp => ActivatorUtilities.CreateInstance<NewFileFromTemplateCommand>(sp, template),
                    ContextMenuType.MainApplication, path: "Create", priority: priority++, ContextMenuCluster.FolderOperation);
            }
        }

        private static void RegisterPackFileContextMenuItems(PackFileContextMenuRegistry registry)
        {
            // MainApplication context menu
            registry.RegisterPackFileContextMenuItem<ClosePackContainerFileCommand>(ContextMenuType.MainApplication, path: "", priority: 0, ContextMenuCluster.PackFileOperation);
            registry.RegisterPackFileContextMenuItem<SetAsEditablePackCommand>(ContextMenuType.MainApplication, path: "", priority: 10, ContextMenuCluster.PackFileOperation);
            registry.RegisterPackFileContextMenuItem<SavePackFileContainerCommand>(ContextMenuType.MainApplication, path: "", priority: 20, ContextMenuCluster.PackFileOperation);
            registry.RegisterPackFileContextMenuItem<SaveAsPackFileContainerCommand>(ContextMenuType.MainApplication, path: "", priority: 30, ContextMenuCluster.PackFileOperation);
            registry.RegisterPackFileContextMenuItem<ChangeOutputLocationCommand>(ContextMenuType.MainApplication, path: "", priority: 40, ContextMenuCluster.PackFileOperation);
            registry.RegisterPackFileContextMenuItem<ReloadPackFromDiskCommand>(ContextMenuType.MainApplication, path: "", priority: 45, ContextMenuCluster.PackFileOperation);
            registry.RegisterPackFileContextMenuItem<CopyToEditablePackCommand>(ContextMenuType.MainApplication, path: "", priority: 50, ContextMenuCluster.PackFileOperation);

            registry.RegisterPackFileContextMenuItem<ImportFileCommand>(ContextMenuType.MainApplication, path: "Import", priority: 0, ContextMenuCluster.FolderOperation);
            registry.RegisterPackFileContextMenuItem<ImportDirectoryCommand>(ContextMenuType.MainApplication, path: "Import", priority: 10, ContextMenuCluster.FolderOperation);
            registry.RegisterPackFileContextMenuItem<CreateFolderCommand>(ContextMenuType.MainApplication, path: "Create", priority: 30, ContextMenuCluster.FolderOperation);
            registry.RegisterPackFileContextMenuItem<RenameNodeCommand>(ContextMenuType.MainApplication, path: "", priority: 40, ContextMenuCluster.FolderOperation);
            registry.RegisterPackFileContextMenuItem<DeleteNodeCommand>(ContextMenuType.MainApplication, path: "", priority: 50, ContextMenuCluster.FolderOperation);

            registry.RegisterPackFileContextMenuItem<DuplicateFileCommand>(ContextMenuType.MainApplication, path: "", priority: 0, ContextMenuCluster.FileOperation);
            registry.RegisterPackFileContextMenuItem<RenameNodeCommand>(ContextMenuType.MainApplication, path: "", priority: 10, ContextMenuCluster.FileOperation);
            registry.RegisterPackFileContextMenuItem<DeleteNodeCommand>(ContextMenuType.MainApplication, path: "", priority: 20, ContextMenuCluster.FileOperation);
            registry.RegisterPackFileContextMenuItem<CopyNodePathCommand>(ContextMenuType.MainApplication, path: "", priority: 30, ContextMenuCluster.FileOperation);
            registry.RegisterPackFileContextMenuItem<ToggleIgnoredForSerializationCommand>(ContextMenuType.MainApplication, path: "", priority: 40, ContextMenuCluster.FileOperation);

            registry.RegisterPackFileContextMenuItem<ExportToDirectoryCommand>(ContextMenuType.MainApplication, path: "Export", priority: 0, ContextMenuCluster.Export);

            registry.RegisterPackFileContextMenuItem<ExpandNodeCommand>(ContextMenuType.MainApplication, path: "", priority: 0, ContextMenuCluster.Misc);
            registry.RegisterPackFileContextMenuItem<CollapseNodeCommand>(ContextMenuType.MainApplication, path: "", priority: 10, ContextMenuCluster.Misc);
            registry.RegisterPackFileContextMenuItem<OpenPackInFileExplorerCommand>(ContextMenuType.MainApplication, path: "", priority: 20, ContextMenuCluster.Misc);
            registry.RegisterPackFileContextMenuItem<OpenNodeInHxDCommand>(ContextMenuType.MainApplication, path: "Open", priority: 30, ContextMenuCluster.Misc);
            registry.RegisterPackFileContextMenuItem<OpenNodeInNotepadCommand>(ContextMenuType.MainApplication, path: "Open", priority: 40, ContextMenuCluster.Misc);

            // Simple context menu
            registry.RegisterPackFileContextMenuItem<ExpandNodeCommand>(ContextMenuType.Simple, path: "", priority: 0, ContextMenuCluster.FolderOperation);
            registry.RegisterPackFileContextMenuItem<CollapseNodeCommand>(ContextMenuType.Simple, path: "", priority: 10, ContextMenuCluster.FolderOperation);
            registry.RegisterPackFileContextMenuItem<CreateFolderCommand>(ContextMenuType.Simple, path: "", priority: 20, ContextMenuCluster.FolderOperation);
        }
    }
}
