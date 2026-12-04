using System.IO;
using Editors.Audio.Shared.GameInformation.Warhammer3;
using Editors.Audio.Shared.Storage;
using Shared.Core.Events;
using Shared.Core.Misc;
using Shared.GameFormats.Wwise.Enums;
using Shared.GameFormats.Wwise.Hirc;

namespace Editors.Audio.Reports
{
    public class GenerateDialogueEventInfoPrinterReportCommand(DialogueEventInfoPrinter generator) : IAeCommand
    {
        public void Execute() => generator.Create();
    }

    public class DialogueEventInfoPrinter
    {
        private readonly ILogger _logger = Logging.Create<DialogueEventInfoPrinter>();
        private readonly IAudioRepository _audioRepository;

        public DialogueEventInfoPrinter(IAudioRepository audioRepository)
        {
            _audioRepository = audioRepository;
            _audioRepository.Load(Wh3LanguageInformation.GetAllLanguages());
        }

        public void Create()
        {
            var printer = new DialogueEventInfoPrinter(_audioRepository);
            printer.PrintDialogueEventInfo();
            _audioRepository.Clear();
        }

        public void PrintDialogueEventInfo()
        {
            var dialogueEvents = _audioRepository.GetHircs(AkBkHircType.Dialogue_Event).OfType<ICAkDialogueEvent>();
            foreach (var dialogueEvent in dialogueEvents)
                PrintDialogueEventInfo(dialogueEvent);
        }

        private void PrintDialogueEventInfo(ICAkDialogueEvent dialogueEvent)
        {
            var hircItem = dialogueEvent as HircItem;

            var stateGroups = dialogueEvent.Arguments
                .Select(argument => _audioRepository.GetNameFromId(argument.GroupId))
                .ToList();

            var stateGroupsJoined = string.Join(", ", stateGroups);

            var info = $"{_audioRepository.GetNameFromId(hircItem.Id)} : {stateGroupsJoined}";
            _logger.Here().Information(info);

            var filePath = $"{DirectoryHelper.ReportsDirectory}\\dialogue_event_info.txt";
            File.AppendAllText(filePath, info + Environment.NewLine);
        }
    }
}
