using System.Threading.Tasks;
using AssetEditor.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Misc;
using Shared.Core.Services;

namespace AssetEditor.ViewModels
{
    /// <summary>One of the folders in %USERPROFILE%\AssetEditor on Settings > Storage: its size, and buttons that open
    /// it and, for one whose contents can go, empty it.</summary>
    public partial class StorageFolderViewModel : ObservableObject
    {
        private readonly ILogger _logger = Logging.Create<StorageFolderViewModel>();
        private readonly Func<IReadOnlyList<string>>? _clear;

        public string Name { get; }
        public string Description { get; }
        public string Path { get; }
        public string? ClearToolTip { get; }
        public bool CanClear => _clear != null;

        [ObservableProperty] private string _size = "…";
        [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ClearCommand))] private bool _isBusy;

        /// <param name="clear">Empties the folder and returns the paths it couldn't delete; null for a folder with no
        /// Clear button.</param>
        public StorageFolderViewModel(string name, string description, string path, string? clearToolTip = null, Func<IReadOnlyList<string>>? clear = null)
        {
            Name = name;
            Description = description;
            Path = path;
            ClearToolTip = clearToolTip;
            _clear = clear;
        }

        public async Task RefreshSizeAsync()
        {
            try
            {
                Size = FormatSize(await Task.Run(() => ApplicationFolderCleaner.FolderSize(Path)));
            }
            catch (Exception e)
            {
                _logger.Here().Warning($"Couldn't measure '{Path}': {e.Message}");
                Size = "?";
            }
        }

        [RelayCommand] private void Open()
        {
            DirectoryHelper.EnsureCreated(Path);
            DirectoryHelper.OpenOrFocusFolder(Path);
        }

        [RelayCommand(CanExecute = nameof(CanRunClear))]
        private async Task Clear()
        {
            IsBusy = true;
            try
            {
                var notDeleted = await Task.Run(_clear!);
                foreach (var path in notDeleted)
                    _logger.Here().Information($"Left '{path}', as it couldn't be deleted");
            }
            finally
            {
                IsBusy = false;
            }
            await RefreshSizeAsync();
        }

        private bool CanRunClear() => CanClear && !IsBusy;

        public static string FormatSize(long bytes)
        {
            const double Kb = 1024, Mb = Kb * 1024, Gb = Mb * 1024;
            return bytes switch
            {
                >= (long)Gb => $"{bytes / Gb:0.0} GB",
                >= (long)Mb => $"{bytes / Mb:0.0} MB",
                >= (long)Kb => $"{bytes / Kb:0} KB",
                _ => $"{bytes} B",
            };
        }
    }
}
