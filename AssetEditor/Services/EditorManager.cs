using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Shared.Core.Events;
using Shared.Core.Events.Global;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.Core.ToolCreation;

namespace AssetEditor.Services
{
    public partial class EditorManager : ObservableObject, IEditorManager
    {
        private readonly ILogger _logger = Logging.Create<EditorManager>();

        private readonly IPackFileService _packFileService;
        private readonly IEditorDatabase _editorDatabase;
        private readonly IGlobalEventHub _globalEventHub;
        private readonly LocalizationManager _localizationManager;

        // Content hashes of the open files of packs that can be reloaded from disk. A reload replaces the whole pack,
        // and by then the old bytes are gone, so this is how an open editor learns whether its own file changed.
        private readonly Dictionary<PackFile, byte[]> _openPackFileHashes = [];

        // The pack each open file came from. A file that was deleted or replaced no longer resolves to one, but its editor
        // still has to close with that pack.
        private readonly Dictionary<PackFile, IPackFileContainer> _openFileContainers = [];

        public ObservableCollection<IEditorInterface> CurrentEditorsList { get; set; } = [];
        [ObservableProperty] private int _selectedEditorIndex = -1;

        // Asked before a pack with open files is closed; true closes it. A singleton cannot take the scoped
        // IStandardDialogs, so tests answer through this instead.
        public Func<string, bool> AskToCloseOpenFiles { get; set; } = message => MessageBox.Show(message, "", MessageBoxButton.YesNo) == MessageBoxResult.Yes;

        // Asked before reloading an editor with unsaved changes whose file another program changed; true reloads it
        public Func<string, string, bool> AskToReloadChangedFile { get; set; } = (message, title) => MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

        public EditorManager(IGlobalEventHub eventHub, IPackFileService packFileService, IEditorDatabase editorDatabase, LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _editorDatabase = editorDatabase;
            _globalEventHub = eventHub;
            _localizationManager = localizationManager;

            eventHub.Register<BeforePackFileContainerRemovedEvent>(this, OnBeforeRemoved);
            eventHub.Register<ForceShutdownEvent>(this, OnForceShutdownEditor);
            eventHub.Register<PackFileContainerFilesChangedOnDiskEvent>(this, OnFilesChangedOnDisk);
            eventHub.Register<PackFileContainerReloadedEvent>(this, OnPackReloaded);
            eventHub.Register<PackFileSavedEvent>(this, e => RememberContentIfReloadable(e.File));
            eventHub.Register<PackFileContainerFilesRemovedEvent>(this, OnFilesRemoved);
            eventHub.Register<PackFileContainerFolderRemovedEvent>(this, OnFolderRemoved);
            eventHub.Register<PackFileContainerFileRenamedEvent>(this, OnFileRenamed);
        }

        public IList<IEditorInterface> GetAllEditors() => CurrentEditorsList;
        public int GetCurrentEditor() => SelectedEditorIndex;

        public void SetEditorAsCurrent(IEditorInterface editor)
        {
            var index = CurrentEditorsList.IndexOf(editor);
            if (index >= 0)
                SelectedEditorIndex = index;
        }

        partial void OnSelectedEditorIndexChanged(int oldValue, int newValue)
        {
            _logger.Here().Information($"Setting new active editor from {oldValue} to {newValue}");

            if (newValue >= 0 && newValue < CurrentEditorsList.Count)
            {
                var editor = CurrentEditorsList[newValue];
                _logger.Here().Information($"Setting active editor to '{editor.DisplayName}' ({editor.GetType().Name})");
            }
        }

