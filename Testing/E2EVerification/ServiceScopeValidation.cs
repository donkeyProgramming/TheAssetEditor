using Shared.Core.Settings;
using Test.TestingUtility.Shared;

namespace Test.E2EVerification
{
    internal class ServiceScopeValidation
    {
        // With scope validation on, building the container throws if a singleton depends on a scoped service
        [Test]
        public void EnsureDependencyInjectionConfigIsValid()
        {
            Assert.DoesNotThrow(() => new AssetEditorTestRunner(GameTypeEnum.Warhammer3, true));
        }
    }
}
