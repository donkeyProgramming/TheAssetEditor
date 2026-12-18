using AssetEditor.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.ErrorHandling.Exceptions;
using Shared.Core.PackFiles.Models;
using Shared.Core.Plugins;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;

namespace E2EVerification
{
    // What a plugin adds to the pack tree is only used after it registered, so the loader can't turn it away. The main
    // window has the tree in it, so without these the app wouldn't start.
    public class BrokenPluginTests
    {
        class BrokenPlugin(Action<IServiceCollection> configure) : AssetEditorPlugin
        {
            public override PluginInfo Info => new("broken", "Broken");
            public override void ConfigureServices(IServiceCollection services) => configure(services);
            public override void Register(IPluginRegistrar registrar) { }
        }

        class NotRegistered { }

        class ThrowingMenu : IPackFileContextMenuRegistration
        {
            public void Register(PackFileContextMenuRegistry registry) => throw new InvalidOperationException("broken");
        }

        class UnbuildableMenu(NotRegistered missing) : IPackFileContextMenuRegistration
        {
            public void Register(PackFileContextMenuRegistry registry) => missing.ToString();
        }

        class UnbuildableTooltip(NotRegistered missing) : IPackFileTooltipProvider
        {
            public bool CanDescribe(string fullPath) => missing == null;
            public object? GetTooltip(PackFile file, string fullPath) => null;
        }

        static object[] BrokenServices =
        [
            new TestCaseData((Action<IServiceCollection>)(x => x.AddSingleton<IPackFileContextMenuRegistration, ThrowingMenu>())).SetArgDisplayNames("menu that throws"),
            new TestCaseData((Action<IServiceCollection>)(x => x.AddSingleton<IPackFileContextMenuRegistration, UnbuildableMenu>())).SetArgDisplayNames("menu that can't be built"),
            new TestCaseData((Action<IServiceCollection>)(x => x.AddSingleton<IPackFileTooltipProvider, UnbuildableTooltip>())).SetArgDisplayNames("tooltip that can't be built"),
        ];

        [TestCaseSource(nameof(BrokenServices))]
        public void A_plugin_that_breaks_its_part_of_the_pack_tree_doesnt_take_the_tree_with_it(Action<IServiceCollection> configure)
        {
            var services = new DependencyInjectionConfig(null, loadResources: false, plugins: [new BrokenPlugin(configure)]).Build(false);
            using var _ = services as IDisposable;

            Assert.DoesNotThrow(() => services.GetRequiredService<PackFileTreeViewFactory>());
        }

        class ThrowingInformationProvider : IExceptionInformationProvider
        {
            public void HydrateExcetion(ExceptionInformation exceptionInformation) => throw new InvalidOperationException("broken");
        }

        [Test]
        public void A_plugin_that_breaks_the_error_report_doesnt_stop_the_error_from_being_shown()
        {
            var services = new DependencyInjectionConfig(null, loadResources: false, plugins: [new BrokenPlugin(x => x.AddScoped<IExceptionInformationProvider, ThrowingInformationProvider>())]).Build(false);
            using var _ = services as IDisposable;

            var report = services.GetRequiredService<IExceptionService>().Create(new InvalidOperationException("the real error"));

            Assert.That(report.ExceptionInfo.Single().Message, Is.EqualTo("the real error"));
        }
    }
}
