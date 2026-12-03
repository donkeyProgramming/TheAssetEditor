using Serilog;
using Shared.Core.Plugins;
using Shared.CoreLog;

namespace Editors.HelloEditor
{
    /// <summary>Runs on the UI thread once the main window shows. Anything slow belongs on a background task. A task
    /// that throws is logged and the others still run.</summary>
    public class HelloStartupTask(HelloSettings settings) : IStartupTask
    {
        readonly ILogger _logger = Logging.Create<HelloStartupTask>();

        public void Run() => _logger.Information("Hello plugin started: {Greeting}", settings.Greeting);
    }
}
