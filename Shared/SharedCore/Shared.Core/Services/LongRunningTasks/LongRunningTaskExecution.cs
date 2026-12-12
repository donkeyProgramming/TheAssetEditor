namespace Shared.Core.Services
{
    /// <summary>What every <see cref="ILongRunningTaskRunner"/> does with the work, whatever it shows: runs it and turns
    /// how it ended into a result.</summary>
    public static class LongRunningTaskExecution
    {
        /// <param name="onThreadPool">Start the work on a thread-pool thread, as the real runner does, rather than on the
        /// calling thread.</param>
        public static async Task<TaskRunResult<T>> RunAsync<T>(Func<IProgress<TaskProgress>, CancellationToken, Task<T>> work,
            IProgress<TaskProgress> progress, CancellationToken token, bool onThreadPool = true)
        {
            ArgumentNullException.ThrowIfNull(work);
            try
            {
                var value = onThreadPool
                    ? await Task.Run(() => work(progress, token), CancellationToken.None)
                    : await work(progress, token);
                return new TaskRunResult<T>(TaskRunStatus.Completed, value);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return new TaskRunResult<T>(TaskRunStatus.Cancelled);
            }
            catch (Exception e)
            {
                return new TaskRunResult<T>(TaskRunStatus.Failed, exception: e);
            }
        }

        public static async Task<TaskRunResult> RunAsync(Func<IProgress<TaskProgress>, CancellationToken, Task> work,
            IProgress<TaskProgress> progress, CancellationToken token, bool onThreadPool = true)
        {
            ArgumentNullException.ThrowIfNull(work);
            var result = await RunAsync<bool>(async (p, t) => { await work(p, t); return true; }, progress, token, onThreadPool);
            return new TaskRunResult(result.Status, result.Exception);
        }
    }

    /// <summary>Keeps only the latest report, for a window that shows progress a few times a second rather than once
    /// per report. Safe to report to from any thread.</summary>
    public sealed class LatestTaskProgress : IProgress<TaskProgress>
    {
        private TaskProgress? _latest;

        public void Report(TaskProgress value) => Interlocked.Exchange(ref _latest, value);

        /// <summary>The latest report since the last call, or null if there's been none.</summary>
        public TaskProgress? TakeLatest() => Interlocked.Exchange(ref _latest, null);
    }
}
