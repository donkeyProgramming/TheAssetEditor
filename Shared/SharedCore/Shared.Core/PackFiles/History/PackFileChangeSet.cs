using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;

namespace Shared.Core.PackFiles.History
{
    public sealed class PackFileChangeSet : IDisposable
    {
        private readonly ILogger _logger = Logging.Create<PackFileChangeSet>();

        private readonly PackFileService _packFileService;
        // From the file tree, as a container doesn't know the empty ones
        private readonly string[] _existingFolders;
        private readonly Action _stopRecording;

        private readonly List<PackFileChange> _changes = [];
        private readonly Dictionary<(IPackFileContainer Container, string Path), bool> _isNewFolder = [];
        private readonly Dictionary<(IPackFileContainer Container, string Path), AddedItem> _addedFolders = [];

        internal PackFileChangeSet(PackFileService packFileService, string[] existingFolders, Action stopRecording)
        {
            _packFileService = packFileService;
            _existingFolders = existingFolders;
            _stopRecording = stopRecording;
        }

        public bool HasChanges => _changes.Count > 0;

        public bool Includes(IPackFileContainer container) => _changes.Any(x => x.Container == container);

        public void Dispose() => _stopRecording();

        internal void Add(PackFileChange change)
        {
            _changes.Add(change);

            // The folders may have changed, and files added from here on have to be undone before this change
            if (change is not ReplacedFile)
            {
                _isNewFolder.Clear();
                _addedFolders.Clear();
            }
        }

        internal void AddDeleted(IWritablePackFileContainer container, RemovedItem removed)
        {
            var emptySubfolders = _existingFolders.Where(x => x.StartsWith(removed.Path + '\\', StringComparison.OrdinalIgnoreCase)).ToList();
            Add(new DeletedItem(_packFileService, container, removed, emptySubfolders));
        }

        // Before any file is added, as it is too late to tell afterwards
        internal void NoteNewFolders(IWritablePackFileContainer container, IEnumerable<string> filePaths)
        {
            foreach (var folder in filePaths.SelectMany(GetFolders))
            {
                if (!_isNewFolder.ContainsKey((container, folder)))
                    _isNewFolder[(container, folder)] = !IsOrContainsExistingFolder(folder) && !container.HasFileOrFolder(folder);
            }
        }

        // Files in a new folder are taken out with it, which leaves no empty folder and is one item in the Recycle Bin
        internal void AddFile(IWritablePackFileContainer container, string filePath)
        {
            var newFolder = GetFolders(filePath).FirstOrDefault(x => _isNewFolder[(container, x)]);
            if (newFolder == null)
            {
                var file = new AddedItem(_packFileService, container, filePath);
                file.FilePaths.Add(filePath);
                _changes.Add(file);
                return;
            }

            if (!_addedFolders.TryGetValue((container, newFolder), out var folder))
            {
                folder = new AddedItem(_packFileService, container, newFolder);
                _addedFolders[(container, newFolder)] = folder;
                _changes.Add(folder);
            }
            folder.FilePaths.Add(filePath);
        }

        internal UndoState GetUndoState() => GetState(Enumerable.Reverse(_changes), x => x.GetUndoState());

        internal UndoState GetRedoState() => GetState(_changes, x => x.GetRedoState());

        private static UndoState GetState(IEnumerable<PackFileChange> changes, Func<PackFileChange, UndoState> getState)
        {
            var isBlocked = false;
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var change in changes)
            {
                // Can't be checked yet if an earlier change affects the same path. Run checks it when its turn comes.
                var dependsOnAnother = change.Paths.Any(x => paths.Contains(x) || folders.Contains(x) || GetFolders(x).Any(paths.Contains));
                if (!dependsOnAnother)
                {
                    var state = getState(change);
                    if (state == UndoState.Gone)
                        return state;
                    isBlocked |= state == UndoState.Blocked;
                }

                paths.UnionWith(change.Paths);
                folders.UnionWith(change.Paths.SelectMany(GetFolders));
            }

            return isBlocked ? UndoState.Blocked : UndoState.Ready;
        }

        public void Undo() => Run(Enumerable.Reverse(_changes), x => x.GetUndoState(), x => x.Undo(), x => x.Redo());

        public void Redo() => Run(_changes, x => x.GetRedoState(), x => x.Redo(), x => x.Undo());

        private void Run(IEnumerable<PackFileChange> changes, Func<PackFileChange, UndoState> getState, Action<PackFileChange> run, Action<PackFileChange> revert)
        {
            var done = new Stack<PackFileChange>();
            try
            {
                foreach (var change in changes)
                {
                    var state = getState(change);
                    if (state != UndoState.Ready)
                        throw new InvalidOperationException($"\"{string.Join("\", \"", change.Paths)}\" is {state}");

                    run(change);
                    done.Push(change);
                }
            }
            catch
            {
                foreach (var change in done)
                    TryRevert(change, revert);
                throw;
            }
        }

        private void TryRevert(PackFileChange change, Action<PackFileChange> revert)
        {
            try
            {
                revert(change);
            }
            catch (Exception exception)
            {
                _logger.Here().Error(exception, "Could not put back a change after a later one failed");
            }
        }

        private bool IsOrContainsExistingFolder(string folder) =>
            _existingFolders.Any(x => (PathNormalization.NormalizeFileName(x) + '\\').StartsWith(folder + '\\', StringComparison.Ordinal));

        private static IEnumerable<string> GetFolders(string filePath)
        {
            for (var i = filePath.IndexOf('\\'); i != -1; i = filePath.IndexOf('\\', i + 1))
                yield return filePath[..i];
        }
    }
}
