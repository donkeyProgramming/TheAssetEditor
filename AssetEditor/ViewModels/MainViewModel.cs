using System.Collections.ObjectModel;
using System.Windows;
using AssetEditor.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;
using Shared.Ui.Common;

namespace AssetEditor.ViewModels
{
    public partial class MainViewModel : ObservableObject, IDropTarget<IEditor, bool>
    {
        private readonly ApplicationSettingsService _settingsService;
        private readonly LocalizationManager _localizationManager;
        private readonly IMessageDialogs _messageDialogs;
        private readonly IPackFileService _packFileService;
        private readonly EditorOpenFileService _editorOpenFileService;
        private readonly EditorSaveService _editorSaveService;

        public PackFileBrowserViewModel FileTree { get; private set; }
        public MenuBarViewModel MenuBar { get; set; }
        public IEditorDatabase EditorDatabase { get; set; }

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
                EditorOpenFileService editorOpenFileService,
                EditorSaveService editorSaveService,
                IEditorDatabase editorDatabase,
                IEventHub eventHub,
                ApplicationSettingsService applicationSettingsService,
                LocalizationManager localizationManager,
                IMessageDialogs messageDialogs,
                PanelRegistry panelRegistry,
                IServiceProvider serviceProvider)
        {
            MenuBar = menuViewModel;
            _packFileService = packfileService;
            _editorOpenFileService = editorOpenFileService;
            _editorSaveService = editorSaveService;
            _settingsService = applicationSettingsService;
            _localizationManager = localizationManager;
            _messageDialogs = messageDialogs;

            EditorManager = editorManager;

            eventHub.Register<PackFileContainerSetAsMainEditableEvent>(this, OnActiveProjectOrPackChanged);
            eventHub.Register<PackFileContainerRenamedEvent>(this, OnPackRenamed);

            FileTree = packFileBrowserBuilder.Create(ContextMenuType.MainApplication, showCaFiles: true, showFoldersOnly: false);
            FileTree.FileOpen += _editorOpenFileService.OpenFile;

            EditorDatabase = editorDatabase;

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

        [RelayCommand] void CloseEditor(IEditor editor) => EditorManager.CloseEditor(editor);

        [RelayCommand(CanExecute = nameof(CanSaveEditor))] void SaveEditor(IEditor editor) => _editorSaveService.Save(editor);

        bool CanSaveEditor(IEditor editor) => _editorSaveService.CanSave(editor);

        [RelayCommand(CanExecute = nameof(CanSaveEditorAs))] void SaveEditorAs(IEditor editor) => _editorSaveService.SaveAs(editor);

        bool CanSaveEditorAs(IEditor editor) => _editorSaveService.CanSaveAs(editor);

        public string? NoActiveProjectOrPackToolTip => _editorSaveService.HasActiveProjectOrPack ? null : _localizationManager.Get("EditorSaveService.NoActiveProjectOrPack");

        [RelayCommand] void CloseOtherEditors(IEditor editor) => EditorManager.CloseOtherEditors(editor);
        [RelayCommand] void CloseAllEditors(IEditor editor) => EditorManager.CloseAllEditors(editor);
        [RelayCommand] void CloseEditorsToLeft(IEditor editor) => EditorManager.CloseEditorsToLeft(editor);
        [RelayCommand] void CloseEditorsToRight(IEditor editor) => EditorManager.CloseEditorsToRight(editor);

        public bool AllowDrop(IEditor node, IEditor targetNode = default, bool insertAfterTargetNode = default) => true;
        public bool Drop(IEditor node, IEditor targetNode = default, bool insertAfterTargetNode = default) => EditorManager.Drop(node, targetNode, insertAfterTargetNode);

        private void OnActiveProjectOrPackChanged(PackFileContainerSetAsMainEditableEvent e)
        {
            SetStatusBarEditablePackFile(e);
            OnPropertyChanged(nameof(NoActiveProjectOrPackToolTip));
        }

        private void OnPackRenamed(PackFileContainerRenamedEvent e)
        {
            if (e.Container == _packFileService.GetEditablePack())
                SetStatusBarEditablePackFile(new PackFileContainerSetAsMainEditableEvent(e.Container));
        }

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