        public IEditorInterface CreateFromFile(PackFile file, EditorId? preferredEditor)
        {
            if (file == null)
            {
                _logger.Here().Error($"Attempting to open file, but file is NULL");
                return null;
            }

            var fullFileName = _packFileService.GetFullPath(file);

            // Look for an open tab before creating anything: creating an editor builds its DI scope (for a 3D editor,
            // a whole game world) and may ask the user to pick an editor first
            var openIndex = FindOpenEditor(file, preferredEditor);
            if (openIndex >= 0)
            {
                _logger.Here().Information($"Attempting to open file '{fullFileName}', but it is already open");
                SelectedEditorIndex = openIndex;
                return CurrentEditorsList[openIndex];
            }

            var editorViewModel = _editorDatabase.Create(fullFileName, preferredEditor);
            if (editorViewModel == null)
            {
                _logger.Here().Information($"No editor selected");
                return null;
            }

            // Attempt to load the assigned file, if the editor is a fileEditor.
            // TODO: Ensure we can only get here if we have a fileEditor
            if (editorViewModel is IFileEditor fileEditor)
            {
                // Open the file
                _logger.Here().Information($"Opening {fullFileName} with {editorViewModel?.GetType().Name}");
                LoadFileOrDestroy(editorViewModel, fileEditor, file, fullFileName);
            }

            InsertEditorIntoTab(editorViewModel);
            if (editorViewModel is IFileEditor openedFileEditor && openedFileEditor.CurrentFile != null)
            {
                RememberContainer(openedFileEditor.CurrentFile);
                RememberContentIfReloadable(openedFileEditor.CurrentFile);
            }
            return editorViewModel;
        }

        // An editor that can't load its file never gets a tab, so nothing would close it later. Its error goes on to the
        // caller, and from the UI to the exception window.
        private void LoadFileOrDestroy(IEditorInterface editor, IFileEditor fileEditor, PackFile file, string path)
        {
            try
            {
                fileEditor.LoadFile(file);
            }
            catch (Exception e)
            {
                DestroyEditor(editor);
                throw new InvalidOperationException($"Failed to open '{path}'.", e);
            }
        }

        // The tab that already has the file. With a preferred editor, only a tab of that editor counts, so opening a
        // .wsmodel in the Text Editor doesn't switch to the Kitbash tab that has it open.
        private int FindOpenEditor(PackFile file, EditorId? preferredEditor)
        {
            var preferredType = preferredEditor == null ? null : _editorDatabase.GetEditorInfos().FirstOrDefault(x => x.Id == preferredEditor)?.ViewModel;
            for (var i = 0; i < CurrentEditorsList.Count; i++)
            {
                var editor = CurrentEditorsList[i];
                if (editor is IFileEditor fileEditor && fileEditor.CurrentFile == file && (preferredType == null || editor.GetType() == preferredType))
                    return i;
            }
            return -1;
        }

        public IEditorInterface Create(EditorId editor, Action<IEditorInterface>? onInitializeCallback = null)
        {
            var editorViewModel = _editorDatabase.Create(editor);
            if (onInitializeCallback != null)
                onInitializeCallback(editorViewModel);

            InsertEditorIntoTab(editorViewModel);
            return editorViewModel;
        }

        public Window CreateWindow(PackFile packFile, EditorId? preferredEditor = null)
        {
            var fullFileName = _packFileService.GetFullPath(packFile);
            var editorViewModel = _editorDatabase.Create(fullFileName, preferredEditor);

            if (editorViewModel is IFileEditor fileEditor)
                LoadFileOrDestroy(editorViewModel, fileEditor, packFile, fullFileName);

            var toolView = _editorDatabase.GetViewTypeFromViewModel(editorViewModel.GetType());
            var instance = Activator.CreateInstance(toolView) as Control;

            var newWindow = new Window
            {
                Style = (Style)Application.Current.Resources["CustomWindowStyle"],
                Content = instance,
                DataContext = editorViewModel,
                Title = editorViewModel.DisplayName
            };

            newWindow.Closed += (s, args) => DestroyEditor(editorViewModel);

            return newWindow;
        }

        void InsertEditorIntoTab(IEditorInterface editorView)
        {
            _logger.Here().Information($"Editor created: '{editorView.DisplayName}' ({editorView.GetType().Name})");
            CurrentEditorsList.Add(editorView);
            SelectedEditorIndex = CurrentEditorsList.Count - 1;
        }

