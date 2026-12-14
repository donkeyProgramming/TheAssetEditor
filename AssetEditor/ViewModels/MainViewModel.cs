using System.Collections.ObjectModel;
using System.Windows;
using AssetEditor.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Plugins;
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
        private readonly EditorSaveService _editorSaveService;

        public PackFileBrowserViewModel FileTree { get; private set; }
        public MenuBarViewModel MenuBar { get; set; }
        public IEditorDatabase ToolsFactory { get; set; }

        [ObservableProperty] public partial IEditorManager EditorManager { get; set; }
        [ObservableProperty] public partial bool IsClosingWithoutPrompt { get; set; }
        [ObservableProperty] public partial string ApplicationTitle { get; set; }
        [ObservableProperty] public partial string CurrentGame { get; set; }
        /// <summary>Says that AssetEditor was started without the user's plugins (Shift held, or --no-plugins), so that
        /// it doesn't look broken. Null when it wasn't, or there were none to leave out.</summary>
        public string? SafeModeText { get; }
        public string? SafeModeToolTip { get; }
        public bool IsSafeMode => SafeModeText != null;
        [ObservableProperty] public partial string EditablePackFile { get; set; }
        [ObservableProperty] public partial bool IsPackFileExplorerVisible { get; set; } = true;
        [ObservableProperty] public partial GridLength FileTreeColumnWidth { get; set; } = new GridLength(0.28, GridUnitType.Star);

        /// <summary>Every plugin side panel, in registration order, shown or not: the View menu lists them all.</summary>
        public IReadOnlyList<PluginPanelViewModel> Panels { get; }
        /// <summary>The panels shown below the pack tree, one tab each.</summary>
        public ObservableCollection<PluginPanelViewModel> VisiblePanels { get; } = [];
        [ObservableProperty] public partial bool HasVisiblePanels { get; set; }
        /// <summary>The height of the panels below the pack tree. The splitter above them sets it too, so it comes back
        /// at the user's size after they hide and show the panels.</summary>
        [ObservableProperty] public partial GridLength PanelAreaHeight { get; set; } = new GridLength(0, GridUnitType.Pixel);
        [ObservableProperty] public partial PluginPanelViewModel? SelectedPanel { get; set; }
        private GridLength _shownPanelAreaHeight = new(0.6, GridUnitType.Star);


        public MainViewModel(
                IEditorManager editorManager,
                PackFileTreeViewFactory packFileBrowserBuilder,
                MenuBarViewModel menuViewModel, 
                IPackFileService packfileService,
                EditorSaveService editorSaveService,
                IEditorDatabase toolFactory, 
                IUiCommandFactory uiCommandFactory, 
                IEventHub eventHub,
                ApplicationSettingsService applicationSettingsService,
                LocalizationManager localizationManager,
                IMessageDialogs messageDialogs,
                PanelRegistry panelRegistry,
                IServiceProvider serviceProvider)
        {
            MenuBar = menuViewModel;
            _packFileService = packfileService;
            _editorSaveService = editorSaveService;
            _settingsService = applicationSettingsService;
            _localizationManager = localizationManager;
            _messageDialogs = messageDialogs;

            EditorManager = editorManager;
            _uiCommandFactory = uiCommandFactory;

            eventHub.Register<PackFileContainerSetAsMainEditableEvent>(this, SetStatusBarEditablePackFile);

            FileTree = packFileBrowserBuilder.Create(ContextMenuType.MainApplication, showCaFiles: true, showFoldersOnly: false);
            FileTree.FileOpen += OpenFile;

            ToolsFactory = toolFactory;

            var hidden = applicationSettingsService.CurrentSettings.HiddenPanels;
            Panels = panelRegistry.Panels
                .Select(x => new PluginPanelViewModel(x, localizationManager.Get(x.LanguageKey), hidden.Contains(x.Id) == false, serviceProvider, OnPanelVisibilityChanged))
                .ToList();
            UpdateVisiblePanels();

            ApplicationTitle = $"AssetEditor v{ApplicationVersion.GetCurrent()}";
            if (serviceProvider.GetService<PluginCatalog>()?.Plugins.Any(x => x.Message == SafeStart.NotLoadedReason) == true)
            {
                SafeModeText = localizationManager.Get("MainWindow.SafeMode");
                SafeModeToolTip = localizationManager.Get("MainWindow.SafeMode.ToolTip");
            }
            CurrentGame = $"Current game: {GameInformationDatabase.GetGameById(applicationSettingsService.CurrentSettings.CurrentGame).DisplayName}";
        }

        [RelayCommand] private void TogglePackFileExplorer()
        {
            IsPackFileExplorerVisible = !IsPackFileExplorerVisible;
            FileTreeColumnWidth = IsPackFileExplorerVisible ? new GridLength(0.28, GridUnitType.Star) : new GridLength(0, GridUnitType.Pixel);
        }

        void OnPanelVisibilityChanged(PluginPanelViewModel panel)
        {
            var hidden = _settingsService.CurrentSettings.HiddenPanels;
            hidden.Remove(panel.Id);
            if (panel.IsVisible == false)
                hidden.Add(panel.Id);
            _settingsService.Save();

            UpdateVisiblePanels();
            if (panel.IsVisible)
                SelectedPanel = panel;
        }

        void UpdateVisiblePanels()
        {
            var selected = SelectedPanel;
            VisiblePanels.Clear();
            foreach (var panel in Panels.Where(x => x.IsVisible))
                VisiblePanels.Add(panel);
            SelectedPanel = selected != null && VisiblePanels.Contains(selected) ? selected : VisiblePanels.FirstOrDefault();

            var hadPanels = HasVisiblePanels;
            HasVisiblePanels = VisiblePanels.Count != 0;
            if (hadPanels && HasVisiblePanels == false && PanelAreaHeight.Value > 0)
                _shownPanelAreaHeight = PanelAreaHeight;
            PanelAreaHeight = HasVisiblePanels ? (hadPanels ? PanelAreaHeight : _shownPanelAreaHeight) : new GridLength(0, GridUnitType.Pixel);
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

        [RelayCommand(CanExecute = nameof(CanSaveEditor))] void SaveEditor(IEditorInterface editor) => _editorSaveService.Save(editor);
          
        bool CanSaveEditor(IEditorInterface editor) => _editorSaveService.HasUnsavedChanges(editor);

        [RelayCommand(CanExecute = nameof(CanSaveEditorAs))] void SaveEditorAs(IEditorInterface editor) => _editorSaveService.SaveAs(editor);

        bool CanSaveEditorAs(IEditorInterface editor) => _editorSaveService.CanSaveAs(editor);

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
            var gameName = GameInformationDatabase.GetGameById(container.PackFileSettings.Game).DisplayName;
            var text = string.Format(_localizationManager.Get("MainWindow.StatusBar.DirectPack"), container.Name, gameName);
            if (_settingsService.CurrentSettings.BackupPacksOnFirstSave == false)
                text += _localizationManager.Get("MainWindow.StatusBar.NoBackup");
            EditablePackFile = text;
        }
    }
}
