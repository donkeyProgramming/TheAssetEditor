using Editors.AnimationMeta.MetaEditor.Commands;
using Editors.AnimationMeta.Presentation;
using Editors.AnimationMeta.Presentation.View;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.AnimationMeta.MetaEditorPlugin))]

namespace Editors.AnimationMeta
{
    public class MetaEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId MetaEditor = new("Meta_Editor");

        public override PluginInfo Info => new("meta-editor", "META Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddTransient<MainEditorView>();
            serviceCollection.AddTransient<MetaDataEditorViewModel>();

            serviceCollection.AddTransient<CopyPastCommand>();
            serviceCollection.AddTransient<DeleteEntryCommand>();
            serviceCollection.AddTransient<MoveEntryCommand>();
            serviceCollection.AddTransient<NewEntryCommand>();
            serviceCollection.AddTransient<SaveCommand>();
            serviceCollection.AddTransient<OpenMetaFileCommand>();

            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<MetaDataEditorViewModel, MainEditorView>(MetaEditor, "META Editor")
                .AddToToolsMenu(ToolsMenuSection.Animation)
                .AddExtension(".anm.meta", EditorPriority.High)
                .AddExtension(".meta", EditorPriority.High)
                .AddExtension(".snd.meta", EditorPriority.High);
        }
    }
}
