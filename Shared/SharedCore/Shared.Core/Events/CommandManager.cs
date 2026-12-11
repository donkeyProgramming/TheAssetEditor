using Shared.Core.ErrorHandling;

namespace Shared.Core.Events
{
    public record CommandStackChangedEvent(string HintText, bool IsMutation);
    public record CommandStackUndoEvent(string HintText);
    public record CommandReplayFailedEvent(string Operation, string HintText, string Reason);

    /// <summary>A command whose committed result can be applied again after Undo.</summary>
    public interface IRedoableCommand : IAeUndoCommandCommand
    {
        void Redo();
    }

    public class CommandManager
    {
        protected ILogger _logger;
        private readonly Stack<IAeUndoCommandCommand> _commands = new Stack<IAeUndoCommandCommand>();
        private readonly Stack<IRedoableCommand> _redo = new();
        private readonly IEventHub _eventHub;
        private bool _replaying;

        public CommandManager(IEventHub eventHub, IScopedLogger scopedLogger)
        {
            _logger = scopedLogger.ForContext<CommandManager>();
            _eventHub = eventHub;
        }

        public void ExecuteCommand(IAeUndoCommandCommand command, bool isUndoable = true)
        {
            if (command == null)
                throw new ArgumentNullException("Command is null");
            if (_replaying)
                throw new InvalidOperationException("Cannot execute a new command while replaying history.");
            _redo.Clear();
            if (isUndoable)
                _commands.Push(command);

            _logger.Here().Information($"Executing {command.GetType().Name}");
            try
            {
                command.Execute();
            }
            catch (Exception e)
            {
                _logger.Here().Error($"Failed to execute command : {e}");
            }

            if (isUndoable)
            {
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

        public bool CanUndo() => _commands.Count != 0;

        public bool CanRedo => _redo.Count != 0;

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
            if (_replaying || !_commands.TryPeek(out var command) || !TryReplay(command, "Undo", command.Undo))
                return false;

            _commands.Pop();
            if (command is IRedoableCommand redoable)
                _redo.Push(redoable);
            else
                _redo.Clear();

            _eventHub.Publish(new CommandStackUndoEvent(GetUndoHint()));
            return true;
        }

        private bool TryReplay(IAeUndoCommandCommand command, string operation, Action replay)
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
                _eventHub.Publish(new CommandReplayFailedEvent(operation, command.HintText, e.Message));
                return false;
            }
            finally
            {
                _replaying = false;
            }
        }

        public string GetUndoHint()
        {
            if (!CanUndo())
                return "No items to undo";

            return _commands.Peek().HintText;
        }
    }
}
