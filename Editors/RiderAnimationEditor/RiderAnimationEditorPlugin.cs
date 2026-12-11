using AnimationEditor.MountAnimationCreator;
using Editors.Shared.Core.Common.BaseControl;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.RiderAnimationEditor.RiderAnimationEditorPlugin))]

namespace Editors.RiderAnimationEditor
{
    public class RiderAnimationEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId MountToolEditor = new("MountTool_Editor");

        public override PluginInfo Info => new("rider-animation-editor", "Rider Animation Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddScoped<MountAnimationCreatorViewModel>();

            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<MountAnimationCreatorViewModel, EditorHostView>(MountToolEditor, "Rider Animation Editor")
                .AddToToolsMenu(ToolsMenuSection.Animation);
        }
    }
}
