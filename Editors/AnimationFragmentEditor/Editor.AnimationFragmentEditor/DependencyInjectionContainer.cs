using CommonControls.Editors.AnimationBatchExporter;
using CommonControls.Editors.AnimationPack;
using CommonControls.Editors.TextEditor;
using Editors.AnimationFragmentEditor.AnimationFilePreviewEditor;
using Editors.AnimationFragmentEditor.AnimationPack.Commands;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.ToolCreation;
using Shared.Ui.Editors.TextEditor;

namespace Editors.AnimationFragmentEditor
{
    public class DependencyInjectionContainer : DependencyContainer
    {
        public DependencyInjectionContainer()
        {
        }

        public override void Register(IServiceCollection services)
        {
            services.AddTransient<CreateEmptyWarhammer3AnimSetFileCommand>();
            services.AddTransient<CreateExampleAnimationDbCommand>();
            services.AddTransient<ExportAnimationSlotCommand>();
            services.AddTransient<RemoveSelectedFileCommand>();
            services.AddTransient<RenameSelectedFileCommand>();

            RegisterAnimPack(services);
            RegisterAnimFileViewer(services);
            RegisterBatchConverter(services);

            RegisterAllAsInterface<IDeveloperConfiguration>(services, ServiceLifetime.Transient);
        }

        public override void RegisterTools(IEditorDatabase database)
        {
            EditorInfoBuilder
                .Create<AnimPackViewModel, AnimationPackView>(EditorEnums.AnimationPack_Editor)
                .AddExtention(".animpack", EditorPriorites.High)
                .AddToToolbar("Animation Pack Editor", section: ToolsMenuSection.Animation)
                .Build(database);

            EditorInfoBuilder
                .Create<TextEditorViewModel<AnimFileToTextConverter>, TextEditorView>(EditorEnums.XML_Anim_Editor)
                .AddExtention(".anim", EditorPriorites.Default)
                .Build(database);

            EditorInfoBuilder
                .Create<TextEditorViewModel<InvMatrixToTextConverter>, TextEditorView>(EditorEnums.XML_InvBoneEditor)
                .AddExtention(".bone_inv_trans_mats", EditorPriorites.Default)
                .Build(database);


            EditorInfoBuilder
                .Create<AnimationBatchExportViewModel, AnimationBatchExportView>(EditorEnums.AnimationBatchExporter_Editor)
                .AddToToolbar("Animation Batch Exporter", section: ToolsMenuSection.Animation)
                .Build(database);
        }

        private static void RegisterAnimFileViewer(IServiceCollection services)
        {
            services.AddTransient<AnimFileToTextConverter>();
            services.AddTransient<TextEditorViewModel<AnimFileToTextConverter>>();

            services.AddTransient<InvMatrixToTextConverter>();
            services.AddTransient<TextEditorViewModel<InvMatrixToTextConverter>>();
        }

        private static void RegisterBatchConverter(IServiceCollection services)
        {
            services.AddTransient<AnimationBatchExportViewModel>();
            services.AddTransient<AnimationBatchExportView>();
        }

        private static void RegisterAnimPack(IServiceCollection services)
        {
            services.AddTransient<AnimationPackView>();
            services.AddTransient<AnimPackViewModel>();
        }
    }
}
