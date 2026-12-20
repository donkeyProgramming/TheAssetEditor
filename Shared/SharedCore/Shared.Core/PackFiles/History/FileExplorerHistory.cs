using Shared.Core.Events;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.Services;

namespace Shared.Core.PackFiles.History
{
    public class FileExplorerHistory
    {
        private const int MaxSteps = 100;

        private readonly ILogger _logger = Logging.Create<FileExplorerHistory>();

        private readonly IPackFileService _packFileService;
        private readonly IMessageDialogs _messageDialogs;

        private readonly List<Step> _undo = [];
        private readonly List<Step> _redo = [];
        private Step? _failedStep;

        public FileExplorerHistory(IPackFileService packFileService, IGlobalEventHub eventHub, IMessageDialogs messageDialogs)
        {
            _packFileService = packFileService;
            _messageDialogs = messageDialogs;

            eventHub.Register<PackFileContainerManipulationEvent>(this, _ => _failedStep = null);
            eventHub.Register<PackFileContainerRemovedEvent>(this, x => Forget(x.Container));
            eventHub.Register<PackFileContainerReloadedEvent>(this, x => Forget(x.Container));
            eventHub.Register<PackFileContainerSavedEvent>(this, OnContainerSaved);
        }

        public bool CanUndo => CanRun(GetNextUndo());
        public bool CanRedo => CanRun(GetNextRedo());

        public string? UndoDescription => GetNextUndo().Step?.Description;
        public string? RedoDescription => _redo.LastOrDefault()?.Description;

        public IDisposable Record(string description, params string[] existingFolders) => new Recording(this, description, _packFileService.RecordChanges(existingFolders));

        public void Undo()
        {
            var next = GetNextUndo();
            if (next.Step == null || !CanRun(next) || !TryRun(next.Step, x => x.Undo()))
                return;

            var index = _undo.IndexOf(next.Step);
            _undo.RemoveRange(index, _undo.Count - index);
            _redo.Add(next.Step);
        }

        public void Redo()
        {
            var next = GetNextRedo();
            if (next.Step == null || !CanRun(next) || !TryRun(next.Step, x => x.Redo()))
                return;

            _redo.Remove(next.Step);
            _undo.Add(next.Step);
        }

        // Skips steps whose files are gone, for example after the Recycle Bin was emptied, so older steps can still be undone
        private (Step? Step, UndoState State) GetNextUndo()
        {
            foreach (var step in Enumerable.Reverse(_undo))
            {
                var state = step.Changes.GetUndoState();
                if (state != UndoState.Gone)
                    return (step, state);
            }

            return (null, UndoState.Gone);
        }

        private (Step? Step, UndoState State) GetNextRedo()
        {
            var step = _redo.LastOrDefault();
            return (step, step?.Changes.GetRedoState() ?? UndoState.Gone);
        }

        private bool CanRun((Step? Step, UndoState State) next) => next.State == UndoState.Ready && next.Step != _failedStep;

        private bool TryRun(Step step, Action<PackFileChangeSet> run)
        {
            _logger.Here().Information($"{(_undo.Contains(step) ? "Undoing" : "Redoing")} in the File Explorer: {step.Description}");
            try
            {
                using (_messageDialogs.ShowWaitCursor())
                    run(step.Changes);
                return true;
            }
            catch (Exception exception)
            {
                _logger.Here().Error(exception, $"Could not undo or redo: {step.Description}");
                _failedStep = step;
                return false;
            }
        }

        // A pack's deleted files are only in the pack on disk, which a save writes again without them. A project's, and a
        // pack being edited's, are in the Recycle Bin, and building the pack changes nothing in the folder.
        private void OnContainerSaved(PackFileContainerSavedEvent e)
        {
            if (e.Container is not SystemFolderContainer)
                Forget(e.Container);
        }

        private void Forget(IPackFileContainer container)
        {
            _undo.RemoveAll(x => x.Changes.Includes(container));
            _redo.RemoveAll(x => x.Changes.Includes(container));
        }

        private void Add(Step step)
        {
            if (!step.Changes.HasChanges)
                return;

            _undo.Add(step);
            _redo.Clear();
            if (_undo.Count > MaxSteps)
                _undo.RemoveAt(0);
        }

        private record Step(string Description, PackFileChangeSet Changes);

        private sealed class Recording(FileExplorerHistory history, string description, PackFileChangeSet changes) : IDisposable
        {
            public void Dispose()
            {
                changes.Dispose();
                history.Add(new Step(description, changes));
            }
        }
    }
}
