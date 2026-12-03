using AnimationEditor.Common.BaseControl;
using Editors.AnimatioReTarget.Editor;
using Editors.AnimatioReTarget.Editor.BoneHandling;
using Editors.AnimatioReTarget.Editor.BoneHandling.Presentation;
using Editors.AnimatioReTarget.Editor.Saving;
using Editors.AnimatioReTarget.Editor.Settings;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.AnimatioReTarget.AnimationRetargetPlugin))]

namespace Editors.AnimatioReTarget
{
    public class AnimationRetargetPlugin : AssetEditorPlugin
    {
        public static readonly EditorId AnimationRetargetEditor = new("AnimationRetarget_Editor");

        public override PluginInfo Info => new("animation-retarget", "Animation ReTarget Tool");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddScoped<AnimationRetargetEditor>();
            serviceCollection.AddScoped<BoneManager>();
            serviceCollection.AddScoped<SaveManager>();
            serviceCollection.AddScoped<SaveSettings>();
            serviceCollection.AddScoped<AnimationReTargetRenderingComponent>();

            RegisterWindow<BoneMappingWindow>(serviceCollection);
            RegisterWindow<SaveWindow>(serviceCollection);
          
            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<AnimationRetargetEditor, EditorHostView>(AnimationRetargetEditor, "Animation ReTarget Tool")
                .AddToToolsMenu(ToolsMenuSection.Animation);
        }
    }
}
