using System.Runtime.CompilerServices;
using System.Text;
using Moq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.History;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Serialization.CacheDatabase;
using Shared.Core.PackFiles.Utility;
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
    // PackFileService is internal, so this is too; the test projects that use it are named at the top of the file
    public static class PackFileServiceTestHelper
    {
        public static void AllowPacksWithoutGameFiles(this IPackFileService packFileService) => ((PackFileService)packFileService).EnforceGameFilesMustBeLoaded = false;

        // The format and game satisfy the pack I/O contract for fixtures whose assertions are independent of both.
        private const Game FixtureGame = Game.Warhammer3;

        public static ApplicationSettingsService CreateSettings() => new(FixtureGame);

        public static GameInformation PackGame => GameInformationDatabase.GetGameById(FixtureGame);

        internal static SystemFolderContainer OpenProject(
            string folderPath,
            IFileSystemAccess fileSystem,
            IFileSystemWatcher? watcher = null,
            SynchronizationContext? syncContext = null)
        {
            var projectFilePath = new AssetEditorProjectFileService(fileSystem).Find(folderPath).FirstOrDefault() ?? AssetEditorProjectFileService.GetDefaultPath(folderPath);
            return new(projectFilePath, FixtureGame, fileSystem, watcher, syncContext);
        }

        internal static PackFileContainer CreatePackFile(string name, string? path = null, PackFileVersion? version = null)
        {
            return PackFileContainer.CreatePackFile(name, FixtureGame, path, version);
        }

        internal static PackFileContainer CreateReadOnlyPack(string name, string? path = null)
        {
            var pack = CreatePackFile(name, path);
            pack.IsReadOnly = true;
            return pack;
        }

        internal static PackFileContainer LoadPack(string path, bool trackChanges = true)
        {
            PackFileContainer pack;
            using (var stream = File.OpenRead(path))
            using (var reader = new BinaryReader(stream, Encoding.ASCII))
                pack = PackFileSerializerLoader.Load(path, stream.Length, reader, new CaPackDuplicateFileResolver(), FixtureGame);

            if (trackChanges)
                pack.TrackChangesOnDisk();
            return pack;
        }

        internal static void SavePack(PackFileContainer pack, string path) => pack.SaveToDisk(path, false, PackGame);

        internal static PackFileContainer CreateGamePack(string name, string? path = null) => PackFileContainer.CreateCaPackFile(name, FixtureGame, path);

        // A PackFileService whose message boxes fail the test. The default one calls MessageBox.Show, which in a test
        // run opens a modal window nobody can close, so testhost hangs instead of failing
        internal static PackFileService Create(IGlobalEventHub? globalEventHub = null, bool enforceGameFilesMustBeLoaded = true, ApplicationSettingsService? settingsService = null, IMessageDialogs? messageDialogs = null) =>
            new(globalEventHub, messageDialogs ?? new FailingMessageDialogs(), settingsService ?? CreateSettings()) { EnforceGameFilesMustBeLoaded = enforceGameFilesMustBeLoaded };

        public static FileExplorerHistory CreateHistory(IPackFileService packFileService, IGlobalEventHub? globalEventHub = null, IMessageDialogs? messageDialogs = null) =>
            new(packFileService, globalEventHub ?? new Mock<IGlobalEventHub>().Object, messageDialogs ?? new FailingMessageDialogs());

        // A service with the given folder loaded as a CA pack
        public static IPackFileService CreateFromFolder(string path, Game? game = null) => CreateWithCaPack(game, loader => loader.CreateFromSystemFolder(path));

        // A service with the test data folder of the given name loaded as a CA pack
        public static IPackFileService CreateFromDataFolder(string name, Game? game = null) => CreateFromFolder(PathHelper.GetDataFolder(name), game);

        // A service with the given pack loaded as a read-only CA pack
        public static IPackFileService CreateFromPackFile(string path, Game? game = null) =>
            CreateWithCaPack(game, loader => loader.CreateFromPackFile(PackFileContainerType.Normal, path, loadAsReadOnly: true));

        private static IPackFileService CreateWithCaPack(Game? game, Func<PackFileContainerLoader, IPackFileContainer> load)
        {
            var settings = new ApplicationSettingsService(game ?? FixtureGame);
            var packFileService = Create(settingsService: settings);
            var loader = new PackFileContainerLoader(settings, new Mock<IStandardDialogs>().Object, new LocalizationManager(), new PackFileContainerCacheHelper(), new FolderSnapshotContainerFactory(settings));
            var container = load(loader);
            container.IsCaPackFile = true;
            packFileService.AddContainer(container);
            return packFileService;
        }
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
