using Shared.Core.Events;

namespace Editors.KitbasherEditor.Core.MenuSystem
{
    public interface IKitbasherUiCommand : IAeCommand
    {
        public string ToolTip { get; set; }
        public ActionEnabledRule EnabledRule { get; }
        public Hotkey? HotKey { get; }

        public void Execute();
    }

    public interface ITransientKitbasherUiCommand : IKitbasherUiCommand
    {
    }

    public interface IScopedKitbasherUiCommand : IKitbasherUiCommand
    {
    }
}
