using System.IO;
using Editors.Audio.Shared.GameInformation.Warhammer3;
using Editors.Audio.Shared.Storage;
using Shared.GameFormats.Wwise.Enums;
using Shared.GameFormats.Wwise.Hirc;
using Shared.Ui.Common;

namespace Editors.Audio.AudioExplorer
{
    public class ExplorerListSelectionFilter
    {
        private readonly IAudioRepository _audioRepository;

        public FilterCollection<ExplorerListItem> ExplorerList { get; set; }

        public ExplorerListSelectionFilter(IAudioRepository audioRepository, bool searchByActionEvent, bool searchByDialogueEvent, bool searchByHircId, bool searchByVOActor)
        {
            _audioRepository = audioRepository;

            ExplorerList = new FilterCollection<ExplorerListItem>([])
            {
                // Plain text, not a regex: display names contain "(bank.bnk)"
                IsPlainTextFilter = true,
                SearchFilter = (value, _) => MatchesFilter(value, ExplorerList.Filter)
            };

            Refresh(searchByActionEvent, searchByDialogueEvent, searchByHircId, searchByVOActor);
        }

        private static bool MatchesFilter(ExplorerListItem item, string filter)
        {
            if (string.IsNullOrWhiteSpace(filter))
                return true;

            filter = filter.Trim();
            return (item.DisplayName?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false)
                || item.Id.ToString().Contains(filter, StringComparison.Ordinal);
        }

        // Every language has the same events in banks with the same names, so the bank's language is part of its name
        internal static string GetBnkName(string bnkFilePath)
        {
            var bnkName = Path.GetFileName(bnkFilePath);
            var language = Wh3LanguageInformation.GetLanguageFromBnkFilePath(bnkFilePath);
            if (language == Wh3Language.Sfx)
                return bnkName;

            return $@"{Wh3LanguageInformation.GetLanguageAsString(language)}\{bnkName}";
        }

        public void Refresh(bool searchByActionEvent, bool searchByDialogueEvent, bool searchByHircId, bool searchByVOActor)
        {
            var selectedList = new List<ExplorerListItem>();

            if (searchByHircId)
            {
                var hircs = _audioRepository.HircsById.SelectMany(x => x.Value).ToList();

                selectedList = hircs
                    .Select(hirc => new ExplorerListItem
                    {
                        HircItem = hirc,
                        DisplayName = $"{hirc.Id} ({GetBnkName(hirc.BnkFilePath)})",
                        Id = hirc.Id,
                        PackFile = hirc.BnkFilePath,
                        IndexInFile = hirc.ByteIndexInFile
                    })
                    .OrderBy(x => x.Id)
                    .ToList();
            }
            else if (searchByActionEvent || searchByDialogueEvent)
            {
                var hircs = new List<HircItem>();
                if (searchByActionEvent)
                    hircs = _audioRepository.GetHircs(AkBkHircType.Event);
                else if (searchByDialogueEvent)
                    hircs = _audioRepository.GetHircs(AkBkHircType.Dialogue_Event);

                selectedList = hircs
                    .Select(hirc => new ExplorerListItem
                    {
                        HircItem = hirc,
                        DisplayName = $"{_audioRepository.GetNameFromId(hirc.Id)} ({GetBnkName(hirc.BnkFilePath)})",
                        Id = hirc.Id,
                        PackFile = hirc.BnkFilePath,
                        IndexInFile = hirc.ByteIndexInFile
                    })
                    .OrderBy(hirc => hirc.DisplayName)
                    .ToList();
            }
            else if (searchByVOActor)
            {
                var states = _audioRepository.StatesByStateGroup["VO_Actor"];
                selectedList = states
                    .Select(state => new ExplorerListItem
                    {
                        DisplayName = state,
                    })
                    .OrderBy(x => x.DisplayName)
                    .ToList();
            }
            else
            {
                ExplorerList.UpdatePossibleValues([]);
                return;
            }

            ExplorerList.Filter = "";
            ExplorerList.UpdatePossibleValues(selectedList);
        }
    }
}
