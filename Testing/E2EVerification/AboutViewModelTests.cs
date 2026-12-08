using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    public class AboutViewModelTests
    {
        [Test]
        public void License_files_are_beside_the_app_and_the_copyright_line_matches()
        {
            using var runner = new AssetEditorTestRunner();
            var about = runner.ServiceProvider.GetRequiredService<AboutViewModel>();

            Assert.That(AboutViewModel.ThirdPartyNoticesPath, Does.Exist);
            Assert.That(File.ReadAllLines(AboutViewModel.LicensePath), Does.Contain(about.Copyright));
        }
    }
}
