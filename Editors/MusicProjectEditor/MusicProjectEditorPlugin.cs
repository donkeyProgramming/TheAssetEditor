using Editors.Audio.Shared.AudioProject;
using Editors.MusicProjectEditor.ViewModels;
using Editors.MusicProjectEditor.Views;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Editors.MusicProjectEditor.MusicProject;
using Editors.MusicProjectEditor.MusicProject.Compiler;
using Editors.MusicProjectEditor.MusicProject.Factories;
using Editors.MusicProjectEditor.Wwise.Generators;

[assembly: AssetEditorPlugin(typeof(Editors.MusicProjectEditor.MusicProjectEditorPlugin))]

namespace Editors.MusicProjectEditor
{
    public class MusicProjectEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId MusicProjectEditor = new("MusicProject_Editor");

        public override PluginInfo Info => new("music-project-editor", "Music Project Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddTransient<MusicProjectEditorView>();
            serviceCollection.AddTransient<MusicProjectEditorViewModel>();

            // Music project
            serviceCollection.AddSingleton<IMusicHierarchyFactory, MusicHierarchyFactory>();
            serviceCollection.AddScoped<IMusicAudioProjectService, MusicAudioProjectService>();
            serviceCollection.AddScoped<IMusicVanillaReferenceService, MusicVanillaReferenceService>();
            serviceCollection.AddScoped<IAmsMusicLayout, AmsMusicLayout>();

            // Music project compiler
            serviceCollection.AddScoped<IMusicScriptBuildService, MusicScriptBuildService>();
            serviceCollection.AddScoped<IMusicProjectCompilerService, MusicProjectCompilerService>();
            serviceCollection.AddScoped<IMusicSoundBankGeneratorService, MusicSoundBankGeneratorService>();
            serviceCollection.AddScoped<IMusicSwitchContainerMergeService, MusicSwitchContainerMergeService>();
            serviceCollection.AddScoped<IAmsPulseTrackMergeService, AmsPulseTrackMergeService>();
            serviceCollection.AddScoped<IAmsFragmentMergeService, AmsFragmentMergeService>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<MusicProjectEditorViewModel, MusicProjectEditorView>(MusicProjectEditor, "Music Project Editor")
                .AddExtension(MusicAudioProjectService.FileExtension, EditorPriority.High)
                .AddToToolsMenu(ToolsMenuSection.Audio);
        }
    }
}
