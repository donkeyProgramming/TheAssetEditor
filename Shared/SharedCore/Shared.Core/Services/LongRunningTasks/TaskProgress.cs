namespace Shared.Core.Services
{
    /// <summary>
    /// One progress report from long work: an importer, or a job run through <see cref="ILongRunningTaskRunner"/>.
    /// Total &lt;= 0 means the step has no known length.
    /// </summary>
    public sealed record TaskProgress(
        string Status,
        string? Detail = null,
        long Completed = 0,
        long Total = 0)
    {
        // About a hundred reports over a step, and its last
        public static bool IsReportStep(long completed, long total) => completed == total || completed % Math.Max(1, total / 100) == 0;
    }
}
