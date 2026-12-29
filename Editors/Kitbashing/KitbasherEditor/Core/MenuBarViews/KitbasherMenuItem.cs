using Shared.Core.Events;
using Editors.KitbasherEditor.Core.MenuSystem;

namespace Editors.KitbasherEditor.Core.MenuBarViews
{
    public class KitbasherMenuItem<T> : MenuAction
        where T : IKitbasherUiCommand
    {
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly T _instance;

        public KitbasherMenuItem(IUiCommandFactory uiCommandFactory, Action<T> function = null) : base()
        {
            _uiCommandFactory = uiCommandFactory;
            _instance = _uiCommandFactory.Create(function);

            Hotkey = _instance.HotKey;
            ToolTip = _instance.ToolTip;
            EnableRule = _instance.EnabledRule;
        }

        public override void TriggerInternal()
        {
            // Not checked in TriggerAction: the selection mode actions are triggered to keep their buttons in sync
            if (IsBlocked)
                return;
            _instance.Execute();
        }
    }
}
