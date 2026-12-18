using Shared.CoreLog;

namespace Shared.CoreTest.Misc
{
    internal class OldLogsTests
    {
        static readonly DateTime Now = new(2026, 12, 17, 12, 0, 0);

        static List<string> Select(int keepDays, string? currentLog, params (string Path, DateTime LastWriteTime)[] logs) =>
            Logging.SelectOldLogs(logs, keepDays, Now, currentLog).ToList();

        [Test]
        public void LogsOlderThanTheLimit_AreSelected()
        {
            var old = Select(30, null,
                (@"C:\Logs\old.log", Now.AddDays(-31)),
                (@"C:\Logs\recent.log", Now.AddDays(-29)),
                (@"C:\Logs\today.log", Now));
            Assert.That(old, Is.EqualTo(new[] { @"C:\Logs\old.log" }));
        }

        [TestCase(0)]
        [TestCase(-5)]
        public void ZeroOrLessDays_KeepsEverything(int keepDays)
        {
            Assert.That(Select(keepDays, null, (@"C:\Logs\ancient.log", Now.AddYears(-3))), Is.Empty);
        }

        [Test]
        public void TheLogThisRunWrites_IsNeverSelected()
        {
            // Its write time can be old when the clock changed, or when this run has written nothing yet
            var old = Select(30, @"C:\LOGS\current.log", (@"C:\Logs\current.log", Now.AddDays(-40)), (@"C:\Logs\other.log", Now.AddDays(-40)));
            Assert.That(old, Is.EqualTo(new[] { @"C:\Logs\other.log" }));
        }
    }
}
