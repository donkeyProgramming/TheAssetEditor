using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace AssetEditor.Hosting
{
    public partial class EditorManager : ObservableObject, IEditorManager
    {
        private readonly ILogger _logger = Logging.Create<EditorManager>();

        private readonly IPackFileService _packFileService;
        private readonly IEditorDatabase _editorDatabase;
        private readonly IGlobalEventHub _globalEventHub;
        private readonly LocalizationManager _localizationManager;
        private readonly IMessageDialogs _messageDialogs;
        private readonly UnsavedChangesGuard _unsavedChanges;
        private readonly ChangedFileReloader _changedFileReloader;

        // The pack each open file came from. A file that was deleted or replaced no longer resolves to one, but its editor
        // still has to close with that pack.
        private readonly Dictionary<PackFile, IPackFileContainer> _openFileContainers = [];
        private readonly Dictionary<IEditor, List<IDisposable>> _editorCloseLeases = [];

        // Editors opened in a window instead of a tab
        private readonly Dictionary<IEditor, Window> _editorWindows = [];

        // The tabs
        public ObservableCollection<IEditor> CurrentEditorsList { get; set; } = [];
        [ObservableProperty] private int _selectedEditorIndex = -1;

        public EditorManager(IGlobalEventHub eventHub, IPackFileService packFileService, IEditorDatabase editorDatabase, LocalizationManager localizationManager, IMessageDialogs messageDialogs, UnsavedChangesGuard unsavedChanges)
        {
            _packFileService = packFileService;
            _editorDatabase = editorDatabase;
            _globalEventHub = eventHub;
            _localizationManager = localizationManager;
            _messageDialogs = messageDialogs;
            _unsavedChanges = unsavedChanges;
            _changedFileReloader = new ChangedFileReloader(this, eventHub, packFileService, editorDatabase, localizationManager, messageDialogs);

            eventHub.Register<BeforePackFileContainerRemovedEvent>(this, AskToCloseOpenFiles);
            eventHub.Register<PackFileContainerRemovingEvent>(this, CloseOpenFiles);
            eventHub.Register<ForceShutdownEvent>(this, OnForceShutdownEditor);
            eventHub.Register<PackFileContainerFilesRemovedEvent>(this, OnFilesRemoved);
            eventHub.Register<PackFileContainerFolderRemovedEvent>(this, OnFolderRemoved);
            eventHub.Register<PackFileContainerFileRenamedEvent>(this, OnFileRenamed);
            eventHub.Register<EditorFilesOpenedEvent>(this, x => RememberOpenedFiles(x.Editor));
        }

        public IList<IEditor> GetAllEditors() => CurrentEditorsList;

        // Tabs and windows, as a copy, so editors can close while it is read
        internal List<IEditor> AllOpenEditors => [.. CurrentEditorsList, .. _editorWindows.Keys];

        public IEditor? GetCurrentEditor() => CurrentEditorsList.ElementAtOrDefault(SelectedEditorIndex);

        public void SetEditorAsCurrent(IEditor editor)
        {
            var index = CurrentEditorsList.IndexOf(editor);
            if (index >= 0)
                SelectedEditorIndex = index;
        }

        partial void OnSelectedEditorIndexChanged(int oldValue, int newValue)
        {
            _logger.Here().Information($"Setting new active editor from {oldValue} to {newValue}");

            var editor = GetCurrentEditor();
            if (editor != null)
                _logger.Here().Information($"Setting active editor to '{editor.DisplayName}' ({editor.GetType().Name})");
        }

        public IEditor CreateFromFile(PackFile file, EditorId? preferredEditor)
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

            var editorInfo = _editorDatabase.ChooseEditorFor(fullFileName, preferredEditor);
            if (editorInfo == null)
            {
                _logger.Here().Information($"No editor selected");
                return null;
            }

            var currentEditor = GetCurrentEditor();
            if (currentEditor is IReusableFileEditor { IsEmpty: true } emptyEditor && currentEditor.GetType() == editorInfo.ViewModel)
            {
                _logger.Here().Information($"Opening {fullFileName} in the empty {currentEditor.GetType().Name} tab");
                LoadFile(emptyEditor, file, fullFileName);
                RememberOpenedFiles(currentEditor);
                return currentEditor;
            }

            var editorViewModel = _editorDatabase.Create(editorInfo.Id);

            // Attempt to load the assigned file, if the editor is a fileEditor.
            // TODO: Ensure we can only get here if we have a fileEditor
            if (editorViewModel is IFileEditor fileEditor)
            {
                // Open the file
                _logger.Here().Information($"Opening {fullFileName} with {editorViewModel?.GetType().Name}");
                LoadFileOrDestroy(fileEditor, file, fullFileName);
            }

            InsertEditorIntoTab(editorViewModel);
            RememberOpenedFiles(editorViewModel);
            return editorViewModel;
        }

        // Once the editor is in a tab or window
        internal void RememberOpenedFiles(IEditor editor)
        {
            foreach (var file in OpenFilesOf(editor))
            {
                RememberContainer(file);
                _changedFileReloader.RememberContent(file);
            }
        }

        // A copy, as what is done with them can change them. An editor opened from the Editors menu may have none yet.
        internal static List<PackFile> OpenFilesOf(IEditor editor) => editor is IHasOpenFiles hasFiles ? [.. hasFiles.OpenFiles] : [];

        // An editor that can't load its file never gets a tab, so nothing would close it later. Its error goes on to the
        // caller, and from the UI to the exception window.
        private void LoadFileOrDestroy(IFileEditor editor, PackFile file, string path)
        {
            try
            {
                LoadFile(editor, file, path);
            }
            catch
            {
                DestroyEditor(editor);
                throw;
            }
        }

        private static void LoadFile(IFileEditor editor, PackFile file, string path)
        {
            try
            {
                editor.LoadFile(file);
            }
            catch (Exception e)
            {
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

        public IEditor Create(EditorId editor, Action<IEditor>? onInitializeCallback = null)
        {
            var editorViewModel = _editorDatabase.Create(editor);
            try
            {
                onInitializeCallback?.Invoke(editorViewModel);
            }
            catch
            {
                // It has no tab yet, so nothing would close it later
                DestroyEditor(editorViewModel);
                throw;
            }

            InsertEditorIntoTab(editorViewModel);
            RememberOpenedFiles(editorViewModel);
            return editorViewModel;
        }

        public Window? CreateWindow(PackFile packFile, EditorId? preferredEditor = null)
        {
            var fullFileName = _packFileService.GetFullPath(packFile);
            var editorViewModel = _editorDatabase.Create(fullFileName, preferredEditor);
            if (editorViewModel == null)
                return null;

            if (editorViewModel is IFileEditor fileEditor)
                LoadFileOrDestroy(fileEditor, packFile, fullFileName);

            var newWindow = new Window
            {
                Style = Application.Current?.TryFindResource("CustomWindowStyle") as Style,
                Content = CreateView(editorViewModel),
                DataContext = editorViewModel,
                Title = editorViewModel.DisplayName
            };

            // The window's editor is looked up, as a reload puts another one in it
            newWindow.Closing += (s, args) =>
            {
                if (EditorIn(newWindow) is { } editor && !_unsavedChanges.MayClose(editor))
                    args.Cancel = true;
            };
            newWindow.Closed += (s, args) =>
            {
                if (EditorIn(newWindow) is not { } editor)
                    return;
                _editorWindows.Remove(editor);
                DestroyEditor(editor);
            };

            _editorWindows[editorViewModel] = newWindow;
            RememberOpenedFiles(editorViewModel);
            return newWindow;
        }

        // Null once its editor was closed without asking
        private IEditor? EditorIn(Window window) => _editorWindows.FirstOrDefault(x => x.Value == window).Key;

        private void CloseWithoutAsking(IEditor editor)
        {
            if (_editorWindows.Remove(editor, out var window))
                window.Close();
            else
                CurrentEditorsList.Remove(editor);
            DestroyEditor(editor);
        }

        private Control? CreateView(IEditor editor) =>
            Activator.CreateInstance(_editorDatabase.GetViewTypeFromViewModel(editor.GetType())) as Control;

        void InsertEditorIntoTab(IEditor editorView)
        {
            _logger.Here().Information($"Editor created: '{editorView.DisplayName}' ({editorView.GetType().Name})");
            CurrentEditorsList.Add(editorView);
            SelectedEditorIndex = CurrentEditorsList.Count - 1;
        }

        // Answering No keeps the pack and its editors open
        private void AskToCloseOpenFiles(BeforePackFileContainerRemovedEvent e)
        {
            var openFiles = EditorsWithFilesOf(e.Container);
            if (openFiles.Count == 0)
                return;

            var message = string.Format(_localizationManager.Get("EditorManager.CloseOpenFiles"), e.Container.Name, string.Join(", ", openFiles.Select(x => x.DisplayName)));
            if (_messageDialogs.ShowYesNoBox(message, _localizationManager.Get("EditorManager.CloseOpenFilesTitle")) != ShowMessageBoxResult.OK)
                e.AllowClose = false;
        }

        private void CloseOpenFiles(PackFileContainerRemovingEvent e)
        {
            foreach (var editor in EditorsWithFilesOf(e.Container))
                CloseWithoutAsking(editor);
        }

        private List<IEditor> EditorsWithFilesOf(IPackFileContainer container) =>
            AllOpenEditors.Where(x => OpenFilesOf(x).Any(file => ContainerOf(file) == container)).ToList();

        // --- Open files deleted or renamed in AE ---
        // Deleting a file closes its editor, if the file is all it shows (IFileEditor). One with unsaved changes stays
        // open, as it may hold the only copy; so does the editor of a file that another program removed, which may be
        // about to write it again.

        private void OnFilesRemoved(PackFileContainerFilesRemovedEvent e)
        {
            if (e.Reason != FileRemovalReason.Deleted)
                return;

            var removed = e.RemovedFiles.ToHashSet();
            CloseEditorsOfDeletedFiles(removed.Contains);
        }

        private void OnFolderRemoved(PackFileContainerFolderRemovedEvent e) => CloseEditorsOfDeletedFiles(e.RemovedFiles.ToHashSet().Contains);

        private void CloseEditorsOfDeletedFiles(Func<PackFile, bool> isDeleted)
        {
            foreach (var editor in AllOpenEditors)
            {
                if (editor is not IFileEditor { CurrentFile: { } file } || !isDeleted(file))
                    continue;

                if (editor is ISaveEditor { HasUnsavedChanges: true })
                    _logger.Here().Information($"'{file.Name}' was deleted; its editor has unsaved changes and stays open");
                else
                    CloseWithoutAsking(editor);
            }
        }

        // Only a title that is the file's name follows it; some editors show something else
        private void OnFileRenamed(PackFileContainerFileRenamedEvent e)
        {
            var oldName = e.OldPath[(e.OldPath.LastIndexOf('\\') + 1)..];
            foreach (var editor in AllOpenEditors)
            {
                if (editor.DisplayName != oldName || !OpenFilesOf(editor).Contains(e.File))
                    continue;
                editor.DisplayName = e.File.Name;
                if (_editorWindows.TryGetValue(editor, out var window))
                    window.Title = editor.DisplayName;
            }
        }

        // The remembered pack first: the service no longer finds a deleted file
        private IPackFileContainer? ContainerOf(PackFile file) =>
            _openFileContainers.GetValueOrDefault(file) ?? _packFileService.GetPackFileContainer(file);

        private void RememberContainer(PackFile file)
        {
            if (_packFileService.GetPackFileContainer(file) is { } container)
                _openFileContainers[file] = container;
        }

        // Puts an editor in another one's tab or window and closes the old one. False, closing the replacement, if the
        // old one is gone.
        internal bool ReplaceEditor(IEditor editor, IEditor replacement)
        {
            if (_editorWindows.Remove(editor, out var window))
            {
                _editorWindows[replacement] = window;
                window.Content = CreateView(replacement);
                window.DataContext = replacement;
                window.Title = replacement.DisplayName;
                DestroyEditor(editor);
                return true;
            }

            var index = CurrentEditorsList.IndexOf(editor);
            if (index < 0)
            {
                DestroyEditor(replacement);
                return false;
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
            return true;
        }

        // The one teardown of an editor, in tabs or windows: Close() while its scope is still alive, then unregister it
        // from the global hub, then dispose the scope, which disposes the editor and everything scoped with it. Each
        // step runs even if an earlier one throws, so one failing editor doesn't stop the rest from closing.
        internal void DestroyEditor(IEditor editor)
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
            if (_editorCloseLeases.Remove(editor, out var leases))
            {
                foreach (var lease in leases)
                {
                    try { lease.Dispose(); }
                    catch (Exception e) { _logger.Here().Error(e, $"Error disposing close lease for editor {editor.DisplayName}"); }
                }
            }
            ForgetClosedFiles();
        }

        public void AttachCloseLease(IEditor editor, IDisposable lease)
        {
            if (AllOpenEditors.Contains(editor) == false)
                throw new InvalidOperationException("Close leases can only be attached to an open editor.");
            if (!_editorCloseLeases.TryGetValue(editor, out var leases))
                _editorCloseLeases[editor] = leases = [];
            leases.Add(lease);
        }

        private void ForgetClosedFiles()
        {
            var open = AllOpenEditors.SelectMany(OpenFilesOf).ToHashSet();
            _changedFileReloader.ForgetAllExcept(open);
            foreach (var file in _openFileContainers.Keys.Where(x => !open.Contains(x)).ToList())
                _openFileContainers.Remove(file);
        }

        private void OnForceShutdownEditor(ForceShutdownEvent e)
        {
            _logger.Here().Warning($"Attempting to force shutdown editor {e.EditorHandle.DisplayName}");
            CloseEditor(e.EditorHandle);
        }

        public void CloseEditor(IEditor editor)
        {
            // The window asks and tears down
            if (_editorWindows.TryGetValue(editor, out var window))
            {
                window.Close();
                return;
            }

            // Already closed, e.g. a second close request for the same tab
            if (!CurrentEditorsList.Contains(editor))
            {
                _logger.Here().Warning($"Asked to close '{editor.DisplayName}' ({editor.GetType().Name}), which is not open");
                return;
            }

            if (_unsavedChanges.MayClose(editor))
                CloseWithoutAsking(editor);
        }

        public void CloseOtherEditors(IEditor editor)
        {
            foreach (var editorViewModel in CurrentEditorsList.ToList())
            {
                if (editorViewModel != editor)
                    CloseEditor(editorViewModel);
            }
        }

        public void CloseAllEditors(IEditor editor)
        {
            foreach (var editorViewModel in CurrentEditorsList.ToList())
                CloseEditor(editorViewModel);
        }

        public void CloseEditorsToLeft(IEditor editor)
        {
            var index = CurrentEditorsList.IndexOf(editor);
            for (var i = index - 1; i >= 0; i--)
                CloseEditor(CurrentEditorsList[i]);
        }

        public void CloseEditorsToRight(IEditor editor)
        {
            var index = CurrentEditorsList.IndexOf(editor);
            for (var i = CurrentEditorsList.Count - 1; i > index; i--)
                CloseEditor(CurrentEditorsList[i]);
        }

        public bool HasUnsavedChanges() => AllOpenEditors.OfType<ISaveEditor>().Any(x => x.HasUnsavedChanges);

        // Move to a drop handler 
        public bool Drop(IEditor node, IEditor targetNode = default, bool insertAfterTargetNode = default)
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