        private void OnBeforeRemoved(BeforePackFileContainerRemovedEvent e)
        {
            var container = e.Removed;
            var openFiles = new List<IEditorInterface>();
            for (var i = 0; i < CurrentEditorsList.Count; i++)
            {
                // An editor opened from the Tools menu may have no file yet
                if (CurrentEditorsList[i] is not IFileEditor { CurrentFile: not null } fileEditor)
                    continue;

                if (ContainerOf(fileEditor.CurrentFile) == container)
                    openFiles.Add(CurrentEditorsList[i]);
            }

            // Answering No keeps the pack and its editors open
            if (openFiles.Any() && !AskToCloseOpenFiles($"Closing pack file '{container.Name}' with open files ({openFiles.First().DisplayName}), are you sure?"))
            {
                e.AllowClose = false;
                return;
            }

            foreach (var editor in openFiles)
            {
                CurrentEditorsList.Remove(editor);
                DestroyEditor(editor);
            }
        }

        // --- Open files deleted or renamed in AE ---
        // Deleting a file closes its editor. One with unsaved changes stays open, as it may hold the only copy; so does
        // the editor of a file that another program removed, which may be about to write it again.

        private void OnFilesRemoved(PackFileContainerFilesRemovedEvent e)
        {
            if (e.Reason != FileRemovalReason.Deleted)
                return;

            var removed = e.RemovedFiles.ToHashSet();
            CloseEditorsOfDeletedFiles(removed.Contains);
        }

        // Raised before the folder is deleted, so the paths of its files still resolve
        private void OnFolderRemoved(PackFileContainerFolderRemovedEvent e)
        {
            var folder = e.Folder.TrimEnd('\\') + "\\";
            CloseEditorsOfDeletedFiles(file =>
                ContainerOf(file) == e.Container
                && _packFileService.GetFullPath(file, e.Container).StartsWith(folder, StringComparison.OrdinalIgnoreCase));
        }

        private void CloseEditorsOfDeletedFiles(Func<PackFile, bool> isDeleted)
        {
            foreach (var editor in CurrentEditorsList.ToList())
            {
                if (editor is not IFileEditor { CurrentFile: { } file } || !isDeleted(file))
                    continue;

                if (editor is ISaveableEditor { HasUnsavedChanges: true })
                    _logger.Here().Information($"'{file.Name}' was deleted; its editor has unsaved changes and stays open");
                else
                    CloseTool(editor);
            }
        }

        // Only a title that is the file's name follows it; some editors show something else
        private void OnFileRenamed(PackFileContainerFileRenamedEvent e)
        {
            var oldName = e.OldPath[(e.OldPath.LastIndexOf('\\') + 1)..];
            foreach (var editor in CurrentEditorsList)
            {
                if (editor is IFileEditor fileEditor && fileEditor.CurrentFile == e.File && editor.DisplayName == oldName)
                    editor.DisplayName = e.File.Name;
            }
        }

        // The remembered pack first: the service would find a deleted file by name alone, maybe in another pack
        private IPackFileContainer? ContainerOf(PackFile file) =>
            _openFileContainers.GetValueOrDefault(file) ?? _packFileService.GetPackFileContainer(file);

        private void RememberContainer(PackFile file)
        {
            if (_packFileService.GetPackFileContainer(file) is { } container)
                _openFileContainers[file] = container;
        }

        // --- Files changed by another program ---
        // An editor with no unsaved changes reloads its file without asking; one with unsaved changes asks first.
        // Editors that can't save (viewers) count as having none.

        private void OnFilesChangedOnDisk(PackFileContainerFilesChangedOnDiskEvent e)
        {
            var changed = e.ChangedFiles.ToHashSet();
            ReloadEditorsOfChangedFiles(file => changed.Contains(file));
        }

        // Files AE edited but hadn't saved stay on top of the reloaded pack, so their editors are left alone
        private void OnPackReloaded(PackFileContainerReloadedEvent e)
        {
            var keptUnsaved = e.UnsavedFiles.ToHashSet();
            ReloadEditorsOfChangedFiles(file =>
                !keptUnsaved.Contains(file)
                && _packFileService.GetPackFileContainer(file) == e.Container
                && ContentDiffersFromRemembered(file));
        }

