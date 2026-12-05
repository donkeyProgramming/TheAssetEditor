using System.Runtime.CompilerServices;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Serialization.CacheDatabase;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Events;
using Shared.Core.Services;
using Shared.Core.Settings;
using Test.TestingUtility.TestUtility;

[assembly: InternalsVisibleTo("Shared.CoreTest")]
[assembly: InternalsVisibleTo("Shared.UiTest")]
[assembly: InternalsVisibleTo("GameWorld.CoreTest")]
[assembly: InternalsVisibleTo("Test.GltfImportExport")]
[assembly: InternalsVisibleTo("Test.VfxEditor")]

namespace Shared.TestUtility
{
    public static class PackFileSerivceTestHelper
    {
        public static IPackFileService Create(string path, GameTypeEnum gameTypeEnum = GameTypeEnum.Warhammer3)
        {
            var pfs = TestPackFileService.Create();
            var loader = new PackFileContainerLoader(new ApplicationSettingsService(gameTypeEnum), new Mock<IStandardDialogs>().Object, new LocalizationManager(), new PackFileContainerCacheHelper(), new SimpleSystemFolderContainerFactory());
            var container = loader.CreateFromSystemFolder(path);
            container.IsCaPackFile = true;
            pfs.AddContainer(container);

            return pfs;
        }

        public static IPackFileService CreateFromPackFile(string path, GameTypeEnum gameTypeEnum = GameTypeEnum.Warhammer3)
        {
            var pfs = TestPackFileService.Create();
            var loader = new PackFileContainerLoader(new ApplicationSettingsService(gameTypeEnum), new Mock<IStandardDialogs>().Object, new LocalizationManager(), new PackFileContainerCacheHelper(), new SimpleSystemFolderContainerFactory());
            var container = loader.CreateFromPackFile(PackFileContainerType.Normal, path, loadAsReadOnly: true);
            container.IsCaPackFile = true;
            pfs.AddContainer(container);
            return pfs;
        }

        public static IPackFileService CreateFromFolder(GameTypeEnum selectedGame, string path )
        {
            var pfs = TestPackFileService.Create();
            var loader = new PackFileContainerLoader(new ApplicationSettingsService(selectedGame), new Mock<IStandardDialogs>().Object, new LocalizationManager(), new PackFileContainerCacheHelper(), new SimpleSystemFolderContainerFactory());

            var container = loader.CreateFromSystemFolder(PathHelper.GetDataFolder(path));
            container.IsCaPackFile = true;
            pfs.AddContainer(container);
            return pfs;
        }
    }

    // PackFileService is internal, so this is too; the test projects that use it are named at the top of the file
    internal static class TestPackFileService
    {
        // A PackFileService whose message boxes fail the test. The default one calls MessageBox.Show, which in a test
        // run opens a modal window nobody can close, so testhost hangs instead of failing
        public static PackFileService Create(IGlobalEventHub? globalEventHub = null, bool enforceGameFilesMustBeLoaded = true) =>
            new(globalEventHub) { MessageBoxProvider = new FailingMessageBox(), EnforceGameFilesMustBeLoaded = enforceGameFilesMustBeLoaded };
    }

    // Assert.Fail records the failure even when the code under test catches the exception it throws
    public sealed class FailingMessageBox : ISimpleMessageBox
    {
        public void ShowDialogBox(string message, string title) => Assert.Fail($"PackFileService showed a message box: {title}: {message}");
    }
}
