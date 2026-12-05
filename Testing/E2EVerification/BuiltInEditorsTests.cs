using Microsoft.Extensions.DependencyInjection;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    public class BuiltInEditorsTests
    {
        [Test]
        public void The_discovery_list_matches_a_booted_runner()
        {
            using var runner = new AssetEditorTestRunner();
            var registered = runner.ServiceProvider.GetRequiredService<IEditorDatabase>().GetEditorInfos().Where(x => x.ShowInToolsMenu).Select(x => x.Id);

            Assert.That(BuiltInEditors.ToolsMenu(), Is.EquivalentTo(registered));
        }
    }
}
