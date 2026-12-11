using Shared.Core.Services;

namespace Test.TestingUtility.Shared
{
    /// <summary>Stands in for the progress window in tests: runs the work on the calling thread and records each run.
    /// <see cref="AssetEditorTestRunner.TaskRunner"/> is this.</summary>
    public class TestLongRunningTaskRunner : ILongRunningTaskRunner
    {
        public sealed class Run(string title, bool canCancel)
        {
            public string Title { get; } = title;
            public bool CanCancel { get; } = canCancel;
            public List<TaskProgress> Reports { get; } = [];
            public TaskRunResult? Result { get; internal set; }
        }

        private readonly List<Run> _runs = [];

        /// <summary>Every run so far, oldest first.</summary>
        public IReadOnlyList<Run> Runs => _runs;

        /// <summary>Presses Cancel once the work has reported this many times; null never does. 0 presses it before the
        /// work starts.</summary>
        public int? CancelAfterReports { get; set; }

        public async Task<TaskRunResult<T>> RunAsync<T>(string title, Func<IProgress<TaskProgress>, CancellationToken, Task<T>> work, bool canCancel = true)
        {
            var (run, progress, cancellation) = Start(title, canCancel);
            using (cancellation)
            {
                var result = await LongRunningTaskExecution.RunAsync(work, progress, cancellation.Token, onThreadPool: false);
                run.Result = result;
                return result;
            }
        }

        public async Task<TaskRunResult> RunAsync(string title, Func<IProgress<TaskProgress>, CancellationToken, Task> work, bool canCancel = true)
        {
            var (run, progress, cancellation) = Start(title, canCancel);
            using (cancellation)
            {
                var result = await LongRunningTaskExecution.RunAsync(work, progress, cancellation.Token, onThreadPool: false);
                run.Result = result;
                return result;
            }
        }

        (Run, IProgress<TaskProgress>, CancellationTokenSource) Start(string title, bool canCancel)
        {
            var run = new Run(title, canCancel);
            _runs.Add(run);

            var cancellation = new CancellationTokenSource();
            if (canCancel && CancelAfterReports == 0)
                cancellation.Cancel();

            var progress = new RecordingProgress(report =>
            {
                lock (run.Reports)
                    run.Reports.Add(report);
                if (canCancel && CancelAfterReports is int after && run.Reports.Count >= after)
                    cancellation.Cancel();
            });
            return (run, progress, cancellation);
        }

        // Progress<T> posts to the synchronization context; this records on the reporting thread, so a test sees every
        // report as soon as the run ends
        sealed class RecordingProgress(Action<TaskProgress> report) : IProgress<TaskProgress>
        {
            public void Report(TaskProgress value) => report(value);
        }
    }
}
