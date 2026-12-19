using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Windows.Input;
using AssetEditor.Services;
using AssetEditor.UiCommands;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Ui.Common;

namespace AssetEditor.ViewModels
{
    public partial class MenuBarViewModel : ObservableObject, IDisposable
    {
        private readonly IPackFileService _packfileService;
        private readonly ApplicationSettingsService _settingsService;
        private readonly IEditorDatabase _editorDatabase;
        private readonly IEditorManager _editorManager;
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly TouchedFilesRecorder _touchedFilesRecorder;
        private readonly PackSaveService _packSaveService;
        private readonly EditorNewFileService _editorNewFileService;
        private readonly EditorOpenFileService _editorOpenFileService;
        private readonly EditorSaveService _editorSaveService;
        private readonly EditorUndoRedoService _editorUndoRedoService;
        private readonly EditorCopyPasteService _editorCopyPasteService;
        private readonly EditorDeleteService _editorDeleteService;
        private readonly EditFocus _editFocus;
        private readonly IPackFileContainerLoader _packFileContainerLoader;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;
        private readonly MainMenuRegistry _mainMenuRegistry;

        public IReadOnlyList<GamePackMenuItem> SupportedGames => GameInformationDatabase.GetSelectableGames(Debugger.IsAttached)
            .Select(game =>
            {
                var key = $"MenuBar.File.Game{game.Game}";
                var translatedName = _localizationManager.Get(key);
                if (translatedName == key)
                    translatedName = game.DisplayName;
                return new GamePackMenuItem(translatedName, game.Game, OpenGamePacksCommand, _localizationManager.GetToolTip(key));
            })
            .ToList();

        public sealed record GamePackMenuItem(string Header, Game Game, ICommand Command, string? ToolTip);

        /// <summary>File > New File: the kinds of file the editors can make.</summary>
        public IReadOnlyList<NewFileMenuItem> NewFileItems => _editorNewFileService.Editors
            .Select(editor => new NewFileMenuItem(
                _localizationManager.GetNewFileName(editor),
                editor.Id,
                NewFileCommand,
                _localizationManager.GetToolTip(EditorNames.NewFileLanguageKey(editor.Id))))
            .OrderBy(x => x.Header)
            .ToList();

        public sealed record NewFileMenuItem(string Header, EditorId Editor, ICommand Command, string? ToolTip);

        public ObservableCollection<RecentPackFileItem> RecentPackFiles { get; set; } = [];
        /// <summary>Editors menu entries: <see cref="EditorShortcutViewModel"/>s, with a
        /// <see cref="EditorsMenuSectionHeaderViewModel"/> before each titled section.</summary>
        public ObservableCollection<object> Editors { get; set; } = [];

        public MenuBarViewModel(IPackFileService packfileService, 
            ApplicationSettingsService settingsService, 
            IEditorDatabase editorDatabase, 
            IEditorManager editorManager,
            IUiCommandFactory uiCommandFactory,
            TouchedFilesRecorder touchedFilesRecorder, 
            PackSaveService packSaveService,
            EditorNewFileService editorNewFileService,
            EditorOpenFileService editorOpenFileService,
            EditorSaveService editorSaveService,
            EditorUndoRedoService editorUndoRedoService,
            EditorCopyPasteService editorCopyPasteService,
            EditorDeleteService editorDeleteService,
            EditFocus editFocus,
            IPackFileContainerLoader packFileContainerLoader,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager,
            MainMenuRegistry mainMenuRegistry)
        {
            _packfileService = packfileService;
            _settingsService = settingsService;
            _editorDatabase = editorDatabase;
            _editorManager = editorManager;
            _uiCommandFactory = uiCommandFactory;
            _touchedFilesRecorder = touchedFilesRecorder;
            _packSaveService = packSaveService;
            _editorNewFileService = editorNewFileService;
            _editorOpenFileService = editorOpenFileService;
            _editorSaveService = editorSaveService;
            _editorUndoRedoService = editorUndoRedoService;
            _editorCopyPasteService = editorCopyPasteService;
            _editorDeleteService = editorDeleteService;
            _editFocus = editFocus;
            _packFileContainerLoader = packFileContainerLoader;
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            _mainMenuRegistry = mainMenuRegistry;
            var settings = settingsService.CurrentSettings;
            settings.RecentPackFiles.CollectionChanged += OnRecentPackFilePathsChanged;
            CreateRecentPackFilesItems();
            CreateTools();
            UpdateSaveItems();
        }

