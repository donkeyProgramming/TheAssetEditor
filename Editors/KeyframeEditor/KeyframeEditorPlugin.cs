using Editors.KeyframeEditor.Commands;
using Editors.Shared.Core.Common.BaseControl;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Editors;
using Shared.Core.Plugins;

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

            serviceCollection.AddTransient<DeleteFrameBoneCommand>();
            serviceCollection.AddTransient<DuplicateFrameBoneCommand>();
            serviceCollection.AddTransient<InterpolateFramesBoneCommand>();
            serviceCollection.AddTransient<InterpolateFramesSelectedBonesBoneCommand>();
            serviceCollection.AddTransient<PasteIntoSelectedBonesInRangeTransformFromClipboardBoneCommand>();
            serviceCollection.AddTransient<PasteIntoSelectedBonesTransformBoneCommand>();
            serviceCollection.AddTransient<PasteIntoSelectedBonesTransformFromClipboardBoneCommand>();
            serviceCollection.AddTransient<PasteWholeInRangeTransformFromClipboardBoneCommand>();
            serviceCollection.AddTransient<PasteWholeTransformBoneCommand>();
            serviceCollection.AddTransient<PasteWholeTransformFromClipboardBoneCommand>();
            serviceCollection.AddTransient<ResetTransformBoneCommand>();
            serviceCollection.AddTransient<SetDurationCommand>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<AnimationKeyframeEditorViewModel, EditorHostView>(KeyframeEditor, "Keyframe Editor")
                .AddToEditorsMenu(EditorsMenuSection.Animation);
        }
    }
}
