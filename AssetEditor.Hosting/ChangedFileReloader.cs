using System.Security.Cryptography;
using Shared.Core.Games;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.Core.ToolCreation;

namespace AssetEditor.Hosting
{
    /// <summary>Reloads open editors when another program changed their files. An editor with no unsaved changes reloads
    /// without asking; one with unsaved changes asks first. Editors that can't save (viewers) count as having none.</summary>
    internal class ChangedFileReloader
    {
        private readonly ILogger _logger = Logging.Create<ChangedFileReloader>();

        private readonly EditorManager _editorManager;
        private readonly IPackFileService _packFileService;
        private readonly IEditorDatabase _editorDatabase;
        private readonly LocalizationManager _localizationManager;
        private readonly IMessageDialogs _messageDialogs;

        // Content hashes of the open files of packs that can be reloaded from disk. A reload replaces the whole pack,
        // and by then the old bytes are gone, so this is how an open editor learns whether its own file changed.
        private readonly Dictionary<PackFile, byte[]> _contentHashes = [];

        public ChangedFileReloader(EditorManager editorManager, IGlobalEventHub eventHub, IPackFileService packFileService, IEditorDatabase editorDatabase, LocalizationManager localizationManager, IMessageDialogs messageDialogs)
        {
            _editorManager = editorManager;
            _packFileService = packFileService;
            _editorDatabase = editorDatabase;
            _localizationManager = localizationManager;
            _messageDialogs = messageDialogs;

            eventHub.Register<PackFileContainerFilesChangedOnDiskEvent>(this, OnFilesChangedOnDisk);
            eventHub.Register<PackFileContainerReloadedEvent>(this, OnPackReloaded);
            eventHub.Register<PackFileSavedEvent>(this, e => RememberContent(e.File));
        }

        private void OnFilesChangedOnDisk(PackFileContainerFilesChangedOnDiskEvent e)
        {
            var changed = e.ChangedFiles.ToHashSet();
            ReloadEditorsOf(changed.Contains);
        }

        // Files AE edited but hadn't saved stay on top of the reloaded pack, so their editors are left alone
        private void OnPackReloaded(PackFileContainerReloadedEvent e)
        {
            var keptUnsaved = e.UnsavedFiles.ToHashSet();
            ReloadEditorsOf(file =>
                !keptUnsaved.Contains(file)
                && _packFileService.GetPackFileContainer(file) == e.Container
                && ContentDiffersFromRemembered(file));
        }

        private void ReloadEditorsOf(Func<PackFile, bool> isChanged)
        {
            foreach (var editor in _editorManager.CurrentEditorsList.ToList())
            {
                if (editor is not IFileEditor { CurrentFile: { } file } || !isChanged(file))
                    continue;

                var path = _packFileService.GetFullPath(file);
                if (editor is ISaveableEditor { HasUnsavedChanges: true })
                {
                    var message = string.Format(_localizationManager.Get("EditorManager.ReloadChangedFile"), path);
                    if (_messageDialogs.ShowYesNoBox(message, _localizationManager.Get("EditorManager.ReloadChangedFileTitle")) != ShowMessageBoxResult.OK)
                    {
                        _logger.Here().Information($"'{path}' changed on disk; kept the open editor's unsaved changes");
                        RememberContent(file);
                        continue;
                    }
                }

                Reload(editor, file, path);
            }
        }

        // Opens the file in a new editor of the same kind in the same tab, so no editor has to support loading twice.
        // If the new one fails to load, the old one stays.
        private void Reload(IEditorInterface editor, PackFile file, string path)
        {
            var editorInfo = _editorDatabase.GetEditorInfos().FirstOrDefault(x => x.ViewModel == editor.GetType());
            if (editorInfo == null)
            {
                _logger.Here().Warning($"'{path}' changed on disk, but {editor.GetType().Name} is not a registered editor, so it was not reloaded");
                return;
            }

            IEditorInterface? replacement = null;
            try
            {
                replacement = _editorDatabase.Create(editorInfo.Id);
                ((IFileEditor)replacement).LoadFile(file);
            }
            catch (Exception ex)
            {
                _logger.Here().Error(ex, $"Reloading '{path}' after it changed on disk failed; the open editor keeps the old version");
                if (replacement != null)
                    _editorManager.DestroyEditor(replacement);
                return;
            }

            if (!_editorManager.ReplaceEditor(editor, replacement))
                return;

            RememberContent(file);
            _logger.Here().Information($"Reloaded '{path}' in {replacement.GetType().Name} after another program changed it");
        }

        /// <summary>Call when a file was opened. Does nothing for files that aren't open or can't change by a pack
        /// reload: only packs read from a .pack file on disk are reloaded; folder projects report changes per file.</summary>
        public void RememberContent(PackFile file)
        {
            var container = _packFileService.GetPackFileContainer(file);
            if (container == null || container.IsCaPackFile || container.ContainerType == PackFileContainerType.SystemFolder || string.IsNullOrWhiteSpace(container.SystemFilePath))
                return;
            if (!_editorManager.CurrentEditorsList.OfType<IFileEditor>().Any(x => x.CurrentFile == file))
                return;

            try
            {
                _contentHashes[file] = SHA256.HashData(file.DataSource.ReadData());
            }
            catch (Exception ex)
            {
                _logger.Here().Warning($"Could not read '{file.Name}' to notice later changes to it: {ex.Message}");
                _contentHashes.Remove(file);
            }
        }

        public void ForgetAllExcept(ISet<PackFile> openFiles)
        {
            foreach (var file in _contentHashes.Keys.Where(x => !openFiles.Contains(x)).ToList())
                _contentHashes.Remove(file);
        }

        // A file with nothing remembered counts as changed
        private bool ContentDiffersFromRemembered(PackFile file)
        {
            if (!_contentHashes.TryGetValue(file, out var remembered))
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
    }
}
