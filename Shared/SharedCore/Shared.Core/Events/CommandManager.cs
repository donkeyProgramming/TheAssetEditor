using System.Windows;
using Shared.Core.ErrorHandling;
using Shared.Core.Services;

namespace Shared.Core.Events
{
    public record CommandStackChangedEvent(string HintText, bool IsMutation);
    public record CommandStackUndoEvent(string HintText);

    public class CommandManager
    {
        protected ILogger _logger;
        private readonly Stack<IAeUndoCommandCommand> _commands = new Stack<IAeUndoCommandCommand>();
        private readonly IEventHub _eventHub;
        private readonly IStandardDialogs _standardDialogs;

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

            if (isUndoable)
            {
                _commands.Push(command);
                _eventHub.Publish(new CommandStackChangedEvent(command.HintText, command.IsMutation));
            }
        }

        public bool CanUndo() => _commands.Count != 0;

        public void Undo()
        {
            if (CanUndo())
            {
                var command = _commands.Pop();
                _logger.Here().Information($"Undoing {command.GetType().Name}");
                try
                {
                    command.Undo();
                }
                catch (Exception e)
                {
                    _logger.Here().Error($"Failed to undo command : {e}");
                    ShowError(e);
                }

                var undoText = GetUndoHint();
                _eventHub.Publish(new CommandStackUndoEvent(undoText));
            }
        }

        // Viewport input runs commands while a frame is drawn, and a dialog there would let WPF start drawing another one.
        // Posted to the UI thread's dispatcher: a command run on another thread has one that never runs.
        private void ShowError(Exception e)
        {
            if (Application.Current?.Dispatcher is { } dispatcher)
                dispatcher.BeginInvoke(() => _standardDialogs.ShowExceptionWindow(e));
            else
                _standardDialogs.ShowExceptionWindow(e);
        }

        public string GetUndoHint()
        {
            if (!CanUndo())
                return "No items to undo";

            return _commands.Peek().HintText;
        }
    }
}