        private void OnRecentPackFilePathsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            CreateRecentPackFilesItems();
        }

        public void Dispose()
        {
            _settingsService.CurrentSettings.RecentPackFiles.CollectionChanged -= OnRecentPackFilePathsChanged;
        }

        [RelayCommand] private void NewFile(EditorId editor) => _editorNewFileService.NewFile(editor);
        [RelayCommand] private void OpenFile() => _editorOpenFileService.OpenFile();

        [RelayCommand] private void OpenSettingsWindow() => _uiCommandFactory.Create<OpenSettingsDialogCommand>().Execute();
        [RelayCommand] private void OpenProjectFolder() => _uiCommandFactory.Create<OpenProjectCommand>().Execute();
        [RelayCommand] private void ImportPackAsProject() => _uiCommandFactory.Create<ImportPackAsAsProjectCommand>().Execute();
        [RelayCommand] private void ImportReferencePack() => _uiCommandFactory.Create<ImportReferencePackCommand>().Execute();
        [RelayCommand] private void CreateNewProject() => _uiCommandFactory.Create<CreateNewProjectCommand>().Execute();
        [RelayCommand] private void OpenPackForEditing() => _uiCommandFactory.Create<OpenPackForEditingCommand>().Execute();
        [RelayCommand] private void CreateNewPack() => _uiCommandFactory.Create<CreateNewPackCommand>().Execute();

        // Read once: changing settings already asks for a restart. With direct editing on, the File menu
        // leads with the pack items, Open Recent and Save; the project items follow.
        public bool IsDirectPackEditingEnabled => _settingsService.CurrentSettings.EnableDirectPackEditing;
        public bool IsDirectPackEditingDisabled => IsDirectPackEditingEnabled == false;

        [ObservableProperty] public partial string SaveCurrentEditorLabel { get; set; } = "";

        [RelayCommand(CanExecute = nameof(CanSaveCurrentEditor))] private void SaveCurrentEditor() => _editorSaveService.SaveCurrentEditor();
        private bool CanSaveCurrentEditor() => _editorSaveService.CanSave(_editorSaveService.CurrentEditor);

        [ObservableProperty] public partial string SaveCurrentEditorAsLabel { get; set; } = "";

        [RelayCommand(CanExecute = nameof(CanSaveCurrentEditorAs))] private void SaveCurrentEditorAs() => _editorSaveService.SaveCurrentEditorAs();
        private bool CanSaveCurrentEditorAs() => _editorSaveService.CanSaveAs(_editorSaveService.CurrentEditor);

        [ObservableProperty] public partial string SaveActivePackLabel { get; set; } = "";

        [RelayCommand(CanExecute = nameof(CanSaveActivePack))] private void SaveActivePack() => _packSaveService.SaveActivePack();
        private bool CanSaveActivePack() => _packSaveService.HasUnsavedChanges(_packSaveService.ActivePack);

        [ObservableProperty] public partial string SaveActivePackAsLabel { get; set; } = "";

        [RelayCommand(CanExecute = nameof(CanSaveActivePackAs))] private void SaveActivePackAs() => _packSaveService.SaveActivePackAs();
        private bool CanSaveActivePackAs() => _packSaveService.ActivePack != null;

        [ObservableProperty] public partial string BuildPackForActiveProjectLabel { get; set; } = "";

        [RelayCommand(CanExecute = nameof(CanBuildPackForActiveProject))] private void BuildPackForActiveProject() => _packSaveService.BuildPackForActiveProject();
        private bool CanBuildPackForActiveProject() => _packSaveService.ActiveProject != null;

        [RelayCommand(CanExecute = nameof(CanBuildPacksForAllProjects))] private void BuildPacksForAllProjects() => _packSaveService.BuildPacksForAllProjects();
        private bool CanBuildPacksForAllProjects() => _packfileService.GetProjects().Count > 0;

        [RelayCommand(CanExecute = nameof(CanSaveAll))]
        private void SaveAll()
        {
            _editorSaveService.SaveAllEditors();
            _packSaveService.SaveAllPacks();
        }

        private bool CanSaveAll() => _editorSaveService.CanSaveAllEditors || _packfileService.GetUnsavedPacks().Count > 0;

