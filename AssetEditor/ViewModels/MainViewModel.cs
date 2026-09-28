using System.Linq;
using System.Windows;
using AssetEditor.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Core.ToolCreation;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;
using Shared.Ui.Common;

namespace AssetEditor.ViewModels
{
    public partial class MainViewModel : ObservableObject, IDropTarget<IEditorInterface, bool>
    {
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly ApplicationSettingsService _settingsService;
        private readonly LocalizationManager _localizationManager;
        private readonly IMessageDialogs _messageDialogs;
        private readonly IPackFileService _packFileService;

        public PackFileBrowserViewModel FileTree { get; private set; }
        public MenuBarViewModel MenuBar { get; set; }
        public IEditorDatabase ToolsFactory { get; set; }

        [ObservableProperty] public partial IEditorManager EditorManager { get; set; }
        [ObservableProperty] public partial bool IsClosingWithoutPrompt { get; set; }
        [ObservableProperty] public partial string ApplicationTitle { get; set; }
        [ObservableProperty] public partial string CurrentGame { get; set; }
        [ObservableProperty] public partial string EditablePackFile { get; set; }
        [ObservableProperty] public partial bool IsPackFileExplorerVisible { get; set; } = true;
        [ObservableProperty] public partial GridLength FileTreeColumnWidth { get; set; } = new GridLength(0.28, GridUnitType.Star);


        public MainViewModel(
                IEditorManager editorManager,
                PackFileTreeViewFactory packFileBrowserBuilder,
                MenuBarViewModel menuViewModel, 
                IPackFileService packfileService, 
                IEditorDatabase toolFactory, 
                IUiCommandFactory uiCommandFactory, 
                IEventHub eventHub,
                ApplicationSettingsService applicationSettingsService,
                LocalizationManager localizationManager,
                IMessageDialogs messageDialogs)
        {
            MenuBar = menuViewModel;
            _settingsService = applicationSettingsService;
            _localizationManager = localizationManager;
            _messageDialogs = messageDialogs;
            _packFileService = packfileService;

            EditorManager = editorManager;
            _uiCommandFactory = uiCommandFactory;

            eventHub.Register<PackFileContainerSetAsMainEditableEvent>(this, SetStatusBarEditablePackFile);

            FileTree = packFileBrowserBuilder.Create(ContextMenuType.MainApplication, showCaFiles: true, showFoldersOnly: false);
            FileTree.FileOpen += OpenFile;

            ToolsFactory = toolFactory;

            ApplicationTitle = $"AssetEditor v{ApplicationVersion.GetCurrent()}";
            CurrentGame = $"Current game: {GameInformationDatabase.GetGameById(applicationSettingsService.CurrentSettings.CurrentGame).DisplayName}";
        }

        [RelayCommand] private void TogglePackFileExplorer()
        {
            IsPackFileExplorerVisible = !IsPackFileExplorerVisible;
            FileTreeColumnWidth = IsPackFileExplorerVisible ? new GridLength(0.28, GridUnitType.Star) : new GridLength(0, GridUnitType.Pixel);
        }

        void OpenFile(PackFile file)
        {
            var path = _packFileService.GetFullPath(file);
            if (ToolsFactory.HasEditorFor(path))
                _uiCommandFactory.Create<OpenEditorCommand>().Execute(file);
            else
                _messageDialogs.ShowDialogBox(string.Format(_localizationManager.Get("MainWindow.NoEditorForFile"), path), _localizationManager.Get("MainWindow.NoEditorForFileTitle"));
        }

        [RelayCommand] private void Closing()
        {
            // The packs themselves, and the tree's marks: a project's are for what its .pack doesn't have yet
            var hasUnsavedPackFiles = _packFileService.GetAllPackfileContainers().Any(x => !x.IsReadOnly && _packFileService.HasUnsavedChanges(x))
                || FileTree.Files.Any(node => node.UnsavedChanges.HasChanges);
            if (!hasUnsavedPackFiles && !EditorManager.HasUnsavedChanges())
            {
                IsClosingWithoutPrompt = true;
                return;
            }

            IsClosingWithoutPrompt = _messageDialogs.ShowYesNoBox(
                _localizationManager.Get("MainWindow.QuitWithoutSaving"),
                _localizationManager.Get("MainWindow.QuitWithoutSavingTitle")) == ShowMessageBoxResult.OK;
        }

        [RelayCommand] void CloseTool(IEditorInterface tool) => EditorManager.CloseTool(tool);
      
        [RelayCommand] void CloseOtherTools(IEditorInterface tool) => EditorManager.CloseOtherTools(tool);
        [RelayCommand] void CloseAllTools(IEditorInterface tool) => EditorManager.CloseAllTools(tool);
        [RelayCommand] void CloseToolsToLeft(IEditorInterface tool) => EditorManager.CloseToolsToLeft(tool);
        [RelayCommand] void CloseToolsToRight(IEditorInterface tool) => EditorManager.CloseToolsToRight(tool);

        public bool AllowDrop(IEditorInterface node, IEditorInterface targetNode = default, bool insertAfterTargetNode = default) => true;
        public bool Drop(IEditorInterface node, IEditorInterface targetNode = default, bool insertAfterTargetNode = default) => EditorManager.Drop(node, targetNode, insertAfterTargetNode);

        private void SetStatusBarEditablePackFile(PackFileContainerSetAsMainEditableEvent e)
        {
            var container = e.Container;
            if (container == null || container.ContainerType != PackFileContainerType.Normal)
            {
                EditablePackFile = container != null ? $"Active project: {container.Name}" : "Active project: None set";
                return;
            }

            // Editing a .pack in place: say so, which game's rules a save follows, and when there is no backup
            var gameType = container.PackFileSettings.GameVersion != GameTypeEnum.Unknown
                ? container.PackFileSettings.GameVersion
                : _settingsService.CurrentSettings.CurrentGame;
            var gameName = GameInformationDatabase.GetGameById(gameType).DisplayName;
            var text = string.Format(_localizationManager.Get("MainWindow.StatusBar.DirectPack"), container.Name, gameName);
            if (_settingsService.CurrentSettings.BackupPacksOnFirstSave == false)
                text += _localizationManager.Get("MainWindow.StatusBar.NoBackup");
            EditablePackFile = text;
        }
    }
}
