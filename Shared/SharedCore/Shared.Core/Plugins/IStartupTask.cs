using Microsoft.Extensions.DependencyInjection;
using Shared.Core.ErrorHandling;

namespace Shared.Core.Plugins
{
    /// <summary>Work that starts once the main window is showing. A plugin adds its own with
    /// <see cref="IPluginRegistrar.AddStartupTask{TTask}"/>. <see cref="Run"/> is called on the UI thread, so anything
    /// slow belongs on a background task. To stop it on exit, make the service it starts <see cref="IDisposable"/>:
    /// the host disposes the service provider when it closes.</summary>
    public interface IStartupTask
    {
        void Run();
    }

    /// <summary>One per <see cref="IPluginRegistrar.AddStartupTask{TTask}"/> call, so the host can resolve each task
    /// on its own and a task that fails to build doesn't stop the others.</summary>
    public sealed record StartupTaskRegistration(Type TaskType);

    public static class StartupTasks
    {
        /// <summary>Runs every registered task in registration order. A task that throws, while being built or
        /// while running, is logged and skipped.</summary>
        /// <returns>The tasks that failed.</returns>
        public static IReadOnlyList<Type> RunAll(IServiceProvider serviceProvider)
        {
            var logger = Logging.CreateStatic(typeof(StartupTasks));
            var failed = new List<Type>();

            foreach (var registration in serviceProvider.GetServices<StartupTaskRegistration>())
            {
                try
                {
                    var task = (IStartupTask)serviceProvider.GetRequiredService(registration.TaskType);
                    task.Run();
                }
                catch (Exception exception)
                {
                    logger.Here().Error(exception, $"Startup task {registration.TaskType.FullName} failed");
                    failed.Add(registration.TaskType);
                }
            }

            return failed;
        }
    }
}
