using Editors.KitbasherEditor.Core.MenuBarViews;
using Shared.Core.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Editors.KitbasherEditor.Core.MenuSystem;

namespace Editors.KitbasherEditor.UiCommands
{
    /// <summary>A model picked to edit: the editor loads it if it has none yet, or opens it in a new tab</summary>
    public record KitbashOpenModelRequestedEvent(PackFile File);

    public class OpenModelCommand : ITransientKitbasherUiCommand
    {
        private readonly IStandardDialogs _dialogs;
        private readonly IEventHub _eventHub;

        public string ToolTip { get; set; } = "Open a model to edit";
        public ActionEnabledRule EnabledRule => ActionEnabledRule.Always;
        public Hotkey? HotKey { get; } = null;

        public OpenModelCommand(IStandardDialogs dialogs, IEventHub eventHub)
        {
            _dialogs = dialogs;
            _eventHub = eventHub;
        }

        public void Execute()
        {
            var result = _dialogs.DisplayBrowseDialog([".rigid_model_v2", ".wsmodel", ".variantmeshdefinition"]);
            if (result.Result && result.File != null)
                _eventHub.Publish(new KitbashOpenModelRequestedEvent(result.File));
        }
    }
}
