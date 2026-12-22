using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Editors.Audio.AudioEditor.Events;
using Editors.Audio.Shared.AudioProject;
using Editors.Audio.Shared.AudioProject.Models;
using Editors.Audio.Shared.GameInformation.Warhammer3;
using Editors.Audio.Shared.Storage;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace Editors.Audio.AudioEditor.Core
{
    public interface IAudioEditorFileService
    {
        PackFile Save(AudioProjectFile audioProject, string filePath);
        /// <summary>Asked before a new project is written to a path: true when the active pack or project has no file there, or
        /// the user agrees to replace it.</summary>
        bool MayCreateAt(string filePath);
        /// <summary>Throws when the file can't be loaded.</summary>
        void Load(PackFile file);
    }

    public class AudioEditorFileService(
        IEventHub eventHub,
        IAudioProjectFileService audioProjectFileService,
        IAudioEditorStateService audioEditorStateService,
        IPackFileService packFileService,
        IFileSaveService fileSaveService,
        IAudioRepository audioRepository,
        IAudioEditorIntegrityService audioEditorIntegrityService,
        ApplicationSettingsService applicationSettingsService,
        IStandardDialogs standardDialogs,
        LocalizationManager localizationManager) : IAudioEditorFileService
    {
        private readonly IEventHub _eventHub = eventHub;
        private readonly IAudioProjectFileService _audioProjectFileService = audioProjectFileService;
        private readonly IAudioEditorStateService _audioEditorStateService = audioEditorStateService;
        private readonly IPackFileService _packFileService = packFileService;
        private readonly IFileSaveService _fileSaveService = fileSaveService;
        private readonly IAudioRepository _audioRepository = audioRepository;
        private readonly IAudioEditorIntegrityService _audioEditorIntegrityService = audioEditorIntegrityService;
        private readonly ApplicationSettingsService _applicationSettingsService = applicationSettingsService;
        private readonly IStandardDialogs _standardDialogs = standardDialogs;
        private readonly LocalizationManager _localizationManager = localizationManager;

        public PackFile Save(AudioProjectFile audioProject, string filePath) => _fileSaveService.Save(filePath, Encoding.UTF8.GetBytes(ToJson(audioProject)), false);

        public bool MayCreateAt(string filePath)
        {
            var activeContainer = _packFileService.GetActiveContainer();
            if (activeContainer == null || _packFileService.FindFile(filePath, activeContainer) == null)
                return true;
            return _standardDialogs.ShowYesNoBox(string.Format(_localizationManager.Get("AudioEditor.ReplaceProject"), filePath), _localizationManager.Get("AudioEditor.ReplaceProject.Title")) == ShowMessageBoxResult.OK;
        }

        /// <summary>The whole model with the saved project's data merged in, as the editor works on it. Saving
        /// (<see cref="ToJson"/>) leaves out the unused parts again.</summary>
        public static AudioProjectFile CreateWorkingProject(AudioProjectFile savedAudioProject, string audioProjectNameWithoutExtension)
        {
            var workingAudioProject = AudioProjectFile.CreateNew(savedAudioProject.Language, audioProjectNameWithoutExtension);
            AudioProjectFileMerger.Merge(workingAudioProject, savedAudioProject, audioProjectNameWithoutExtension, audioProjectNameWithoutExtension);
            return workingAudioProject;
        }

        // The project as it is written to the .aproj, so two of these can be compared to tell whether it has changed.
        public static string ToJson(AudioProjectFile audioProject)
        {
            var options = new JsonSerializerOptions
            {
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                WriteIndented = true
            };
            return JsonSerializer.Serialize(audioProject.Clean(), options);
        }

        public void Load(PackFile file)
        {
            if (file.Name.Contains(' '))
                throw new InvalidOperationException(string.Format(_localizationManager.Get("AudioEditor.SpaceInProjectName"), file.Name));

            var audioProject = _audioProjectFileService.DeserialiseAudioProject(file);
            var fileNameWithoutExtension = Path.GetFileNameWithoutExtension(file.Name);

            // We add the Audio Project name as a suffix to all SoundBank names so if the Audio Project name has changed we need to update them
            _audioEditorIntegrityService.EnsureCorrectSoundBankNames(audioProject, fileNameWithoutExtension);

            var currentGame = _applicationSettingsService.CurrentSettings.CurrentGame;
            if (currentGame != Game.Warhammer3)
                throw new NotImplementedException($"The Audio Editor does not support the selected game.");

            // We create a 'dirty' Audio Project to display the whole model in the Audio Project Explorer rather than
            // just the clean data from the loaded Audio Project as any unused parts are removed when it's saved
            var dirtyAudioProject = CreateWorkingProject(audioProject, fileNameWithoutExtension);

            _audioRepository.Load([audioProject.Language]);

            _audioEditorIntegrityService.CheckDialogueEventInformationIntegrity(Wh3DialogueEventInformation.Information);
            _audioEditorIntegrityService.CheckAudioProjectDialogueEventIntegrity(dirtyAudioProject);
            _audioEditorIntegrityService.CheckAudioProjectWavFilesIntegrity(dirtyAudioProject);
            _audioEditorIntegrityService.CheckAudioProjectDataIntegrity(dirtyAudioProject, fileNameWithoutExtension);

            _audioEditorStateService.StoreAudioProject(dirtyAudioProject);
            _audioEditorStateService.StoreAudioProjectFileName(file.Name);
            _audioEditorStateService.StoreAudioProjectFilePath(_packFileService.GetFullPath(file));

            _eventHub.Publish(new AudioProjectLoadedEvent());
        }
    }
}
