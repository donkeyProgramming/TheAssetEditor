namespace Shared.Core.Services
{
    public enum TaskRunStatus
    {
        /// <summary>The work returned.</summary>
        Completed,
        /// <summary>The user pressed Cancel and the work stopped by throwing <see cref="OperationCanceledException"/>.</summary>
        Cancelled,
        /// <summary>The work threw. <see cref="TaskRunResult.Exception"/> says what.</summary>
        Failed,
    }

    /// <summary>How a job run through <see cref="ILongRunningTaskRunner"/> ended.</summary>
    public class TaskRunResult(TaskRunStatus status, Exception? exception = null)
    {
        public TaskRunStatus Status { get; } = status;
        /// <summary>What the work threw, when <see cref="Status"/> is <see cref="TaskRunStatus.Failed"/>.</summary>
        public Exception? Exception { get; } = exception;

        public bool IsCompleted => Status == TaskRunStatus.Completed;
    }

    /// <summary>How a job that returns a value ended. <see cref="Value"/> is only set when it completed.</summary>
    public sealed class TaskRunResult<T>(TaskRunStatus status, T? value = default, Exception? exception = null) : TaskRunResult(status, exception)
    {
        public T? Value { get; } = value;
    }

    /// <summary>
    /// Runs long or batch work off the UI thread while a modal window shows its progress and a Cancel button, so an
    /// editor or plugin doesn't need progress UI of its own.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>Call it from the UI thread. The window is modal: the rest of AE waits until the work ends.</item>
    /// <item>The work runs on a thread-pool thread. Don't touch WPF objects from it; use the dispatcher if you must.</item>
    /// <item>Report through the <see cref="IProgress{T}"/> it's given, from any thread and as often as you like: the
    /// window shows the latest report a few times a second.</item>
    /// <item>Cancel only signals the token, without asking the user anything. The work decides when to stop: throw
    /// <see cref="OperationCanceledException"/> (<c>token.ThrowIfCancellationRequested()</c>) for a
    /// <see cref="TaskRunStatus.Cancelled"/> result. Work that ignores the token, or returns normally after it, ends
    /// <see cref="TaskRunStatus.Completed"/>.</item>
    /// <item>An exception from the work is returned as <see cref="TaskRunStatus.Failed"/>, not thrown and not shown.
    /// The caller decides what the user sees, for example with <see cref="IStandardDialogs.ShowExceptionWindow"/>.</item>
    /// </list>
    /// </remarks>
    public interface ILongRunningTaskRunner
    {
        /// <param name="title">The window's title, already translated.</param>
        /// <param name="canCancel">False hides the Cancel button, for work that can't stop part way.</param>
        Task<TaskRunResult<T>> RunAsync<T>(string title, Func<IProgress<TaskProgress>, CancellationToken, Task<T>> work, bool canCancel = true);

        /// <inheritdoc cref="RunAsync{T}"/>
        Task<TaskRunResult> RunAsync(string title, Func<IProgress<TaskProgress>, CancellationToken, Task> work, bool canCancel = true);
    }
}
