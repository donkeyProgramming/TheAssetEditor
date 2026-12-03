using AnimationEditor.Common.BaseControl;
using Editor.VisualSkeletonEditor.SkeletonEditor;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editor.VisualSkeletonEditor.SkeletonEditorPlugin))]

namespace Editor.VisualSkeletonEditor
{
    public class SkeletonEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId SkeletonEditor = new("VisualSkeletonEditor");

        public override PluginInfo Info => new("skeleton-tool", "Skeleton Tool");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddScoped<SkeletonEditorViewModel>();

            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<SkeletonEditorViewModel, EditorHostView>(SkeletonEditor, "Skeleton Tool")
                .AddExtension(".anim", EditorPriority.High)
                .ValidForFoldersContaining(@"animations\skeletons")
                .ValidForFoldersContaining("tech")
                .AddToToolsMenu(ToolsMenuSection.Animation);
        }
    }
}