        private void ReloadEditorsOfChangedFiles(Func<PackFile, bool> isChanged)
        {
            foreach (var editor in CurrentEditorsList.ToList())
            {
                if (editor is not IFileEditor fileEditor || fileEditor.CurrentFile is not { } file || !isChanged(file))
                    continue;

                var path = _packFileService.GetFullPath(file);
                if (editor is ISaveableEditor { HasUnsavedChanges: true })
                {
                    var message = string.Format(_localizationManager.Get("EditorManager.ReloadChangedFile"), path);
                    if (!AskToReloadChangedFile(message, _localizationManager.Get("EditorManager.ReloadChangedFileTitle")))
                    {
                        _logger.Here().Information($"'{path}' changed on disk; kept the open editor's unsaved changes");
                        RememberContentIfReloadable(file);
                        continue;
                    }
                }

                ReloadEditor(editor, file, path);
            }
        }

        // Opens the file in a new editor of the same kind in the same tab, so no editor has to support loading twice.
        // If the new one fails to load, the old one stays.
        private void ReloadEditor(IEditorInterface editor, PackFile file, string path)
        {
            var editorId = _editorDatabase.GetEditorInfos().FirstOrDefault(x => x.ViewModel == editor.GetType())?.Id;
            if (editorId == null)
            {
                _logger.Here().Warning($"'{path}' changed on disk, but {editor.GetType().Name} is not a registered editor, so it was not reloaded");
                return;
            }

            IEditorInterface? replacement = null;
            try
            {
                replacement = _editorDatabase.Create(path, editorId);
                if (replacement is not IFileEditor replacementFileEditor)
                    throw new InvalidOperationException($"{editorId} did not create a file editor");
                replacementFileEditor.LoadFile(file);
            }
            catch (Exception ex)
            {
                _logger.Here().Error(ex, $"Reloading '{path}' after it changed on disk failed; the open editor keeps the old version");
                if (replacement != null)
                    DestroyEditor(replacement);
                return;
            }

            var index = CurrentEditorsList.IndexOf(editor);
            if (index < 0)
            {
                DestroyEditor(replacement);
                return;
            }

            var wasSelected = SelectedEditorIndex == index;
            CurrentEditorsList[index] = replacement;
            DestroyEditor(editor);
            if (wasSelected)
            {
                // The tab control drops its selection when the selected item is replaced
                SelectedEditorIndex = -1;
                SelectedEditorIndex = index;
            }

            RememberContentIfReloadable(file);
            _logger.Here().Information($"Reloaded '{path}' in {replacement.GetType().Name} after another program changed it");
        }

        // Only packs read from a .pack file on disk can be reloaded; folder projects report their changes per file
        private void RememberContentIfReloadable(PackFile file)
        {
            var container = _packFileService.GetPackFileContainer(file);
            if (container == null || container.IsCaPackFile || container.ContainerType == PackFileContainerType.SystemFolder || string.IsNullOrWhiteSpace(container.SystemFilePath))
                return;
            if (!CurrentEditorsList.OfType<IFileEditor>().Any(x => x.CurrentFile == file))
                return;

            try
            {
                _openPackFileHashes[file] = SHA256.HashData(file.DataSource.ReadData());
            }
            catch (Exception ex)
            {
                _logger.Here().Warning($"Could not read '{file.Name}' to notice later changes to it: {ex.Message}");
                _openPackFileHashes.Remove(file);
            }
        }

        // A file with nothing remembered counts as changed
        private bool ContentDiffersFromRemembered(PackFile file)
        {
            if (!_openPackFileHashes.TryGetValue(file, out var remembered))
                return true;

            try
            {
                return !SHA256.HashData(file.DataSource.ReadData()).AsSpan().SequenceEqual(remembered);
            }
            catch (Exception ex)
            {
                _logger.Here().Warning($"Could not read '{file.Name}' after its pack was reloaded: {ex.Message}");
                return false;
            }
        }

        // The one teardown of an editor, in tabs or windows: Close() while its scope is still alive, then unregister it
        // from the global hub, then dispose the scope, which disposes the editor and everything scoped with it. Each
        // step runs even if an earlier one throws, so one failing editor doesn't stop the rest from closing.
        private void DestroyEditor(IEditorInterface editor)
        {
            _logger.Here().Information($"Editor destroyed: '{editor.DisplayName}' ({editor.GetType().Name})");
            try
            {
                editor.Close();
            }
            catch (Exception e)
            {
                _logger.Here().Error(e, $"Error closing editor {editor.DisplayName}");
            }

            _globalEventHub.UnRegister(editor);

            try
            {
                _editorDatabase.DestroyEditor(editor);
            }
            catch (Exception e)
            {
                _logger.Here().Error(e, $"Error destroying editor {editor.DisplayName}");
            }
            ForgetClosedFiles();
        }

