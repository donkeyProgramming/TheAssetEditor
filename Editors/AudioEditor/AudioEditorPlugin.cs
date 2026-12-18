using Editors.Audio.AudioEditor.Commands.AudioFilesExplorer;
using Editors.Audio.AudioEditor.Commands.AudioProjectEditor;
using Editors.Audio.AudioEditor.Commands.AudioProjectMutation;
using Editors.Audio.AudioEditor.Commands.AudioProjectViewer;
using Editors.Audio.AudioEditor.Commands.Dialogs;
using Editors.Audio.AudioEditor.Core;
using Editors.Audio.AudioEditor.Core.AudioProjectMutation;
using Editors.Audio.AudioEditor.Presentation;
using Editors.Audio.AudioEditor.Presentation.AudioFilesExplorer;
using Editors.Audio.AudioEditor.Presentation.AudioProjectEditor;
using Editors.Audio.AudioEditor.Presentation.AudioProjectEditor.Table;
using Editors.Audio.AudioEditor.Presentation.AudioProjectExplorer;
using Editors.Audio.AudioEditor.Presentation.AudioProjectViewer;
using Editors.Audio.AudioEditor.Presentation.AudioProjectViewer.Table;
using Editors.Audio.AudioEditor.Presentation.NewAudioProject;
using Editors.Audio.AudioEditor.Presentation.Settings;
using Editors.Audio.AudioEditor.Presentation.Shared.Table;
using Editors.Audio.AudioProjectCompiler;
using Editors.Audio.AudioProjectConverter;
using Editors.Audio.AudioProjectMerger;
using Editors.Audio.DialogueEventMerger;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Editors;
using Shared.Core.Plugins;

[assembly: AssetEditorPlugin(typeof(Editors.Audio.AudioEditorPlugin))]

namespace Editors.Audio
{
    public class AudioEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId AudioEditor = new("Audio_Editor");

        public override PluginInfo Info => new("audio-editor", "Audio Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            // Audio Editor stuff
            serviceCollection.AddScoped<IAudioEditorStateService, AudioEditorStateService>();
            serviceCollection.AddScoped<IAudioEditorFileService, AudioEditorFileService>();
            serviceCollection.AddScoped<IAudioEditorIntegrityService, AudioEditorIntegrityService>();
            serviceCollection.AddScoped<IShortcutService, ShortcutService>();

            // Audio Editor View Models
            serviceCollection.AddScoped<AudioEditorViewModel>();
            serviceCollection.AddScoped<AudioProjectExplorerViewModel>();
            serviceCollection.AddScoped<AudioFilesExplorerViewModel>();
            serviceCollection.AddScoped<AudioProjectEditorViewModel>();
            serviceCollection.AddScoped<AudioProjectViewerViewModel>();
            serviceCollection.AddScoped<SettingsViewModel>();

            // New Audio Project
            serviceCollection.AddTransient<NewAudioProjectViewModel>();
            serviceCollection.AddTransient<NewAudioProjectWindow>();

            // Audio Project Compiler
            serviceCollection.AddScoped<IAudioProjectCompilerService, AudioProjectCompilerService>();
            serviceCollection.AddScoped<ISoundBankGeneratorService, SoundBankGeneratorService>();

            // Audio Project Merger
            serviceCollection.AddTransient<AudioProjectMergerViewModel>();
            serviceCollection.AddTransient<AudioProjectMergerWindow>();

            // Dialogue Event Merger
            serviceCollection.AddTransient<DialogueEventMergerViewModel>();
            serviceCollection.AddTransient<DialogueEventMergerWindow>();

            // Audio Project Converter
            serviceCollection.AddTransient<AudioProjectConverterViewModel>();
            serviceCollection.AddTransient<AudioProjectConverterWindow>();

            // Audio Editor Commands
            serviceCollection.AddScoped<OpenAudioProjectConverterWindowCommand>();
            serviceCollection.AddScoped<OpenAudioProjectMergerWindowCommand>();
            serviceCollection.AddScoped<OpenDialogueEventMergerWindowCommand>();
            serviceCollection.AddScoped<OpenMovieFileSelectionWindowCommand>();
            serviceCollection.AddScoped<OpenNewAudioProjectWindowCommand>();
            serviceCollection.AddScoped<AddRowsToViewerCommand>();
            serviceCollection.AddScoped<EditViewerRowsCommand>();
            serviceCollection.AddScoped<RemoveViewerRowsCommand>();
            serviceCollection.AddScoped<PasteViewerRowsCommand>();
            serviceCollection.AddScoped<SetAudioFilesCommand>();
            serviceCollection.AddScoped<IAudioProjectMutationUICommandFactory, AudioProjectMutationUICommandFactory>();
            RegisterAllAsInterface<IAudioProjectMutationUICommand>(serviceCollection, ServiceLifetime.Transient);

            // Audio Project Explorer services
            serviceCollection.AddScoped<IAudioProjectTreeBuilderService, AudioProjectTreeBuilderService>();
            serviceCollection.AddScoped<IAudioProjectTreeFilterService, AudioProjectTreeFilterService>();

            // Audio Files Explorer services
            serviceCollection.AddSingleton<IAudioFilesTreeBuilderService, AudioFilesTreeBuilderService>();
            serviceCollection.AddSingleton<IAudioFilesTreeSearchFilterService, AudioFilesTreeFilterService>();

            // Audio Project Editor table
            serviceCollection.AddScoped<IEditorTableServiceFactory, EditorTableServiceFactory>();
            serviceCollection.AddScoped<IEditorTableService, EditorActionEventTableService>();
            serviceCollection.AddScoped<IEditorTableService, EditorDialogueEventTableService>();
            serviceCollection.AddScoped<IEditorTableService, EditorStateGroupTableService>();

            // Audio Project Viewer services
            serviceCollection.AddScoped<IViewerTableServiceFactory, ViewerTableServiceFactory>();
            serviceCollection.AddScoped<IViewerTableService, ViewerActionEventTableService>();
            serviceCollection.AddScoped<IViewerTableService, ViewerDialogueEventTableService>();
            serviceCollection.AddScoped<IViewerTableService, ViewerStateGroupTableService>();

            // Audio Project mutation
            serviceCollection.AddSingleton<IStatePathFactory, StatePathFactory>();
            serviceCollection.AddScoped<IActionEventService, ActionEventService>();
            serviceCollection.AddScoped<IDialogueEventService, DialogueEventService>();
            serviceCollection.AddScoped<IStateService, StateService>();

            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<AudioEditorViewModel, AudioEditorView>(AudioEditor, "Audio Editor")
                .AddExtension(".aproj", EditorPriority.High)
                .AddToEditorsMenu(EditorsMenuSection.Audio);
        }
    }
}
