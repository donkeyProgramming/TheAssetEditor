using AnimationEditor.Common.BaseControl;
using Editors.AnimationMeta.MetaEditor.Commands;
using Editors.AnimationMeta.Presentation;
using Editors.AnimationMeta.Presentation.View;
using Editors.AnimationMeta.SuperView;
using Editors.AnimationMeta.SuperView.Editing;
using Editors.AnimationMeta.SuperView.Visualisation;
using Editors.Shared.Core.Common.BaseControl;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.AnimationMeta.AnimationMetaPlugin))]

namespace Editors.AnimationMeta
{
    public class AnimationMetaPlugin : AssetEditorPlugin
    {
        public static readonly EditorId SuperViewEditor = new("SuperView_Editor");
        public static readonly EditorId MetaEditor = new("Meta_Editor");

        public override PluginInfo Info => new("animation-meta", "META Editor and SuperView");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddTransient<MainEditorView>();
            serviceCollection.AddTransient<MetaDataEditorViewModel>();

            serviceCollection.AddScoped<SuperViewViewModel>();
            serviceCollection.AddScoped<CombatMetaDataEditSession>();
            serviceCollection.AddScoped<CombatMetaDataGizmoComponent>();
            serviceCollection.AddScoped<MetaDataMarkerPickerComponent>();

            serviceCollection.AddScoped<IMetaDataBuilder, MetaDataBuilder>(); // Needs heavy refactorying!

            // Commands for metadata editor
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
                .AddEditor<SuperViewViewModel, EditorHostView>(SuperViewEditor, "SuperView")
                .AddToToolsMenu(ToolsMenuSection.Top);

            registrar
                .AddEditor<MetaDataEditorViewModel, MainEditorView>(MetaEditor, "META Editor")
                .AddToToolsMenu(ToolsMenuSection.Animation)
                .AddExtension(".anm.meta", EditorPriority.High)
                .AddExtension(".meta", EditorPriority.High)
                .AddExtension(".snd.meta", EditorPriority.High);
        }
    }
}
