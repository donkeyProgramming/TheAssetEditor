using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;

namespace Shared.Core.PackFiles.History
{
    internal abstract class PackFileChange(PackFileService packFileService, IWritablePackFileContainer container, params string[] paths)
    {
        protected PackFileService PackFileService { get; } = packFileService;
        public IWritablePackFileContainer Container { get; } = container;
        public string[] Paths { get; } = paths;

        public abstract UndoState GetUndoState();
        public abstract UndoState GetRedoState();

        public abstract void Undo();
        public abstract void Redo();

        // filePaths are the files this change put there. Any others in the folder must not be removed with it.
        protected UndoState GetRemoveState(string path, IReadOnlySet<string> filePaths, bool mayHaveUntrackedFiles = false)
        {
            if (!Container.ContainsFile(path))
            {
                var folderPrefix = PathNormalization.NormalizeFileName(path) + '\\';
                var filesInFolder = Container.GetAllFiles().Keys.Where(x => x.StartsWith(folderPrefix, StringComparison.OrdinalIgnoreCase)).ToList();
                if (filesInFolder.Any(x => !filePaths.Contains(x)) || (!mayHaveUntrackedFiles && Container.HasUntrackedFiles(path)))
                    return UndoState.Blocked;

                if (filesInFolder.Count == 0 && filePaths.Count > 0)
                    return UndoState.Gone;
            }

            return Container.HasFilesInUse(path) ? UndoState.Blocked : UndoState.Ready;
        }

        protected UndoState GetRestoreState(RemovedItem item, bool replaceFile = false)
        {
            if (!Container.CanRestore(item))
                return UndoState.Gone;

            var isBlocked = replaceFile && Container.ContainsFile(item.Path) ? Container.HasFilesInUse(item.Path) : Container.HasFileOrFolder(item.Path);
            return isBlocked ? UndoState.Blocked : UndoState.Ready;
        }
    }

    internal class AddedItem(PackFileService packFileService, IWritablePackFileContainer container, string path) : PackFileChange(packFileService, container, path)
    {
        private RemovedItem? _removed;

        public HashSet<string> FilePaths { get; } = new(StringComparer.OrdinalIgnoreCase);

        public override UndoState GetUndoState() => GetRemoveState(path, FilePaths);
        public override UndoState GetRedoState() => GetRestoreState(_removed!);

        public override void Undo() => _removed = PackFileService.Remove(Container, path);
        public override void Redo() => PackFileService.Restore(Container, _removed!);
    }

    internal class DeletedItem(PackFileService packFileService, IWritablePackFileContainer container, RemovedItem removed, IReadOnlyList<string> emptySubfolders) : PackFileChange(packFileService, container, removed.Path)
    {
        private RemovedItem _removed = removed;

        public override UndoState GetUndoState() => GetRestoreState(_removed);
        // Untracked files in the folder were deleted with it the first time too
        public override UndoState GetRedoState() => GetRemoveState(_removed.Path, _removed.Files.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase), mayHaveUntrackedFiles: true);

        public override void Undo()
        {
            PackFileService.Restore(Container, _removed);
            foreach (var folder in emptySubfolders)
                PackFileService.CreateFolder(Container, folder);
        }

        public override void Redo() => _removed = PackFileService.Remove(Container, _removed.Path);
    }

    internal class ReplacedFile(PackFileService packFileService, IWritablePackFileContainer container, RemovedItem replaced) : PackFileChange(packFileService, container, replaced.Path)
    {
        private RemovedItem? _other = replaced;

        public override UndoState GetUndoState() => GetSwapState();
        public override UndoState GetRedoState() => GetSwapState();

        public override void Undo() => Swap();
        public override void Redo() => Swap();

        private UndoState GetSwapState() => _other == null ? UndoState.Gone : GetRestoreState(_other, replaceFile: true);
        private void Swap() => _other = PackFileService.Restore(Container, _other!, replaceFile: true);
    }

    internal class MovedItem(PackFileService packFileService, IWritablePackFileContainer container, string oldPath, string newPath, bool isFolder) : PackFileChange(packFileService, container, oldPath, newPath)
    {
        public override UndoState GetUndoState() => GetMoveState(newPath, oldPath);
        public override UndoState GetRedoState() => GetMoveState(oldPath, newPath);

        public override void Undo() => PackFileService.MoveTo(Container, newPath, oldPath, isFolder);
        public override void Redo() => PackFileService.MoveTo(Container, oldPath, newPath, isFolder);

        private UndoState GetMoveState(string from, string to)
        {
            // Not checked for a folder, as an empty one is only in the file tree
            if (!isFolder && !Container.ContainsFile(from))
                return UndoState.Gone;

            // When only capitals change, both are the same path
            var isTaken = !from.Equals(to, StringComparison.OrdinalIgnoreCase) && Container.HasFileOrFolder(to);
            return isTaken || Container.HasFilesInUse(from) ? UndoState.Blocked : UndoState.Ready;
        }
    }

    internal class CreatedFolder(PackFileService packFileService, IWritablePackFileContainer container, string path) : PackFileChange(packFileService, container, path)
    {
        public override UndoState GetUndoState() => GetRemoveState(path, new HashSet<string>());
        public override UndoState GetRedoState() => PackFileService.IsPathTaken(Container, path) ? UndoState.Blocked : UndoState.Ready;

        public override void Undo() => PackFileService.Remove(Container, path);
        public override void Redo() => PackFileService.CreateFolder(Container, path);
    }
}
