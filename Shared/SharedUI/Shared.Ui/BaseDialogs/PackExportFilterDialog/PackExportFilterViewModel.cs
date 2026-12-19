using System.Collections.ObjectModel;
using Shared.Core.Misc;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs.PackExportFilterDialog
{
    public class PackExportFilterViewModel : NotifyPropertyChangedImpl
    {
        public class Entry
        {
            public required string Name { get; init; }
            public required string DisplayName { get; init; }
            public required int FileCount { get; init; }
            public required NotifyAttr<bool> IsChecked { get; init; }
        }

        private readonly PackExportAnalysis _analysis;
        private readonly LocalizationManager _localization;
        private string _totalFilesText = "";
        private int _totalFiles;

        public ObservableCollection<Entry> RootFolders { get; }
        public ObservableCollection<Entry> Extensions { get; }

        public string TotalFilesText { get => _totalFilesText; private set => SetAndNotifyWhenChanged(ref _totalFilesText, value); }
        public bool HasFilesToExport => _totalFiles > 0;

        public PackExportFilterViewModel(PackExportAnalysis analysis, LocalizationManager localization)
        {
            _analysis = analysis;
            _localization = localization;

            RootFolders = new(analysis.RootFolders.Select(x => CreateEntry(x,
                x.Name.Length == 0 ? localization.Get("Dialog.ExportFilter.PackRoot") : x.Name)));
            Extensions = new(analysis.Extensions.Select(x => CreateEntry(x, x.Name)));
            Update();
        }

        public PackExportFilter CreateFilter() => new(_analysis, GetChecked(RootFolders), GetChecked(Extensions));

        public void SetAllRootFolders(bool isChecked) => SetAll(RootFolders, isChecked);
        public void SetAllExtensions(bool isChecked) => SetAll(Extensions, isChecked);

        private Entry CreateEntry(PackExportGroup group, string displayName) => new()
        {
            Name = group.Name,
            DisplayName = displayName,
            FileCount = group.FileCount,
            IsChecked = new NotifyAttr<bool>(true, _ => Update()),
        };

        private void SetAll(ObservableCollection<Entry> entries, bool isChecked)
        {
            foreach (var entry in entries)
                entry.IsChecked.Value = isChecked;
        }

        private static HashSet<string> GetChecked(IEnumerable<Entry> entries) =>
            entries.Where(x => x.IsChecked.Value).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Called while the entries are still being created, before both lists exist
        private void Update()
        {
            if (RootFolders == null || Extensions == null)
                return;

            _totalFiles = _analysis.CountFiles(GetChecked(RootFolders), GetChecked(Extensions));
            TotalFilesText = string.Format(_localization.Get("Dialog.ExportFilter.TotalFiles"), _totalFiles);
            NotifyPropertyChanged(nameof(HasFilesToExport));
        }
    }
}
