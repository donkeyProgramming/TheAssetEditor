using System.Windows;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs.StandardDialog.LongRunningTask
{
    /// <summary>Runs the work on the thread pool behind a modal <see cref="LongRunningTaskWindow"/>.</summary>
    public class LongRunningTaskRunner : ILongRunningTaskRunner
    {
        public Task<TaskRunResult<T>> RunAsync<T>(string title, Func<IProgress<TaskProgress>, CancellationToken, Task<T>> work, bool canCancel = true)
        {
            return Show(title, canCancel, (progress, token) => LongRunningTaskExecution.RunAsync(work, progress, token));
        }

        public Task<TaskRunResult> RunAsync(string title, Func<IProgress<TaskProgress>, CancellationToken, Task> work, bool canCancel = true)
        {
            return Show(title, canCancel, (progress, token) => LongRunningTaskExecution.RunAsync(work, progress, token));
        }

        static async Task<TResult> Show<TResult>(string title, bool canCancel, Func<LatestTaskProgress, CancellationToken, Task<TResult>> start)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && dispatcher.CheckAccess() == false)
                return await await dispatcher.InvokeAsync(() => Show(title, canCancel, start));

            var progress = new LatestTaskProgress();
            using var cancellation = new CancellationTokenSource();
            var work = start(progress, cancellation.Token);

            // Without an application there's no window to show it in
            if (dispatcher == null)
                return await work;

            var window = new LongRunningTaskWindow(title, canCancel, progress, cancellation, work);
            var owner = FindOwner(window);
            if (owner != null)
                window.Owner = owner;
            else
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;

            // Returns once the work has ended: the window only closes then
            window.ShowDialog();
            return await work;
        }

        // The window the user is looking at, so the progress sits over a dialog that started the work, not behind it
        static Window? FindOwner(Window window)
        {
            var application = Application.Current;
            if (application == null)
                return null;

            var active = application.Windows.OfType<Window>().FirstOrDefault(x => x.IsActive && x != window && x.IsVisible);
            if (active != null)
                return active;

            var main = application.MainWindow;
            return main != null && main != window && main.IsVisible ? main : null;
        }
    }
}
