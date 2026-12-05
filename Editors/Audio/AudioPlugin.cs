using Editors.Audio.ContextMenu;
using Editors.Audio.Reports;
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
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;

[assembly: AssetEditorPlugin(typeof(Editors.Audio.AudioPlugin))]

namespace Editors.Audio
{
    /// <summary>The audio plugins' shared library: reads and builds the game's sound banks, .wem files and audio .dat
    /// files, plays and draws sounds, and keeps the game files' audio cache. The Audio Editor, Audio Explorer, Music
    /// Project Editor and Music Script Viewer plugins depend on it. It adds no editor of its own.</summary>
    public class AudioPlugin : AssetEditorPlugin
    {
        public override PluginInfo Info => new("audio", "Audio Library");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            // Waveform Visualiser, used by the Audio Editor, Audio Explorer and Music Project Editor
            serviceCollection.AddScoped<WaveformVisualiserViewModel>();
            serviceCollection.AddSingleton<IWaveformVisualisationCacheService, WaveformVisualisationCacheService>();
            serviceCollection.AddTransient<IWaveformRendererService, WaveformRendererService>();
            serviceCollection.AddTransient<ISoundEngine, SoundEngine>();

            // Audio Project
            serviceCollection.AddScoped<IAudioProjectFileService, AudioProjectFileService>();
            serviceCollection.AddScoped<IAudioEditorIntegrityService, AudioEditorIntegrityService>();
            serviceCollection.AddSingleton<ISoundFactory, SoundFactory>();
            serviceCollection.AddSingleton<IRandomSequenceContainerFactory, RandomSequenceContainerFactory>();
            serviceCollection.AddSingleton<IActionEventFactory, ActionEventFactory>();
            serviceCollection.AddSingleton<IStatePathFactory, StatePathFactory>();
            serviceCollection.AddSingleton<IMusicHierarchyFactory, MusicHierarchyFactory>();
            serviceCollection.AddScoped<IMusicAudioProjectService, MusicAudioProjectService>();
            serviceCollection.AddScoped<IMusicVanillaReferenceService, MusicVanillaReferenceService>();
            serviceCollection.AddScoped<IAmsMusicLayout, AmsMusicLayout>();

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
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar.AddStartupTask<GameFilesAudioCacheStartupTask>();

            registrar.AddMenuItem<GenerateDialogueEventInfoPrinterReportCommand>(MainMenu.Reports, "MenuBar.Reports.DialogueEventsStateGroups", group: "Audio");
            registrar.AddMenuItem<GenerateDialogueEventAndEventNamePrinterReportCommand>(MainMenu.Reports, "MenuBar.Reports.DialogueEventNames", group: "Audio");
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
