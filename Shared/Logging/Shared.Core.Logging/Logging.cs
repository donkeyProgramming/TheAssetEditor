using System.Runtime.CompilerServices;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Sinks.SystemConsole.Themes;

namespace Shared.CoreLog
{
    public static class LoggerExtensions
    {
        public static ILogger Here(this ILogger logger,
            [CallerMemberName] string memberName = "",
            [CallerFilePath] string sourceFilePath = "",
            [CallerLineNumber] int sourceLineNumber = 0)
        {
            return logger
                .ForContext("MemberName", memberName)
                .ForContext("FilePath", sourceFilePath)
                .ForContext("LineNumber", sourceLineNumber);
        }
    }

    public class Logging
    {
        public static ILogger Create<T>() => Log.ForContext<T>();
        public static ILogger CreateStatic(Type type) => Log.ForContext(type);

        static bool IsConfigured = false;
        public static string LogName { get; private set; } = string.Empty;

        // The level the log file and the console write from. Settings > Storage's detailed logging lowers it to Debug
        private static readonly LoggingLevelSwitch s_fileLevel = new();

        public static CustomLoggingSink? CustomSink;
        public static void Configure(LogEventLevel logEventLevel, string logDirectory)
        {
            if (IsConfigured)
                return;


            var logDate = DateTime.Now.Year + "_" + DateTime.Now.Month + "_" + DateTime.Now.Day;
            var fileName = logDirectory + "\\" + logDate + ".log";
            fileName = getNextFileName(fileName);
            LogName = fileName;

            var outputTemplate = "[{Timestamp:HH:mm:ss} {Level}] [{ThreadId}] [{ScopeId}] {SourceContext}::{MemberName} : {Message} {Exception}{NewLine}";
            CustomSink = new CustomLoggingSink(logEventLevel, outputTemplate);
            s_fileLevel.MinimumLevel = logEventLevel;

            Log.Logger = new LoggerConfiguration()
                        .MinimumLevel.Debug()
                        .Enrich.FromLogContext()
                        .Enrich.WithThreadId()
                        .WriteTo.File(LogName, outputTemplate: outputTemplate, levelSwitch: s_fileLevel)
                        .WriteTo.Console(outputTemplate: outputTemplate, theme: AnsiConsoleTheme.Literate, levelSwitch: s_fileLevel)
                        .WriteTo.Sink(CustomSink)
                        .CreateLogger();

            IsConfigured = true;
        }

        /// <summary>Changes the level the log file and the console write from, e.g. to Debug for a bug report.</summary>
        public static void SetFileLevel(LogEventLevel level) => s_fileLevel.MinimumLevel = level;

        /// <summary>Deletes the .log files in the folder last written more than <paramref name="keepDays"/> days before
        /// <paramref name="now"/>, except the one this run writes. A file that can't be deleted, such as one another
        /// AssetEditor has open, is left. Returns how many were deleted.</summary>
        public static int DeleteOldLogs(string logDirectory, int keepDays, DateTime now) =>
            DeleteLogs(logDirectory, (logs, currentLog) => SelectOldLogs(logs, keepDays, now, currentLog));

        /// <summary>Deletes every .log file in the folder except the one this run writes. Returns how many were deleted.</summary>
        public static int DeleteAllLogs(string logDirectory) =>
            DeleteLogs(logDirectory, (logs, currentLog) => logs.Select(x => x.Path).Where(x => !string.Equals(x, currentLog, StringComparison.OrdinalIgnoreCase)));

        private static int DeleteLogs(string logDirectory, Func<List<(string Path, DateTime LastWriteTime)>, string?, IEnumerable<string>> select)
        {
            if (!Directory.Exists(logDirectory))
                return 0;

            var logs = new DirectoryInfo(logDirectory).EnumerateFiles("*.log").Select(x => (x.FullName, x.LastWriteTime)).ToList();
            var currentLog = LogName.Length == 0 ? null : Path.GetFullPath(LogName);
            var deleted = 0;
            foreach (var path in select(logs, currentLog))
            {
                try
                {
                    File.Delete(path);
                    deleted++;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return deleted;
        }

        /// <summary>The logs <see cref="DeleteOldLogs"/> deletes: those last written more than <paramref name="keepDays"/>
        /// days before <paramref name="now"/>, except <paramref name="currentLog"/>. None when keepDays is 0 or less.</summary>
        public static IEnumerable<string> SelectOldLogs(IEnumerable<(string Path, DateTime LastWriteTime)> logs, int keepDays, DateTime now, string? currentLog)
        {
            if (keepDays <= 0)
                return [];

            var cutoff = now.AddDays(-keepDays);
            return logs
                .Where(x => x.LastWriteTime < cutoff && !string.Equals(x.Path, currentLog, StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Path);
        }

        private static string getNextFileName(string fileName)
        {
            var extension = Path.GetExtension(fileName);

            var i = 0;
            while (File.Exists(fileName))
            {
                if (i == 0)
                    fileName = fileName.Replace(extension, "(" + ++i + ")" + extension);
                else
                    fileName = fileName.Replace("(" + i + ")" + extension, "(" + ++i + ")" + extension);
            }

            return fileName;
        }
    }
}
