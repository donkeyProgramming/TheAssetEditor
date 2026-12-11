using Editors.Shared.Core.Common.BaseControl;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.KeyframeEditor.KeyframeEditorPlugin))]

namespace Editors.KeyframeEditor
{
    public class KeyframeEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId KeyframeEditor = new("AnimationKeyFrame_Editor");

        public override PluginInfo Info => new("keyframe-editor", "Keyframe Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddScoped<AnimationKeyframeEditorViewModel>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<AnimationKeyframeEditorViewModel, EditorHostView>(KeyframeEditor, "Keyframe Editor")
                .AddToToolsMenu(ToolsMenuSection.Animation);
        }
    }
}
