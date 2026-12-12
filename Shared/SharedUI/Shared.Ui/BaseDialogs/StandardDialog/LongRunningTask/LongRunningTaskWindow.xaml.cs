using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Shared.Core.Services;
using Shared.Ui.Common;

namespace Shared.Ui.BaseDialogs.StandardDialog.LongRunningTask
{
    /// <summary>Shows a job's progress while <see cref="LongRunningTaskRunner"/> runs it, and closes itself when the job ends.</summary>
    public partial class LongRunningTaskWindow : Window
    {
        private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(100);

        private readonly LatestTaskProgress _progress;
        private readonly CancellationTokenSource _cancellation;
        private readonly Task _work;
        private readonly DispatcherTimer _timer;
        private bool _workEnded;

        // For the designer and the view tests
        public LongRunningTaskWindow() : this("", true, new LatestTaskProgress(), new CancellationTokenSource(), Task.CompletedTask)
        {
        }

        public LongRunningTaskWindow(string title, bool canCancel, LatestTaskProgress progress, CancellationTokenSource cancellation, Task work)
        {
            InitializeComponent();
            Title = title;
            _progress = progress;
            _cancellation = cancellation;
            _work = work;

            if (canCancel == false)
            {
                CancelButton.IsEnabled = false;
                CancelButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                // Escape cancels, as the button does
                CancelButton.IsCancel = true;
            }

            _timer = new DispatcherTimer(RefreshInterval, DispatcherPriority.Background, (_, _) => ShowLatestProgress(), Dispatcher);
            Loaded += OnLoaded;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            _timer.Start();
            try
            {
                await _work;
            }
            catch
            {
                // The runner reports how the work ended; this window only closes
            }

            _workEnded = true;
            _timer.Stop();
            Dispatcher.BeginInvoke(Close);
        }

        private void ShowLatestProgress()
        {
            var latest = _progress.TakeLatest();
            if (latest == null || _cancellation.IsCancellationRequested)
                return;

            StatusText.Text = latest.Status;
            DetailText.Text = latest.Detail ?? "";
            ProgressBar.IsIndeterminate = latest.Total <= 0;
            ProgressBar.Maximum = Math.Max(1, latest.Total);
            ProgressBar.Value = Math.Clamp(latest.Completed, 0, ProgressBar.Maximum);
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e) => RequestCancel();

        private void RequestCancel()
        {
            if (CancelButton.IsEnabled == false)
                return;

            _cancellation.Cancel();
            CancelButton.IsEnabled = false;
            StatusText.Text = LocExtension.GetText("Dialog.LongRunningTask.Cancelling");
            DetailText.Text = "";
            ProgressBar.IsIndeterminate = true;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // The window stays until the work ends, so the caller always gets its result; closing it asks the work to stop
            if (_workEnded == false)
            {
                e.Cancel = true;
                RequestCancel();
                return;
            }

            base.OnClosing(e);
        }
    }
}
