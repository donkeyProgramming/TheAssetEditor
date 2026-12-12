using System.IO;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;

namespace Editors.HelloEditor
{
    /// <summary>Hello > Count Files: counts the files in every loaded pack by extension, behind AE's progress window.</summary>
    public class HelloCountFilesCommand(ILongRunningTaskRunner taskRunner, IPackFileService packFileService, IStandardDialogs dialogs,
        LocalizationManager localization) : IAeCommand
    {
        // A menu item calls Execute on the UI thread and doesn't wait for it, so it's async void, like an event handler
        public async void Execute() => await ExecuteAsync();

        public async Task ExecuteAsync()
        {
            // Read on the UI thread; the work gets only what it needs
            var containers = packFileService.GetAllPackfileContainers();

            var result = await taskRunner.RunAsync(localization.Get("Hello.CountFiles.Title"), (progress, token) =>
            {
                // On a thread-pool thread: no WPF objects here
                var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < containers.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    progress.Report(new TaskProgress(localization.Get("Hello.CountFiles.Status"), containers[i].Name, i, containers.Count));

                    foreach (var path in containers[i].GetAllFiles().Keys)
                    {
                        var extension = Path.GetExtension(path);
                        counts[extension] = counts.GetValueOrDefault(extension) + 1;
                    }
                }

                return Task.FromResult(counts);
            });

            // The runner shows nothing about how the work ended: that's up to the caller
            switch (result.Status)
            {
                case TaskRunStatus.Completed:
                    var top = result.Value!.OrderByDescending(x => x.Value).Take(10).Select(x => $"{(x.Key.Length == 0 ? "-" : x.Key)}: {x.Value}");
                    dialogs.ShowDialogBox(string.Join(Environment.NewLine, top), localization.Get("Hello.CountFiles.Title"));
                    break;
                case TaskRunStatus.Failed:
                    dialogs.ShowExceptionWindow(result.Exception!);
                    break;
                case TaskRunStatus.Cancelled:
                    break;
            }
        }
    }
}
