using AssetEditor.Services;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.ErrorHandling.Exceptions;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // The exception report names the plugins whose code threw, so a report shows whose code to look at
    public class PluginExceptionInfoTests
    {
        class ThrowingPlugin : AssetEditorPlugin
        {
            public override PluginInfo Info => new("throwing", "Throwing Plugin");
            public override void ConfigureServices(IServiceCollection services) { }
            public override void Register(IPluginRegistrar registrar) { }
        }

        static Exception Thrown(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                return e;
            }
            throw new InvalidOperationException("Nothing was thrown");
        }

        static void ThrowFromThisAssembly() => throw new InvalidOperationException("from the plugin");

        [Test]
        public void The_report_names_the_plugin_whose_code_threw()
        {
            using var runner = new AssetEditorTestRunner([new ThrowingPlugin()]);
            var exception = Thrown(ThrowFromThisAssembly);

            // Core's report keeps the exception for the providers. The test runner doesn't boot the exe's services, so
            // the exe's provider is called here.
            var report = runner.ServiceProvider.GetRequiredService<IExceptionService>().Create(exception);
            Assert.That(report.Exception, Is.SameAs(exception));
            new PluginExceptionInfoProvider(runner.ServiceProvider.GetRequiredService<PluginCatalog>(), runner.ServiceProvider.GetRequiredService<IEditorManager>())
                .HydrateExcetion(report);

            Assert.That(report.PluginsInStackTrace.Select(x => x.Id), Is.EqualTo(new[] { "throwing" }));
            Assert.That(report.PluginsInStackTrace[0].IsBuiltIn, Is.True, "A test's plugins register as built-in");
            Assert.That(report.FolderPlugins, Is.Empty);
        }

        [Test]
        public void Inner_and_aggregated_exceptions_are_searched_and_folder_plugins_match_by_folder()
        {
            var testAssembly = typeof(PluginExceptionInfoTests).Assembly;
            var folder = Path.GetDirectoryName(testAssembly.Location)!;
            var byFolder = new PluginRecord("by-folder", "By Folder", "1.0.0", "0.79.0", PluginSource.Folder, folder, PluginStatus.Loaded);
            var unrelated = new PluginRecord("unrelated", "Unrelated", "1.0.0", null, PluginSource.Folder, @"C:\nowhere", PluginStatus.Loaded) { Assembly = typeof(object).Assembly };

            var inner = Thrown(ThrowFromThisAssembly);
            var wrapped = new AggregateException(new InvalidOperationException("other"), new InvalidOperationException("outer", inner));

            var found = PluginExceptionInfoProvider.FindInStackTraces(wrapped, [unrelated, byFolder]);

            Assert.That(found, Is.EqualTo(new[] { byFolder }));
        }
    }
}