        public void UpdateSaveItems()
        {
            var editor = _editorSaveService.CurrentEditor;
            if (_editorSaveService.IsSaveable(editor))
                SaveCurrentEditorLabel = string.Format(_localizationManager.Get("MenuBar.File.Save.Named"), WpfHelpers.DuplicateUnderscores(editor!.DisplayName));
            else
                SaveCurrentEditorLabel = _localizationManager.Get("MenuBar.File.Save");

            if (_editorSaveService.HasSaveAs(editor))
                SaveCurrentEditorAsLabel = string.Format(_localizationManager.Get("MenuBar.File.SaveAs.Named"), WpfHelpers.DuplicateUnderscores(editor!.DisplayName));
            else
                SaveCurrentEditorAsLabel = _localizationManager.Get("MenuBar.File.SaveAs");

            var pack = _packSaveService.ActivePack;
            if (pack != null)
            {
                var packFileName = WpfHelpers.DuplicateUnderscores(GetPackFileName(pack));
                SaveActivePackLabel = string.Format(_localizationManager.Get("MenuBar.File.SavePack.Named"), packFileName);
                SaveActivePackAsLabel = string.Format(_localizationManager.Get("MenuBar.File.SavePackAs.Named"), packFileName);
            }
            else
            {
                SaveActivePackLabel = _localizationManager.Get("MenuBar.File.SavePack");
                SaveActivePackAsLabel = _localizationManager.Get("MenuBar.File.SavePackAs");
            }

            var project = _packSaveService.ActiveProject;
            if (project != null)
                BuildPackForActiveProjectLabel = string.Format(_localizationManager.Get("MenuBar.File.BuildPackForProject.Named"), WpfHelpers.DuplicateUnderscores(project.Name));
            else
                BuildPackForActiveProjectLabel = _localizationManager.Get("MenuBar.File.BuildPackForProject");

            SaveCurrentEditorCommand.NotifyCanExecuteChanged();
            SaveCurrentEditorAsCommand.NotifyCanExecuteChanged();
            SaveActivePackCommand.NotifyCanExecuteChanged();
            SaveActivePackAsCommand.NotifyCanExecuteChanged();
            BuildPackForActiveProjectCommand.NotifyCanExecuteChanged();
            BuildPacksForAllProjectsCommand.NotifyCanExecuteChanged();
            SaveAllCommand.NotifyCanExecuteChanged();
        }

        // The file it saves to, or a new pack's name until it has one
        private static string GetPackFileName(IPackFileContainer pack)
        {
            if (string.IsNullOrWhiteSpace(pack.SystemFilePath))
                return pack.Name + ".pack";

            return Path.GetFileName(pack.SystemFilePath);
        }

        [RelayCommand(CanExecute = nameof(CanCloseCurrentEditor))] private void CloseCurrentEditor()
        {
            var editor = _editorManager.GetCurrentEditor();
            if (editor != null)
                _editorManager.CloseEditor(editor);
        }

        private bool CanCloseCurrentEditor() => _editorManager.GetCurrentEditor() != null;

        public void UpdateCloseEditorItem() => CloseCurrentEditorCommand.NotifyCanExecuteChanged();

        [ObservableProperty] public partial string? UndoToolTip { get; private set; }
        [ObservableProperty] public partial string? RedoToolTip { get; private set; }

        [RelayCommand(CanExecute = nameof(CanUndo))] private void Undo() => _editorUndoRedoService.Undo();

        private bool CanUndo() => _editorUndoRedoService.CanUndo;

        [RelayCommand(CanExecute = nameof(CanRedo))] private void Redo() => _editorUndoRedoService.Redo();

        private bool CanRedo() => _editorUndoRedoService.CanRedo;

        [RelayCommand(CanExecute = nameof(CanCopy))] private void Copy() => _editorCopyPasteService.Copy();

        private bool CanCopy() => _editorCopyPasteService.CanCopy;

        [RelayCommand(CanExecute = nameof(CanPaste))] private void Paste() => _editorCopyPasteService.Paste();

        private bool CanPaste() => _editorCopyPasteService.CanPaste;

        [RelayCommand(CanExecute = nameof(CanDelete))] private void Delete() => _editorDeleteService.Delete();

        private bool CanDelete() => _editorDeleteService.CanDelete;

        public void UpdateEditItems()
        {
            UndoToolTip = _editorUndoRedoService.UndoDescription;
            RedoToolTip = _editorUndoRedoService.RedoDescription;

            UndoCommand.NotifyCanExecuteChanged();
            RedoCommand.NotifyCanExecuteChanged();
            CopyCommand.NotifyCanExecuteChanged();
            PasteCommand.NotifyCanExecuteChanged();
            DeleteCommand.NotifyCanExecuteChanged();
        }

