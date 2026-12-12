using System.Data;
using Editors.Audio.AudioEditor.Core;
using Editors.Audio.AudioEditor.Core.AudioProjectMutation;
using Editors.Audio.AudioEditor.Events.AudioProjectViewer.Table;
using Editors.Audio.AudioEditor.Presentation.Shared.Table;
using Editors.Audio.Shared.Storage;
using Shared.Core.Events;
using Shared.Core.Services;

namespace Editors.Audio.AudioEditor.Commands.AudioProjectMutation
{
    public class RemoveDialogueEventCommand(
        IAudioEditorStateService audioEditorStateService,
        IDialogueEventService dialogueEventService,
        IAudioRepository audioRepository,
        IEventHub eventHub,
        IStandardDialogs standardDialogs,
        LocalizationManager localizationManager) : IAudioProjectMutationUICommand
    {
        private readonly IAudioEditorStateService _audioEditorStateService = audioEditorStateService;
        private readonly IDialogueEventService _dialogueEventService = dialogueEventService;
        private readonly IAudioRepository _audioRepository = audioRepository;
        private readonly IEventHub _eventHub = eventHub;
        private readonly IStandardDialogs _standardDialogs = standardDialogs;
        private readonly LocalizationManager _localizationManager = localizationManager;

        public MutationType Action => MutationType.Remove;
        public AudioProjectTreeNodeType NodeType => AudioProjectTreeNodeType.DialogueEvent;

        private DataRow _row = null!;

        public void Configure(DataRow row)
        {
            _row = row;
        }

        public void Execute()
        {
            var dialogueEventNodeName = _audioEditorStateService.SelectedAudioProjectExplorerNode.Name;
            var statePathName = TableHelpers.GetStatePathNameFromRow(_row, _audioRepository, dialogueEventNodeName);
            var result = _dialogueEventService.RemoveStatePath(dialogueEventNodeName, statePathName);
            if (result)
                _eventHub.Publish(new ViewerTableRowRemoveRequestedEvent(_row));
            else
                _standardDialogs.ShowDialogBox(_localizationManager.Get("AudioEditor.IncompleteStatePath"), _localizationManager.Get("Dialog.ErrorTitle"));
        }
    }
}
