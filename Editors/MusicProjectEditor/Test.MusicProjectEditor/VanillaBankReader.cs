using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace Test.MusicProjectEditor
{
    // Shared plumbing for the audio tests that read real game data: opens a shipped .pack through the
    // app's own container loader rather than re-reading the format by hand, so what the tests see is
    // what the editor sees. Only the UI-facing services are stubbed.
    internal static class VanillaBankReader
    {
        /// <summary>The WH3 data folder the game-data tests read, from WH3_DATA as in the other test
        /// projects; null when it isn't set, and the tests are skipped.</summary>
        public static string? DataDirectory => Environment.GetEnvironmentVariable("WH3_DATA");

        public static bool HasInstall => DataDirectory != null && Directory.Exists(DataDirectory);

        /// <summary>Skips, rather than errors, a run on a machine without the game data or the other
        /// files it needs, saying what to set.</summary>
        public static string RequireInstall(params string[] files)
        {
            if (!HasInstall)
                Assert.Ignore("Set WH3_DATA to the WH3 data folder to run this.");

            foreach (var file in files.Where(file => !File.Exists(file)))
                Assert.Ignore($"{file} not found.");

            return DataDirectory!;
        }

        /// <summary>A pack in the game's data folder.</summary>
        public static string DataPack(string packName) => Path.Combine(RequireInstall(), packName);

        /// <summary>The audio services with UI stubbed. dataDirectory is the game's data folder, what
        /// Settings stores as the game directory; leave it out when the test loads no game packs.</summary>
        public static ServiceProvider CreateProvider(string? dataDirectory = null)
        {
            var services = new ServiceCollection();
            new Shared.Core.DependencyInjectionContainer().ConfigureServices(services);
            new Editors.Audio.AudioPlugin().ConfigureServices(services);
            new Editors.MusicProjectEditor.MusicProjectEditorPlugin().ConfigureServices(services);

            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowWaitCursor()).Returns(new Mock<IWaitCursor>().Object);
            services.AddSingleton(dialogs.Object);
            services.AddSingleton<IFileSystemAccess, FileSystemAccess>();

            var provider = services.BuildServiceProvider();

            var settings = provider.GetRequiredService<ApplicationSettingsService>();
            settings.CurrentSettings.CurrentGame = GameTypeEnum.Warhammer3;
            settings.CurrentSettings.GameDirectories.Clear();
            if (dataDirectory != null)
                settings.CurrentSettings.GameDirectories.Add(new ApplicationSettings.GamePathPair(GameTypeEnum.Warhammer3, dataDirectory));

            // The tests often open a mod pack on its own. With this on, the service refuses it and puts
            // up a modal message box from inside the test run, and the test sees an empty pack.
            provider.GetRequiredService<IPackFileService>().EnforceGameFilesMustBeLoaded = false;

            return provider;
        }

        public static IPackFileContainer OpenPack(ServiceProvider provider, string packPath, bool markAsCa = true)
        {
            var container = provider.GetRequiredService<IPackFileContainerLoader>()
                .CreateFromPackFile(PackFileContainerType.Normal, packPath, true);
            container.IsCaPackFile = markAsCa;
            provider.GetRequiredService<IPackFileService>().AddContainer(container);
            return container;
        }

        /// <summary>Every .bnk in the given pack, as (path, raw bytes).</summary>
        public static List<(string Path, byte[] Bytes)> ReadMusicBanks(string packPath)
        {
            using var provider = CreateProvider(Path.GetDirectoryName(packPath));
            var container = OpenPack(provider, packPath);

            return container.GetAllFiles()
                .Where(x => x.Key.EndsWith(".bnk", StringComparison.OrdinalIgnoreCase))
                .Select(x => (x.Key, x.Value.DataSource.ReadData()))
                .ToList();
        }
    }
}
