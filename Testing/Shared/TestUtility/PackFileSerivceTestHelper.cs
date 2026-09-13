using System.Runtime.CompilerServices;
using Moq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles.Serialization.CacheDatabase;
using Shared.Core.PackFiles.Utility;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.Core.Settings;
using Test.TestingUtility.TestUtility;

[assembly: InternalsVisibleTo("Shared.CoreTest")]
[assembly: InternalsVisibleTo("Shared.UiTest")]
[assembly: InternalsVisibleTo("GameWorld.CoreTest")]
[assembly: InternalsVisibleTo("Test.GltfImportExport")]
[assembly: InternalsVisibleTo("Test.KitbashEditor")]
[assembly: InternalsVisibleTo("Test.VfxEditor")]

namespace Shared.TestUtility
{
    public static class PackFileSerivceTestHelper
    {
        /// <summary>Lets the service open a pack with none of the game's own loaded, which it refuses in the app.</summary>
        public static void AllowPacksWithoutGameFiles(this IPackFileService packFileService) => ((PackFileService)packFileService).EnforceGameFilesMustBeLoaded = false;

        public static IPackFileService Create(string path, GameTypeEnum gameTypeEnum = GameTypeEnum.Warhammer3)
        {
            var pfs = TestPackFileService.Create();
            var loader = new PackFileContainerLoader(new ApplicationSettingsService(gameTypeEnum), new Mock<IStandardDialogs>().Object, new LocalizationManager(), new PackFileContainerCacheHelper(), new FolderSnapshotContainerFactory());
            var container = loader.CreateFromSystemFolder(path);
            container.IsCaPackFile = true;
            pfs.AddContainer(container);

            return pfs;
        }

        public static IPackFileService CreateFromPackFile(string path, GameTypeEnum gameTypeEnum = GameTypeEnum.Warhammer3)
        {
            var pfs = TestPackFileService.Create();
            var loader = new PackFileContainerLoader(new ApplicationSettingsService(gameTypeEnum), new Mock<IStandardDialogs>().Object, new LocalizationManager(), new PackFileContainerCacheHelper(), new FolderSnapshotContainerFactory());
            var container = loader.CreateFromPackFile(PackFileContainerType.Normal, path, loadAsReadOnly: true);
            container.IsCaPackFile = true;
            pfs.AddContainer(container);
            return pfs;
        }

        public static IPackFileService CreateFromFolder(GameTypeEnum selectedGame, string path )
        {
            var pfs = TestPackFileService.Create();
            var loader = new PackFileContainerLoader(new ApplicationSettingsService(selectedGame), new Mock<IStandardDialogs>().Object, new LocalizationManager(), new PackFileContainerCacheHelper(), new FolderSnapshotContainerFactory());

            var container = loader.CreateFromSystemFolder(PathHelper.GetDataFolder(path));
            container.IsCaPackFile = true;
            pfs.AddContainer(container);
            return pfs;
        }
    }

    // PackFileService is internal, so this is too; the test projects that use it are named at the top of the file
    internal static class TestPackFileService
    {
        // The game used for pack I/O fixtures whose assertions are independent of the game.
        public static GameInformation PackGame => GameInformationDatabase.GetGameById(GameTypeEnum.Warhammer3);

        // Without messageDialogs, a message box fails the test
        public static PackFileService Create(IGlobalEventHub? globalEventHub = null, bool enforceGameFilesMustBeLoaded = true, IMessageDialogs? messageDialogs = null) =>
            new(globalEventHub, messageDialogs ?? new FailingMessageDialogs()) { EnforceGameFilesMustBeLoaded = enforceGameFilesMustBeLoaded };
    }

    // Assert.Fail records the failure even when the code under test catches the exception it throws
    public sealed class FailingMessageDialogs : IMessageDialogs
    {
        public void ShowDialogBox(string message, string title) => Assert.Fail($"A message box was shown: {title}: {message}");

        public ShowMessageBoxResult ShowYesNoBox(string message, string title)
        {
            Assert.Fail($"A yes/no box was shown: {title}: {message}");
            return ShowMessageBoxResult.Cancel;
        }

        public IWaitCursor ShowWaitCursor() => new Mock<IWaitCursor>().Object;
    }
}