        private void ForgetClosedFiles()
        {
            var open = CurrentEditorsList.OfType<IFileEditor>().Select(x => x.CurrentFile).ToHashSet();
            foreach (var file in _openPackFileHashes.Keys.Where(x => !open.Contains(x)).ToList())
                _openPackFileHashes.Remove(file);
            foreach (var file in _openFileContainers.Keys.Where(x => !open.Contains(x)).ToList())
                _openFileContainers.Remove(file);
        }

        private void OnForceShutdownEditor(ForceShutdownEvent e)
        {
            _logger.Here().Warning($"Attempting to force shutdown editor {e.EditorHandle.DisplayName}");
            CloseTool(e.EditorHandle);
        }

        public void CloseTool(IEditorInterface tool)
        {
            // Already closed, e.g. a second close request for the same tab
            if (!CurrentEditorsList.Contains(tool))
            {
                _logger.Here().Warning($"Asked to close '{tool.DisplayName}' ({tool.GetType().Name}), which is not open");
                return;
            }

            if (tool is ISaveableEditor saveableEditor && saveableEditor.HasUnsavedChanges)
            {
                if (MessageBox.Show("Unsaved changes - Are you sure?", "Close", MessageBoxButton.OKCancel) == MessageBoxResult.Cancel)
                    return;
            }

            CurrentEditorsList.Remove(tool);
            DestroyEditor(tool);
        }

        public void CloseOtherTools(IEditorInterface tool)
        {
            foreach (var editorViewModel in CurrentEditorsList.ToList())
            {
                if (editorViewModel != tool)
                    CloseTool(editorViewModel);
            }
        }

        public void CloseAllTools(IEditorInterface tool)
        {
            foreach (var editorViewModel in CurrentEditorsList.ToList())
                CloseTool(editorViewModel);
        }

        public void CloseToolsToLeft(IEditorInterface tool)
        {
            var index = CurrentEditorsList.IndexOf(tool);
            for (var i = index - 1; i >= 0; i--)
                CloseTool(CurrentEditorsList[i]);
        }

        public void CloseToolsToRight(IEditorInterface tool)
        {
            var index = CurrentEditorsList.IndexOf(tool);
            for (var i = CurrentEditorsList.Count - 1; i > index; i--)
                CloseTool(CurrentEditorsList[i]);
        }

        public bool ShouldBlockCloseCommand(IEditorInterface editor, bool hasUnsavedFiles)
        {
            var hasUnsavedEditorChanges = CurrentEditorsList.Where(x => x is ISaveableEditor).Cast<ISaveableEditor>().Any(x => x.HasUnsavedChanges);

            if (!(hasUnsavedFiles || hasUnsavedEditorChanges))
                return true;

            return false;
        }

        // Move to a drop handler 
        public bool Drop(IEditorInterface node, IEditorInterface targetNode = default, bool insertAfterTargetNode = default)
        {
            var nodeIndex = CurrentEditorsList.IndexOf(node);
            var targetNodeIndex = CurrentEditorsList.IndexOf(targetNode);

            // if tabs next to each other switch places
            if (Math.Abs(nodeIndex - targetNodeIndex) == 1) 
            {
                (CurrentEditorsList[nodeIndex], CurrentEditorsList[targetNodeIndex]) = (CurrentEditorsList[targetNodeIndex], CurrentEditorsList[nodeIndex]);
            }
            // if tabs are not next to each other decide based on insertAfterTargetNode
            else
            {
                if (insertAfterTargetNode)
                    targetNodeIndex += 1;

                var item = CurrentEditorsList[nodeIndex];

                CurrentEditorsList.RemoveAt(nodeIndex);

                if (targetNodeIndex > nodeIndex)
                    targetNodeIndex--;

                CurrentEditorsList.Insert(targetNodeIndex, item);
            }

            SelectedEditorIndex = CurrentEditorsList.IndexOf(node);
            return true;
        }
    }
}
