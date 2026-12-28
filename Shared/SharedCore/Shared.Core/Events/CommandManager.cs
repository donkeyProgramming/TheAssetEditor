using System.Windows;
using Shared.Core.ErrorHandling;
using Shared.Core.Services;

namespace Shared.Core.Events
{
    public record CommandStackChangedEvent(string HintText, bool IsMutation);
    public record CommandStackUndoEvent(string HintText, bool IsMutation);
    public record CommandReplayFailedEvent(string Operation, string HintText, string Reason);

    /// <summary>A command whose committed result can be applied again after Undo.</summary>
    /// <remarks>An Undo or Redo that throws must leave everything as it was. Its entry stays for a retry. Throw
    /// <see cref="CommandHistoryMismatchException"/> when a retry can never work.</remarks>
    public interface IRedoableCommand : IAeUndoCommandCommand
    {
        void Redo();
    }

    /// <summary>The document no longer has what the command changed. The entry is dropped, so that it doesn't block
    /// the history before it.</summary>
    public class CommandHistoryMismatchException(string message) : Exception(message);

    public class CommandManager
    {
        protected ILogger _logger;
        private readonly Stack<IAeUndoCommandCommand> _commands = new Stack<IAeUndoCommandCommand>();
        private readonly Stack<IRedoableCommand> _redo = new();
        private readonly IEventHub _eventHub;
        private readonly IStandardDialogs _standardDialogs;
        private bool _replaying;
        private HistoryLock? _lock;

        public CommandManager(IEventHub eventHub, IScopedLogger scopedLogger, IStandardDialogs standardDialogs)
        {
            _standardDialogs = standardDialogs;
            _logger = scopedLogger.ForContext<CommandManager>();
            _eventHub = eventHub;
        }

        /// <summary>Runs the command and, unless told otherwise, keeps it for Undo. One that fails is shown to the user and
        /// not kept.</summary>
        public void ExecuteCommand(IAeUndoCommandCommand command, bool isUndoable = true)
        {
            if (command == null)
                throw new ArgumentNullException("Command is null");
            if (_replaying)
                throw new InvalidOperationException("Cannot execute a new command while replaying history.");
            if (_lock != null && !_lock.Allows(command))
            {
                _logger.Here().Information($"Rejected {command.GetType().Name} while the history is locked");
                return;
            }

            _logger.Here().Information($"Executing {command.GetType().Name}");
            try
            {
                command.Execute();
            }
            catch (Exception e)
            {
                _logger.Here().Error($"Failed to execute command : {e}");
                ShowError(e);
                return;
            }

            _redo.Clear();
            if (isUndoable)
            {
                _commands.Push(command);
                _eventHub.Publish(new CommandStackChangedEvent(command.HintText, command.IsMutation));
            }
        }

        /// <summary>Records an already applied change. A no-op leaves both stacks intact.</summary>
        public bool TryRegisterApplied(IRedoableCommand command, bool hasChanges)
        {
            ArgumentNullException.ThrowIfNull(command);
            if (!hasChanges || _replaying)
                return false;

            _redo.Clear();
            _commands.Push(command);
            _eventHub.Publish(new CommandStackChangedEvent(command.HintText, command.IsMutation));
            return true;
        }

        public bool CanUndo() => _commands.Count > (_lock?.Floor ?? 0);

        public bool CanRedo => _redo.Count != 0;

        /// <summary>What the next Undo undoes, or null when there is nothing to undo.</summary>
        public string? UndoDescription => CanUndo() && _commands.TryPeek(out var command) ? command.HintText : null;

        /// <summary>As <see cref="UndoDescription"/>, for Redo.</summary>
        public string? RedoDescription => _redo.TryPeek(out var command) ? command.HintText : null;

        public IAeUndoCommandCommand? LatestMutation => _commands.FirstOrDefault(x => x.IsMutation);

        public bool TryRedo()
        {
            if (_replaying || !_redo.TryPeek(out var command) || !TryReplay(command, "Redo", command.Redo))
                return false;

            _redo.Pop();
            _commands.Push(command);
            _eventHub.Publish(new CommandStackChangedEvent(command.HintText, command.IsMutation));
            return true;
        }

        public void Undo() => TryUndo();

