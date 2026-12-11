using System.Windows.Input;
using Editors.KitbasherEditor.Core.MenuSystem;
using GameWorld.Core.Services;
using Editors.KitbasherEditor.Core.MenuBarViews;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.UiCommands
{
    public class UndoCommand : ITransientKitbasherUiCommand
    {
        public string ToolTip { get; set; } = "Undo Last item";
        public ActionEnabledRule EnabledRule => ActionEnabledRule.Custom;
        public Hotkey? HotKey { get; } = new Hotkey(Key.Z, ModifierKeys.Control);

        private readonly global::Shared.Core.Events.CommandManager _commandExecutor;

        public UndoCommand(global::Shared.Core.Events.CommandManager commandExecutor)
        {
            _commandExecutor = commandExecutor;
        }

        public void Execute() => _commandExecutor.Undo();
    }
}
