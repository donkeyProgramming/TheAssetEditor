using Shared.Core.ErrorHandling;

namespace Shared.Core.Events
{
    public record CommandStackChangedEvent(string HintText, bool IsMutation);
    public record CommandStackUndoEvent(string HintText);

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

        public CommandManager(IEventHub eventHub, IScopedLogger scopedLogger)
        {
            _logger = scopedLogger.ForContext<CommandManager>();
            _eventHub = eventHub;
        }

        public void ExecuteCommand(IAeUndoCommandCommand command, bool isUndoable = true)
        {
            if (command == null)
                throw new ArgumentNullException("Command is null");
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
            if (!hasChanges)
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
            if (!_redo.TryPeek(out var command))
                return false;

            try
            {
                command.Redo();
            }
            catch (Exception e)
            {
                _redo.Clear();
                _logger.Here().Error($"Failed to redo command: {e}");
                return false;
            }

            _redo.Pop();
            _commands.Push(command);
            _eventHub.Publish(new CommandStackChangedEvent(command.HintText, command.IsMutation));
            return true;
        }

        public void Undo()
        {
            if (CanUndo())
            {
                var command = _commands.Pop();
                _logger.Here().Information($"Undoing {command.GetType().Name}");
                try
                {
                    command.Undo();
                    if (command is IRedoableCommand redoable)
                        _redo.Push(redoable);
                    else
                        _redo.Clear();
                }
                catch (Exception e)
                {
                    _redo.Clear();
                    _logger.Here().Error($"Failed to Undoing command : {e}");
                }

                var undoText = GetUndoHint();
                _eventHub.Publish(new CommandStackUndoEvent(undoText));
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