        public bool TryUndo()
        {
            if (_replaying || !_commands.TryPeek(out var command) || (_lock != null && _commands.Count <= _lock.Floor))
                return false;

            var succeeded = true;
            if (command is IRedoableCommand redoable)
            {
                if (!TryReplay(redoable, "Undo", redoable.Undo))
                    return false;
                _commands.Pop();
                _redo.Push(redoable);
            }
            else
            {
                // Legacy commands consume their entry even on failure. Redo cannot cross that boundary.
                _commands.Pop();
                _redo.Clear();
                _logger.Here().Information($"Undoing {command.GetType().Name}");
                try
                {
                    command.Undo();
                }
                catch (Exception e)
                {
                    _logger.Here().Error($"Failed to undo command : {e}");
                    ShowError(e);
                    succeeded = false;
                }
            }

            _eventHub.Publish(new CommandStackUndoEvent(GetUndoHint(), command.IsMutation));
            return succeeded;
        }

        private bool TryReplay(IRedoableCommand command, string operation, Action replay)
        {
            _logger.Here().Information("{Operation} {Command}", operation, command.GetType().Name);
            _replaying = true;
            try
            {
                replay();
                return true;
            }
            catch (Exception e)
            {
                _logger.Here().Error(e, "{Operation} failed for {Command}", operation, command.HintText);
                if (e is CommandHistoryMismatchException)
                {
                    // The commands left to redo came after this one, so they go with it.
                    if (_commands.TryPeek(out var latest) && ReferenceEquals(latest, command))
                        _commands.Pop();
                    _redo.Clear();
                }
                ShowError(e);
                _eventHub.Publish(new CommandReplayFailedEvent(operation, command.HintText, e.Message));
                return false;
            }
            finally
            {
                _replaying = false;
            }
        }

        // Viewport input runs commands while a frame is drawn, and a dialog there would let WPF start drawing another one.
        // Posted to the UI thread's dispatcher: a command run on another thread has one that never runs.
        private void ShowError(Exception e)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null)
                dispatcher.BeginInvoke(() => _standardDialogs.ShowExceptionWindow(e));
            else
                _standardDialogs.ShowExceptionWindow(e);
        }

        public string GetUndoHint() => UndoDescription ?? "No items to undo";

        /// <summary>
        /// Lets a tool own the document for a while. <see cref="ExecuteCommand"/> silently drops what <paramref name="allow"/> refuses,
        /// and Undo and Redo only reach commands that were recorded after the lock was taken. Applied changes
        /// recorded with <see cref="TryRegisterApplied"/> are not filtered. Null when the history is already locked or replaying.
        /// </summary>
        /// <remarks>Redo entries from before the lock are set aside, and come back on release if the document is back where it
        /// was: no command that changes the document (<see cref="IAeUndoCommandCommand.IsMutation"/>) is left on the undo stack from
        /// the lock. Commands that only change the selection stay on the undo stack and do not cost the old redo entries.
        /// Otherwise the entries no longer apply and are dropped.</remarks>
        public IDisposable? TryLock(Func<IAeUndoCommandCommand, bool> allow)
        {
            ArgumentNullException.ThrowIfNull(allow);
            if (_lock != null || _replaying)
                return null;

            _lock = new HistoryLock(this, allow, _commands.Count, _redo.ToArray());
            _redo.Clear();
            return _lock;
        }

        private void Unlock(HistoryLock historyLock)
        {
            if (!ReferenceEquals(_lock, historyLock))
                return;
            _lock = null;

            // The stack is top first, so the commands recorded since the lock are the first ones
            if (_commands.Take(Math.Max(0, _commands.Count - historyLock.Floor)).Any(command => command.IsMutation))
                return;

            var recorded = _redo.ToArray();
            _redo.Clear();
            // Both arrays are top first, so the bottom of the stack is pushed first
            for (var i = historyLock.SetAside.Length - 1; i >= 0; i--)
                _redo.Push(historyLock.SetAside[i]);
            for (var i = recorded.Length - 1; i >= 0; i--)
                _redo.Push(recorded[i]);
        }

        private sealed class HistoryLock(CommandManager owner, Func<IAeUndoCommandCommand, bool> allow, int floor, IRedoableCommand[] setAside) : IDisposable
        {
            public int Floor { get; } = floor;
            public IRedoableCommand[] SetAside { get; } = setAside;
            public bool Allows(IAeUndoCommandCommand command) => allow(command);
            public void Dispose() => owner.Unlock(this);
        }
    }
}
