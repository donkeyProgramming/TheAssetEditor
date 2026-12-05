using System.IO;
using Editors.Audio.Shared.GameInformation.Warhammer3;
using Editors.Audio.Shared.Storage;
using Shared.Core.Events;
using Shared.Core.Misc;
using Shared.GameFormats.Wwise.Hirc;

namespace Editors.Audio.Reports
{
    public class GenerateDialogueEventAndEventNamePrinterReportCommand(DialogueEventAndEventNamePrinter generator) : IAeCommand
    {
        public void Execute() => generator.Create();
    }

    public class DialogueEventAndEventNamePrinter
    {
        private readonly ILogger _logger = Logging.Create<DialogueEventAndEventNamePrinter>();
        private readonly IAudioRepository _audioRepository;

        public DialogueEventAndEventNamePrinter(IAudioRepository audioRepository)
        {
            _audioRepository = audioRepository;
            _audioRepository.Load(Wh3LanguageInformation.GetAllLanguages());
        }

        public void Create()
        {
            var printer = new DialogueEventAndEventNamePrinter(_audioRepository);
            printer.PrintInfo();
            _audioRepository.Clear();
        }

        public void PrintInfo()
        {
            var itemsToProcess = _audioRepository.HircsById.Values
                .SelectMany(hircs => hircs)
                .Where(item => item is ICAkDialogueEvent or ICAkEvent)
                .ToList();

            foreach (var item in itemsToProcess)
                ProcessItem(item);
        }

        private void ProcessItem(HircItem item)
        {
            var itemName = _audioRepository.GetNameFromId(item.Id);
            _logger.Here().Information(itemName);

            var filePath = $"{DirectoryHelper.ReportsDirectory}\\dialogue_event_and_event_names.txt";
            File.AppendAllText(filePath, itemName + Environment.NewLine);
        }
    }
}