        [RelayCommand] private void TouchedFileRecorderStart() => _touchedFilesRecorder.Start();
        [RelayCommand] private void TouchedFileRecorderPrint() => _touchedFilesRecorder.Print();
        [RelayCommand] private void TouchedFileRecorderExtract() => _touchedFilesRecorder.ExtractFilesToPack(@"c:\temp\extractedPack.pack");
        [RelayCommand] private void TouchedFileRecorderStop() => _touchedFilesRecorder.Stop();

        public bool IsDebuggerAttached => Debugger.IsAttached;

        [RelayCommand] private void ClearConsole() => Console.Clear();
        [RelayCommand] private void PrintScope() => _uiCommandFactory.Create<PrintScopesCommand>().Execute();
        [RelayCommand] private void PrintTrackedGraphicsResources() => _uiCommandFactory.Create<PrintTrackedGraphicsResourcesCommand>().Execute();
        [RelayCommand] private void OpenGamePacks(Game game) => _uiCommandFactory.Create<OpenGamePackCommand>(command => command.Configure(game)).Execute();

        [RelayCommand] private void OpenAnimatedPropTutorial() => _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure("https://www.youtube.com/watch?v=b68hSHZ5raY")).Execute();
        [RelayCommand] private void OpenAnimationBasicsTutorial() => _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure("https://youtu.be/H10jDrHJ_Uo?si=XnePs_0X5CQjxLZZ")).Execute();
        [RelayCommand] private void OpenAssetEdBasic0Tutorial() => _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure("https://www.youtube.com/watch?v=iVjAVEn8jYc")).Execute();
        [RelayCommand] private void OpenAssetEdBasic1Tutorial() => _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure("https://www.youtube.com/watch?v=7HN4oA2LsFM")).Execute();
        [RelayCommand] private void OpenSkragTutorial() => _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure("https://www.youtube.com/watch?v=MhvbZfNp8Qw")).Execute();
        [RelayCommand] private void OpenTzarGuardTutorial() => _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure("https://www.youtube.com/watch?v=ONRAKJUmuiM")).Execute();
        [RelayCommand] private void OpenKostalynTutorial() => _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure("https://www.youtube.com/watch?v=AXw99yc74CY")).Execute();
        [RelayCommand] private void OpenRecolouringModelsTutorial() => _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure("https://youtu.be/azDq2IRnr1U?si=GammGsisnCzGKYiA")).Execute();

        [RelayCommand]
        private void OpenHelp()
        {
            var appDirectory = AppDomain.CurrentDomain.BaseDirectory;
            var fullPath = Path.Combine(appDirectory, "docs", "index.html");
            _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure(fullPath)).Execute();
        }
        [RelayCommand] private void OpenModdingWiki() => _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure("https://tw-modding.com/index.php/Tutorial:AssetEditor")).Execute();

        [RelayCommand] private void OpenPatreon() => _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure("https://www.patreon.com/TheAssetEditor")).Execute();
        [RelayCommand] private void OpenDiscord() => _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure("https://discord.gg/6Djf2sCczC")).Execute();
        [RelayCommand] private void OpenAbout() => _uiCommandFactory.Create<OpenAboutWindowCommand>().Execute();
        [RelayCommand] private void DownloadRme() => _uiCommandFactory.Create<OpenWebpageCommand>(x => x.Configure("https://github.com/mr-phazer/RME_Release/releases/latest")).Execute();

        [RelayCommand] private static void OpenAssetEditorFolder() => Process.Start("explorer.exe", DirectoryHelper.ApplicationDirectory);

        // Keeps the Plugins folder, so the user's installed plugins survive
        [RelayCommand] private static void ClearAssetEditorFolder() => ApplicationFolderCleaner.Clear(DirectoryHelper.ApplicationDirectory);

        [RelayCommand]
        private void ClearProjectFileAssociation()
        {
            try
            {
                ProjectFileAssociation.Unregister();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("ClearProjectFileAssociation.Failed"), exception.Message), _localizationManager.Get("Dialog.ErrorTitle"));
            }
        }

        void CreateRecentPackFilesItems()
        {
            var settings = _settingsService.CurrentSettings;

            RecentPackFiles.Clear();
            var menuItemViewModels = settings.RecentPackFiles.Select(info => new RecentPackFileItem(
                info.Path,
                info.ContainerType,
                info.IsReadOnly,
                () =>
                {
                    if (info.ContainerType == PackFileContainerType.SystemFolder)
                    {
                        _uiCommandFactory.Create<OpenProjectCommand>().Open(info.Path);
                        return;
                    }

                    // Moved or deleted since AE started (the list is only pruned at startup)
                    if (File.Exists(info.Path) == false)
                    {
                        _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("OpenPackForEditingCommand.NotFound"), info.Path), _localizationManager.Get("OpenPackForEditingCommand.Title"));
                        return;
                    }

                    // A pack last opened editable reopens for editing (and gets backed up) only while direct
                    // editing is on; otherwise it opens read-only like a reference pack
                    var openForEditing = info.IsReadOnly == false
                        && _settingsService.CurrentSettings.EnableDirectPackEditing;
                    if (openForEditing)
                    {
                        _uiCommandFactory.Create<OpenPackForEditingCommand>().Open(info.Path);
                        return;
                    }

                    var container = _packFileContainerLoader.CreateFromPackFile(info.ContainerType, info.Path, true);

                    if (container == null)
                    {
                        _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("MenuBar.RecentPackLoadFailed"), info.Path), _localizationManager.Get("Dialog.ErrorTitle"));
                        return;
                    }

                    _packfileService.AddContainer(container, true);

                }
            ));
            foreach (var menuItem in menuItemViewModels.Reverse())
            {
                RecentPackFiles.Add(menuItem);
            }
        }

        /// <summary>The items plugins added to one menu, with a separator between groups.</summary>
        public IReadOnlyList<PluginMenuItemViewModel> GetPluginMenuItems(string menu)
        {
            var output = new List<PluginMenuItemViewModel>();
            string? previousGroup = null;
            foreach (var item in _mainMenuRegistry.Get(menu))
            {
                if (previousGroup != null && previousGroup != item.Group)
                    output.Add(PluginMenuItemViewModel.Separator);
                previousGroup = item.Group;

                var execute = item.Execute;
                var command = new RelayCommand(() => execute(_uiCommandFactory));
                output.Add(new PluginMenuItemViewModel(_localizationManager.Get(item.LanguageKey), command, _mainMenuRegistry.GetShortcut(item))
                {
                    ToolTip = _localizationManager.GetToolTip(item.LanguageKey)
                });
            }
            return output;
        }

        /// <summary>The Edit menu items only the focused editor has.</summary>
        public IReadOnlyList<PluginMenuItemViewModel> GetFocusedEditorEditItems()
        {
            if (_editFocus.FocusedEditor is not IEditMenuEditor editor)
                return [];

            return editor.EditMenuItems
                .Select(x => new PluginMenuItemViewModel(_localizationManager.Get(x.LanguageKey), x.Command) { ToolTip = _localizationManager.GetToolTip(x.LanguageKey) })
                .ToList();
        }

        /// <summary>Every plugin menu item that has a shortcut, in every menu, for the main window to bind.</summary>
        public IReadOnlyList<PluginMenuItemViewModel> GetPluginShortcuts() => _mainMenuRegistry.Menus
            .SelectMany(GetPluginMenuItems)
            .Where(x => x.Shortcut != null)
            .ToList();

        /// <summary>The menus plugins added that the menu bar doesn't have, with their titles.</summary>
        public IReadOnlyList<(string Menu, string Title)> GetPluginOnlyMenus()
        {
            return _mainMenuRegistry.Menus
                .Where(x => MainMenu.Known.Contains(x) == false)
                .Select(x =>
                {
                    var key = MainMenu.LanguageKey(x);
                    var title = _localizationManager.Get(key);
                    return (x, title == key ? x : title);
                })
                .ToList();
        }

        void CreateTools()
        {
            var sections = _editorDatabase
                .GetEditorInfos()
                .Where(x => x.ShowInEditorsMenu)
                .GroupBy(x => x.EditorsMenuSection)
                .OrderBy(x => x.Key, EditorsMenuSection.Comparer);

            foreach (var section in sections)
            {
                if (section.Key != EditorsMenuSection.Top)
                {
                    var key = EditorsMenuSection.LanguageKey(section.Key);
                    var title = _localizationManager.Get(key);
                    Editors.Add(new EditorsMenuSectionHeaderViewModel(title == key ? section.Key : title));
                }

                foreach (var item in section.OrderBy(x => x.DisplayName))
                    Editors.Add(new EditorShortcutViewModel(item, _uiCommandFactory)
                    {
                        DisplayName = _localizationManager.GetEditorName(item),
                        ToolTip = _localizationManager.GetToolTip(EditorNames.LanguageKey(item.Id))
                    });
            }
        }
    }
}
