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
using Shared.Core.ToolCreation;

namespace Editors.AnimationMeta
{
    public class DependencyInjectionContainer : DependencyContainer
    {
        public override void Register(IServiceCollection serviceCollection)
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

        public override void RegisterTools(IEditorDatabase factory)
        {
            EditorInfoBuilder
                .Create<SuperViewViewModel, EditorHostView>(EditorEnums.SuperView_Editor)
                .AddToToolbar("SuperView", section: ToolsMenuSection.Top)
                .Build(factory);

            EditorInfoBuilder
                .Create<MetaDataEditorViewModel, MainEditorView> (EditorEnums.Meta_Editor)
                .AddToToolbar("META Editor", section: ToolsMenuSection.Animation)
                .AddExtention(".anm.meta", EditorPriorites.High)
                .AddExtention(".meta", EditorPriorites.High)
                .AddExtention(".snd.meta", EditorPriorites.High)
                .Build(factory);
        }
    }
}
