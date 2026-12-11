using Shared.Core.Services;

namespace Shared.CoreTest.Services
{
    public class LongRunningTaskExecutionTests
    {
        static readonly IProgress<TaskProgress> NoProgress = new LatestTaskProgress();

        [Test]
        public async Task Work_that_returns_is_completed_with_its_value()
        {
            var result = await LongRunningTaskExecution.RunAsync((_, _) => Task.FromResult(42), NoProgress, CancellationToken.None);

            Assert.That(result.Status, Is.EqualTo(TaskRunStatus.Completed));
            Assert.That(result.Value, Is.EqualTo(42));
            Assert.That(result.Exception, Is.Null);
        }

        [Test]
        public async Task Work_runs_on_the_thread_pool()
        {
            var result = await LongRunningTaskExecution.RunAsync((_, _) => Task.FromResult(Thread.CurrentThread.IsThreadPoolThread), NoProgress, CancellationToken.None);

            Assert.That(result.Value, Is.True);
        }

        [Test]
        public async Task Work_that_throws_is_failed_with_the_exception_and_nothing_thrown()
        {
            var thrown = new InvalidDataException("bad file");
            var result = await LongRunningTaskExecution.RunAsync(async (_, _) => { await Task.Yield(); throw thrown; }, NoProgress, CancellationToken.None);

            Assert.That(result.Status, Is.EqualTo(TaskRunStatus.Failed));
            Assert.That(result.Exception, Is.SameAs(thrown));
        }

        [Test]
        public async Task Work_that_stops_for_the_cancel_is_cancelled()
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var result = await LongRunningTaskExecution.RunAsync<int>((_, token) => { token.ThrowIfCancellationRequested(); return Task.FromResult(1); },
                NoProgress, cancellation.Token);

            Assert.That(result.Status, Is.EqualTo(TaskRunStatus.Cancelled));
            Assert.That(result.Value, Is.EqualTo(0));
        }

        [Test]
        public async Task Work_that_finishes_despite_the_cancel_is_completed()
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var result = await LongRunningTaskExecution.RunAsync((_, _) => Task.FromResult(7), NoProgress, cancellation.Token);

            Assert.That(result.Status, Is.EqualTo(TaskRunStatus.Completed));
            Assert.That(result.Value, Is.EqualTo(7));
        }

        [Test]
        public async Task A_cancellation_nobody_asked_for_is_a_failure()
        {
            // The work's own timeout, say, not the user's Cancel
            var result = await LongRunningTaskExecution.RunAsync(async (_, _) => { await Task.Yield(); throw new OperationCanceledException(); }, NoProgress, CancellationToken.None);

            Assert.That(result.Status, Is.EqualTo(TaskRunStatus.Failed));
            Assert.That(result.Exception, Is.TypeOf<OperationCanceledException>());
        }

        [Test]
        public async Task Work_without_a_value_reports_how_it_ended()
        {
            var ran = false;
            var completed = await LongRunningTaskExecution.RunAsync((_, _) => { ran = true; return Task.CompletedTask; }, NoProgress, CancellationToken.None);
            var failed = await LongRunningTaskExecution.RunAsync((_, _) => Task.FromException(new IOException()), NoProgress, CancellationToken.None);

            Assert.That(ran, Is.True);
            Assert.That(completed.Status, Is.EqualTo(TaskRunStatus.Completed));
            Assert.That(failed.Status, Is.EqualTo(TaskRunStatus.Failed));
            Assert.That(failed.Exception, Is.TypeOf<IOException>());
        }

        [Test]
        public async Task The_work_gets_the_progress_it_was_given()
        {
            var progress = new LatestTaskProgress();
            await LongRunningTaskExecution.RunAsync((p, _) => { p.Report(new TaskProgress("Reading", "a.pack", 1, 3)); return Task.CompletedTask; },
                progress, CancellationToken.None);

            Assert.That(progress.TakeLatest(), Is.EqualTo(new TaskProgress("Reading", "a.pack", 1, 3)));
        }

        [Test]
        public void LatestTaskProgress_keeps_only_the_newest_report_until_taken()
        {
            var progress = new LatestTaskProgress();
            Assert.That(progress.TakeLatest(), Is.Null);

            progress.Report(new TaskProgress("one"));
            progress.Report(new TaskProgress("two"));

            Assert.That(progress.TakeLatest()?.Status, Is.EqualTo("two"));
            Assert.That(progress.TakeLatest(), Is.Null);
        }
    }
}
