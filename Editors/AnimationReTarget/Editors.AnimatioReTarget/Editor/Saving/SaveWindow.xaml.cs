using System.Windows;
using GameWorld.Core.Services;
using Shared.Core.ErrorHandling;
using Shared.Core.Misc;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.SelectionListDialog;

namespace Editors.AnimatioReTarget.Editor.Saving
{
    public partial class SaveWindow : Window
    {
        private readonly SaveSettings _settings;
        private readonly IStandardDialogs _standardDialogs;
        private readonly IPackFileDialogs _packFileDialogs;
        private readonly LocalizationManager _loc;
        private readonly ILongRunningTaskRunner _taskRunner;
        private SaveManager _saveManager;

        public SaveWindow(SaveSettings viewModel, IStandardDialogs standardDialogs, IPackFileDialogs packFileDialogs, LocalizationManager localizationManager,
            ILongRunningTaskRunner taskRunner)
        {
            InitializeComponent();
            _settings = viewModel;
            _standardDialogs = standardDialogs;
            _packFileDialogs = packFileDialogs;
            _loc = localizationManager;
            _taskRunner = taskRunner;
            DataContext = viewModel;
        }

        public void Initialize(SaveManager saveManager)
        {
            _saveManager = saveManager;
        }

        private void SaveButtonClick(object sender, RoutedEventArgs e)
        {
            _saveManager.SaveAnimation();
            Close();
        }

        private void CloseButtonClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void BrowseButtonClick(object sender, RoutedEventArgs e)
        {
            var result = _packFileDialogs.DisplayBrowseFolderDialog();
            if (result.Result)
                _settings.BatchTargetFolder = result.Folder;
        }

        private async void BatchButtonClick(object sender, RoutedEventArgs e)
        {
            if (!_saveManager.CanBatchRetarget(out var validationError))
            {
                _standardDialogs.ShowDialogBox(validationError);
                return;
            }

            if (_settings.BatchUseSelectedFolder && string.IsNullOrWhiteSpace(_settings.BatchTargetFolder))
            {
                _standardDialogs.ShowDialogBox(_loc.Get("AnimationReTarget.Batch.Error.TargetFolderRequired"));
                return;
            }

            var candidates = _saveManager.GetBatchCandidates();
            if (candidates.Count == 0)
            {
                _standardDialogs.ShowDialogBox(_loc.Get("AnimationReTarget.Batch.Error.NoCandidates"));
                return;
            }

            var items = candidates.Select(x => new SelectionListViewModel<AnimationReference>.Item()
            {
                IsChecked = new NotifyAttr<bool>(!SaveManager.IsTechAnimation(x)),
                DisplayName = x.ToString(),
                ItemValue = x
            }).ToList();

            var selectionWindow = SelectionListWindow.ShowDialog(_loc.Get("AnimationReTarget.Batch.SelectAnimations"), items);
            if (!selectionWindow.Result)
                return;

            var selected = items.Where(x => x.IsChecked.Value).Select(x => x.ItemValue).ToList();
            if (selected.Count == 0)
            {
                _standardDialogs.ShowDialogBox(_loc.Get("AnimationReTarget.Batch.Error.NoSelection"));
                return;
            }

            var request = new BatchAnimationRetargetRequest(
                selected,
                _settings.BatchUseSelectedFolder ? BatchRetargetPathMode.SelectedFolder : BatchRetargetPathMode.SourcePath,
                _settings.BatchTargetFolder,
                _settings.BatchOverwriteExisting);

            // Cancelling stops the batch between animations; the ones left are listed as not processed
            var status = _loc.Get("AnimationReTarget.Batch.Progress");
            var run = await _taskRunner.RunAsync(_loc.Get("AnimationReTarget.Batch.Title"), (progress, token) =>
                _saveManager.ExecuteBatchAsync(request, new TaskProgressAdapter(progress, status), token));

            if (run.Status == TaskRunStatus.Failed)
                _standardDialogs.ShowExceptionWindow(run.Exception!, _loc.Get("AnimationReTarget.Batch.Error.Failed"));
            else if (run.Value != null)
                ShowBatchResult(run.Value);
        }

        sealed class TaskProgressAdapter(IProgress<TaskProgress> progress, string status) : IProgress<BatchProgress>
        {
            public void Report(BatchProgress value) => progress.Report(new TaskProgress(status, value.CurrentFile, value.Completed, value.Total));
        }

        void ShowBatchResult(BatchAnimationRetargetResult result)
        {
            var items = new ErrorList();
            foreach (var item in result.Items)
            {
                var path = item.OutputPath == null ? item.SourcePath : $"{item.SourcePath} -> {item.OutputPath}";
                switch (item.Status)
                {
                    case BatchAnimationRetargetItemStatus.Success:
                        items.Ok(path, _loc.Get("AnimationReTarget.Batch.Result.Success"));
                        break;
                    case BatchAnimationRetargetItemStatus.Skipped:
                        items.Warning(path, _loc.Get("AnimationReTarget.Batch.Result.Skipped"));
                        break;
                    case BatchAnimationRetargetItemStatus.Failed:
                        items.Error(path, string.Format(_loc.Get("AnimationReTarget.Batch.Result.Failed"), item.ErrorMessage ?? string.Empty));
                        break;
                    case BatchAnimationRetargetItemStatus.NotProcessed:
                        items.Warning(path, _loc.Get("AnimationReTarget.Batch.Result.NotProcessed"));
                        break;
                }
            }

            var title = string.Format(_loc.Get("AnimationReTarget.Batch.Result.Title"),
                result.SuccessCount, result.SkippedCount, result.FailureCount, result.NotProcessedCount);
            _standardDialogs.ShowErrorViewDialog(title, items);
        }
    }
}
