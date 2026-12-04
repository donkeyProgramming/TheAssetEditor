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
using Editors.Audio.AudioExplorer;
using Editors.Audio.AudioProjectConverter;
using Editors.Audio.AudioProjectMerger;
using Editors.Audio.ContextMenu;
using Editors.Audio.Reports;
using Editors.Audio.DialogueEventMerger;
using Editors.Audio.Shared.AudioProject;
using Editors.Audio.Shared.AudioProject.Compiler;
using Editors.Audio.Shared.AudioProject.Factories;
using Editors.Audio.Shared.Dat;
using Editors.Audio.Shared.Storage;
using Editors.Audio.Shared.Storage.CacheDatabase;
using Editors.Audio.Shared.Utilities;
using Editors.Audio.Shared.Wwise;
using Editors.Audio.Shared.Wwise.Generators;
using Editors.Audio.WaveformVisualiser.Presentation;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;

[assembly: AssetEditorPlugin(typeof(Editors.Audio.AudioPlugin))]

namespace Editors.Audio
{
    public class AudioPlugin : AssetEditorPlugin
    {
        public static readonly EditorId AudioEditor = new("Audio_Editor");
        public static readonly EditorId AudioExplorerEditor = new("AudioExplorer_Editor");

        public override PluginInfo Info => new("audio", "Audio Editor and Audio Explorer");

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
            serviceCollection.AddScoped<WaveformVisualiserViewModel>();

            // New Audio Project
            serviceCollection.AddTransient<NewAudioProjectViewModel>();
            serviceCollection.AddTransient<NewAudioProjectWindow>();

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

            // Waveform Visualiser services
            serviceCollection.AddSingleton<IWaveformVisualisationCacheService, WaveformVisualisationCacheService>();
            serviceCollection.AddTransient<IWaveformRendererService, WaveformRendererService>();
            serviceCollection.AddTransient<ISoundEngine, SoundEngine>();

            // Audio Project
            serviceCollection.AddScoped<IAudioProjectFileService, AudioProjectFileService>();
            serviceCollection.AddSingleton<ISoundFactory, SoundFactory>();
            serviceCollection.AddSingleton<IRandomSequenceContainerFactory, RandomSequenceContainerFactory>();
            serviceCollection.AddSingleton<IActionEventFactory, ActionEventFactory>();
            serviceCollection.AddSingleton<IStatePathFactory, StatePathFactory>();
            serviceCollection.AddSingleton<IMusicHierarchyFactory, MusicHierarchyFactory>();
            serviceCollection.AddScoped<IMusicAudioProjectService, MusicAudioProjectService>();
            serviceCollection.AddScoped<IMusicVanillaReferenceService, MusicVanillaReferenceService>();
            serviceCollection.AddScoped<IAmsMusicLayout, AmsMusicLayout>();
            serviceCollection.AddScoped<IActionEventService, ActionEventService>();
            serviceCollection.AddScoped<IDialogueEventService, DialogueEventService>();
            serviceCollection.AddScoped<IStateService, StateService>();

            // Audio Project Compiler
            serviceCollection.AddScoped<IAudioProjectCompilerService, AudioProjectCompilerService>();
            serviceCollection.AddScoped<ISoundBankGeneratorService, SoundBankGeneratorService>();
            serviceCollection.AddScoped<IMusicScriptBuildService, MusicScriptBuildService>();
            serviceCollection.AddScoped<IMusicProjectCompilerService, MusicProjectCompilerService>();
            serviceCollection.AddScoped<IMusicSoundBankGeneratorService, MusicSoundBankGeneratorService>();
            serviceCollection.AddScoped<IWemGeneratorService, WemGeneratorService>();
            serviceCollection.AddScoped<IMusicSwitchContainerMergeService, MusicSwitchContainerMergeService>();
            serviceCollection.AddScoped<IAmsPulseTrackMergeService, AmsPulseTrackMergeService>();
            serviceCollection.AddScoped<IAmsFragmentMergeService, AmsFragmentMergeService>();
            serviceCollection.AddScoped<IDatGeneratorService, DatGeneratorService>();

            // Audio Explorer
            serviceCollection.AddScoped<AudioExplorerViewModel>();

            // Shared audio stuff 
            serviceCollection.AddScoped<IAudioRepository, AudioRepository>();
            serviceCollection.AddScoped<IAudioCacheHelper, AudioCacheHelper>();
            serviceCollection.AddScoped<IMovieAudioResolver, MovieAudioResolver>();
            serviceCollection.AddSingleton<BnkLoader>();
            serviceCollection.AddSingleton<DatLoader>();

            // Reports
            serviceCollection.AddTransient<GenerateDialogueEventInfoPrinterReportCommand>();
            serviceCollection.AddTransient<DialogueEventInfoPrinter>();
            serviceCollection.AddTransient<GenerateDialogueEventAndEventNamePrinterReportCommand>();
            serviceCollection.AddTransient<DialogueEventAndEventNamePrinter>();

            // Context menu
            serviceCollection.AddScoped<ExportCAVp8AsWebMCommand>();
            serviceCollection.AddScoped<ExportCAVp8AsIvfCommand>();
            serviceCollection.AddSingleton<IPackFileContextMenuRegistration, AudioPackFileContextMenuRegistration>();

            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar.AddStartupTask<GameFilesAudioCacheStartupTask>();

            registrar.AddMenuItem<GenerateDialogueEventInfoPrinterReportCommand>(MainMenu.Reports, "MenuBar.Reports.DialogueEventsStateGroups", group: "Audio");
            registrar.AddMenuItem<GenerateDialogueEventAndEventNamePrinterReportCommand>(MainMenu.Reports, "MenuBar.Reports.DialogueEventNames", group: "Audio");

            registrar
                .AddEditor<AudioEditorViewModel, AudioEditorView>(AudioEditor, "Audio Editor")
                .AddToToolsMenu(ToolsMenuSection.Audio);

            registrar
                .AddEditor<AudioExplorerViewModel, AudioExplorerView>(AudioExplorerEditor, "Audio Explorer")
                .AddToToolsMenu(ToolsMenuSection.Audio);
        }
    }

    public class AudioPackFileContextMenuRegistration : IPackFileContextMenuRegistration
    {
        public void Register(PackFileContextMenuRegistry registry)
        {
            registry.RegisterPackFileContextMenuItem<ExportCAVp8AsWebMCommand>(ContextMenuType.MainApplication, path: "Export", priority: 20, ContextMenuCluster.Export);
            registry.RegisterPackFileContextMenuItem<ExportCAVp8AsIvfCommand>(ContextMenuType.MainApplication, path: "Export", priority: 30, ContextMenuCluster.Export);
        }
    }
}
