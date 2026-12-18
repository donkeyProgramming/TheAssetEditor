using Microsoft.Extensions.DependencyInjection;
using Shared.Ui;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;

namespace Shared.UiTest.BaseDialogs.PackFileTree.ContextMenu
{
    [TestFixture]
    internal class PackFileContextMenuRegistrationTests
    {
        [Test]
        public void MainMenu_ListsEachCommandOnce()
        {
            var services = new ServiceCollection();
            new DependencyInjectionContainer().ConfigureServices(services);
            using var provider = services.BuildServiceProvider();

            var registry = provider.GetRequiredService<PackFileContextMenuRegistry>();
            var repeated = registry.Get(ContextMenuType.MainApplication)
                .Where(x => x.Factory == null)
                .GroupBy(x => (x.CommandType, x.Path))
                .Where(x => x.Count() > 1)
                .Select(x => x.Key.CommandType.Name)
                .ToList();

            Assert.That(repeated, Is.Empty);
        }
    }
}
