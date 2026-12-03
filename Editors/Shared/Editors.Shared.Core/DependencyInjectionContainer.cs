using AnimationEditor.Common.BaseControl;
using CommonControls.Editors.BoneMapping.View;
using CommonControls.Editors.TextEditor;
using Editors.Shared.Core.Common;
using Editors.Shared.Core.Common.AnimationPlayer;
using Editors.Shared.Core.Common.BaseControl;
using Editors.Shared.Core.Editors.VariantMeshDefinition;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.ToolCreation;
using Shared.Ui.Editors.BoneMapping;
using Shared.Ui.Editors.TextEditor;

namespace Editors.Shared.Core
{
    public class DependencyInjectionContainer : DependencyContainer
    {
        public override void Register(IServiceCollection serviceCollection)
        {
            serviceCollection.AddTransient<VariantMeshToXmlConverter>();
            serviceCollection.AddTransient<TextEditorViewModel<VariantMeshToXmlConverter>>();

            serviceCollection.AddTransient<TextEditorView>();
            serviceCollection.AddTransient<DefaultTextConverter>();
            serviceCollection.AddTransient<TextEditorViewModel<DefaultTextConverter>>();


            serviceCollection.AddScoped<BoneMappingView>();
            serviceCollection.AddScoped<BoneMappingViewModel>();


            serviceCollection.AddScoped<SceneObjectEditor>();
            serviceCollection.AddScoped<AnimationPlayerViewModel>();
            serviceCollection.AddScoped<SceneObjectViewModelBuilder>();
            serviceCollection.AddScoped<EditorHostView>();

            serviceCollection.AddScoped<IEditorHostParameters, EditorHostParameters>();

        }

        public override void RegisterTools(IEditorDatabase factory)
        {
            EditorInfoBuilder
                .Create<TextEditorViewModel<VariantMeshToXmlConverter>, TextEditorView>(EditorEnums.XML_VariantMesh_Editor)
                .AddExtension(".variantmeshdefinition", EditorPriority.High)
                .Build(factory);


            EditorInfoBuilder
                .Create<TextEditorViewModel<DefaultTextConverter>, TextEditorView>(EditorEnums.XML_Editor)
                .AddToToolbar("Text Editor", section: ToolsMenuSection.Misc)
                .AddExtension(".json", EditorPriority.Default)
                .AddExtension(".xml", EditorPriority.Default)
                .AddExtension(".txt", EditorPriority.Default)
                .AddExtension(".wsmodel", EditorPriority.Default)
                .AddExtension(".xml.material", EditorPriority.Default)
                .AddExtension(".anm.meta.xml", EditorPriority.Default)
                .AddExtension(".bmd.xml", EditorPriority.Default)
                .AddExtension(".csv", EditorPriority.Default)
                .AddExtension(".bnk.xml", EditorPriority.Default)
                .AddExtension(".aproj", EditorPriority.Default)
                .AddExtension(".twui.xml", EditorPriority.Default)
                .Build(factory);
        }
    }
}
