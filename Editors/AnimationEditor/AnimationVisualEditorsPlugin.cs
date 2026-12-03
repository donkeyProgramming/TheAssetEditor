using AnimationEditor.Common.BaseControl;
using AnimationEditor.MountAnimationCreator;
using Editors.AnimationVisualEditors.AnimationKeyframeEditor;
using Editors.Shared.Core.Common.BaseControl;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.AnimationVisualEditors.AnimationVisualEditorsPlugin))]

namespace Editors.AnimationVisualEditors
{
    public class AnimationVisualEditorsPlugin : AssetEditorPlugin
    {
        public static readonly EditorId MountToolEditor = new("MountTool_Editor");
        public static readonly EditorId KeyframeEditor = new("AnimationKeyFrame_Editor");

        public override PluginInfo Info => new("animation-visual-editors", "Rider Animation Editor and Keyframe Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddScoped<MountAnimationCreatorViewModel>();

            serviceCollection.AddScoped<AnimationKeyframeEditorViewModel>();

            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<MountAnimationCreatorViewModel, EditorHostView>(MountToolEditor, "Rider Animation Editor")
                .AddToToolsMenu(ToolsMenuSection.Animation);
        
            registrar
                .AddEditor<AnimationKeyframeEditorViewModel, EditorHostView>(KeyframeEditor, "Keyframe Editor")
                .AddToToolsMenu(ToolsMenuSection.Animation);
        }
    }
}
