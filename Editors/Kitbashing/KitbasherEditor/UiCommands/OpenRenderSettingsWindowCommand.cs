using System.Windows;
using Editors.KitbasherEditor.Core.MenuBarViews;
using GameWorld.Core.Components.Grid;
using GameWorld.Core.Components.Rendering;
using Editors.Shared.Core.Common.RenderSettingsDialog;
using Editors.KitbasherEditor.Core.MenuSystem;

namespace Editors.KitbasherEditor.UiCommands
{
    public class OpenRenderSettingsWindowCommand : ITransientKitbasherUiCommand
    {
        public string ToolTip { get; set; } = "Open render settings window";
        public ActionEnabledRule EnabledRule => ActionEnabledRule.Always;
        public Hotkey? HotKey { get; } = null;

        private readonly RenderEngineComponent _renderEngineComponent;
        private readonly SceneRenderParametersStore _sceneLightParametersStore;
        private readonly GridComponent _gridComponent;

        public OpenRenderSettingsWindowCommand(RenderEngineComponent renderEngineComponent, SceneRenderParametersStore sceneLightParametersStore, GridComponent gridComponent)
        {
            _renderEngineComponent = renderEngineComponent;
            _sceneLightParametersStore = sceneLightParametersStore;
            _gridComponent = gridComponent;
        }

        public void Execute()
        {
            var window = new RenderSettingsWindow(_renderEngineComponent, _sceneLightParametersStore, _gridComponent) { Owner = Application.Current.MainWindow };
            window.ShowDialog();
        } 
    }
}


