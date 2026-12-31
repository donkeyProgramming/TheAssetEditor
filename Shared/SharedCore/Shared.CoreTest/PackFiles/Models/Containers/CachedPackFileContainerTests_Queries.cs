using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Serialization.CacheDatabase;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    // The game's cache holds about 750,000 files, so how a lookup is run decides whether it is instant or a visible wait
    internal class CachedPackFileContainerTests_Queries
    {
        private string _dbFilePath;
        private QueryLog _log;
        private CachedPackFileContainer _container;

        [SetUp]
        public void Setup()
        {
            _dbFilePath = Path.Combine(Path.GetTempPath(), $"AssetEditorCacheQueries_{Guid.NewGuid():N}.db");
            using (CachedPackFileContainer.CreateFromFileList("Game", PackFileContainerTests_TestBase.TestFiles, useInMemoryDb: false, Game.Warhammer3, _dbFilePath))
            {
            }

            _log = new QueryLog();
            var dbOptions = new DbContextOptionsBuilder<CacheDbContext>()
                .UseSqlite($"Data Source={_dbFilePath};Pooling=False")
                .AddInterceptors(_log)
                .Options;
            _container = CachedPackFileContainer.CreateFromFingerPrint(dbOptions, "factory_fp")!;
        }

        [TearDown]
        public void TearDown()
        {
            _container.Dispose();
            File.Delete(_dbFilePath);
        }

        [Test]
        public void Lookups_DoNotReopenTheCacheFile()
        {
            var path = PackFileContainerTests_TestBase.TestFiles[0].RelativePath;
            var opened = _log.ConnectionsOpened;

            var file = _container.FindFile(path)!;
            _container.ContainsFile(path);
            _container.GetFullPath(file);

            Assert.That(_log.ConnectionsOpened, Is.EqualTo(opened));
        }

        [Test]
        public void GetFullPath_FindsAFileThroughTheFileNameIndex()
        {
            var path = PackFileContainerTests_TestBase.TestFiles[0].RelativePath;
            var file = _container.FindFile(path)!;

            var fullPath = _container.GetFullPath(new PackFile(file.Name.ToUpper(), file.DataSource));

            Assert.That(fullPath, Is.EqualTo(path.ToLower()));
            Assert.That(_log.QueryPlans.Last(), Does.Contain("INDEX IX_FileList_FileName"));
        }

        [Test]
        public void GetFullPath_FileFromAnotherPack_IsRuledOutThroughTheFileNameIndex()
        {
            var file = _container.FindFile(PackFileContainerTests_TestBase.TestFiles[0].RelativePath)!;
            var source = (PackedFileSource)file.DataSource;
            var modPack = new PackedFileSourceParent { FilePath = @"c:\mods\mod.pack", Game = Game.Warhammer3 };
            var modFile = new PackFile(file.Name, new PackedFileSource(modPack, source.Offset, source.Size, source.IsEncrypted, source.IsCompressed, source.CompressionFormat, source.UncompressedSize));

            Assert.That(_container.GetFullPath(modFile), Is.Null);
            Assert.That(_log.QueryPlans.Last(), Does.Contain("INDEX IX_FileList_FileName"));
        }

        [Test]
        public void GetAllFilesByFolder_ReadsTheCacheOnce()
        {
            var first = _container.GetAllFilesByFolder();
            var queries = _log.QueryPlans.Count;

            Assert.That(_container.GetAllFilesByFolder(), Is.SameAs(first));
            Assert.That(_log.QueryPlans, Has.Count.EqualTo(queries));
        }

        [Test]
        public void SearchFiles_RepeatedSearch_ReadsTheCacheOnce()
        {
            var first = _container.SearchFiles("a", [".txt", ".dds"]);
            var queries = _log.QueryPlans.Count;

            Assert.That(_container.SearchFiles("a", [".txt", ".dds"]), Is.SameAs(first));
            Assert.That(_log.QueryPlans, Has.Count.EqualTo(queries));
        }

        [Test]
        public void SearchFiles_AfterADifferentSearch_ReturnsItsOwnResults()
        {
            var everything = _container.SearchFiles(null, null);
            var name = everything[0].File.Name;

            Assert.That(everything, Has.Count.EqualTo(_container.GetFileCount()));
            Assert.That(_container.SearchFiles(null, [".no_such_extension"]), Is.Empty);
            Assert.That(_container.SearchFiles(name, null).Select(x => x.File.Name), Is.Not.Empty.And.All.Contain(name));
            Assert.That(_container.SearchFiles(null, [name]).Select(x => x.File.Name), Is.Not.Empty.And.All.Contain(name));
            Assert.That(_container.SearchFiles(null, null), Has.Count.EqualTo(everything.Count));
        }

        [Test]
        public void Save_OverALoadedCache_ReplacesTheListings()
        {
            _container.GetAllFilesByFolder();
            _container.SearchFiles(null, null);

            var pack = new PackedFileSourceParent { FilePath = @"c:\game\data\pack2.pack", Game = Game.Warhammer3 };
            var source = PackFileContainer.CreateReadOnlyPackFile("Game", Game.Warhammer3, @"c:\game\data");
            source.AddOrUpdateFile(@"new_folder\new.txt", new PackFile("new.txt", new PackedFileSource(pack, 0, 10, false, false, CompressionFormat.None, 0)));
            _container.Save("second_fp", source, []);

            Assert.That(_container.GetAllFilesByFolder().Keys, Is.EqualTo(new[] { "new_folder" }));
            Assert.That(_container.SearchFiles(null, null).Select(x => x.Path), Is.EqualTo(new[] { @"new_folder\new.txt" }));
        }

        private class QueryLog : IDbCommandInterceptor, IDbConnectionInterceptor
        {
            public List<string> QueryPlans { get; } = [];
            public int ConnectionsOpened { get; private set; }

            public void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => ConnectionsOpened++;

            public InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
            {
                using var explain = command.Connection!.CreateCommand();
                explain.CommandText = "EXPLAIN QUERY PLAN " + command.CommandText;
                foreach (DbParameter parameter in command.Parameters)
                    explain.Parameters.Add(new SqliteParameter(parameter.ParameterName, parameter.Value));

                using var reader = explain.ExecuteReader();
                var steps = new List<string>();
                while (reader.Read())
                    steps.Add(reader.GetString(3));
                QueryPlans.Add(string.Join("; ", steps));
                return result;
            }
        }
    }
}
