using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Serialization.CacheDatabase;
using Shared.Core.PackFiles.Utility;

namespace Shared.Core.PackFiles.Models.Containers
{
    internal enum CacheStorageMode
    {
        File,
        InMemory
    }

    internal class CachedPackFileContainer : IPackFileContainerInternal, IDisposable
    {
        private static readonly ILogger _logger = Logging.CreateStatic(typeof(CachedPackFileContainer));
        private const int CurrentSchemaVersion = 10;

        private CacheDbContext _db;
        private readonly DbContextOptions<CacheDbContext> _dbOptions;
        private readonly object _dbLock = new();
        private SqliteConnection? _keepAliveConnection;

        // The files handed out and still in use, by path. Editors, tabs and lookups compare files by reference, so a file
        // has to be the same object each time, as it is in the other containers.
        private readonly ConcurrentDictionary<string, WeakReference<PackFile>> _filesInUse = new();

        // Handed out to every caller until the next Save, so callers must not change them
        private SortedDictionary<string, List<string>>? _filesByFolder;
        private (string Key, List<(string Path, PackFile File)> Files)? _lastSearch;

        public CacheStorageMode StorageMode { get; }
        public string? DbFilePath { get; }
        public string Name { get; set; }
        public bool IsReadOnly { get => true; set { } }
        public bool IsCaPackFile { get; set; } = false;
        public string SystemFilePath { get; set; }
        public PackFileSettings PackFileSettings { get; } = new();
        public PackFileContainerType ContainerType => PackFileContainerType.Database;
        public HashSet<string> SourcePackFilePaths { get; set; } = [];

        // Only a project has any on disk
        public void SaveSettings() { }

        /// <summary>
        /// Creates a file-backed CachedPackFileContainer.
        /// </summary>
        public CachedPackFileContainer(string name, string dbFilePath)
        {
            Name = name;
            SystemFilePath = string.Empty;
            DbFilePath = dbFilePath;
            PackFileSettings.OutputPath = dbFilePath;
            StorageMode = CacheStorageMode.File;
            _dbOptions = new DbContextOptionsBuilder<CacheDbContext>()
                .UseSqlite($"Data Source={dbFilePath};Pooling=False")
                .Options;
            _db = new CacheDbContext(_dbOptions);
            _db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        }

        /// <summary>
        /// Creates an in-memory CachedPackFileContainer.
        /// </summary>
        public CachedPackFileContainer(string name, DbContextOptions<CacheDbContext> dbOptions)
        {
            Name = name;
            SystemFilePath = string.Empty;
            DbFilePath = TryResolveFileDbPath(dbOptions);
            PackFileSettings.OutputPath = DbFilePath;
            StorageMode = DbFilePath == null ? CacheStorageMode.InMemory : CacheStorageMode.File;
            _dbOptions = dbOptions;
            _db = new CacheDbContext(dbOptions);
            _db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        }

        /// <summary>
        /// Saves the contents of a PackFileContainer into this cached container's database.
        /// </summary>
        public void Save(string fingerprint, PackFileContainer source, List<LanguageFile> languageFiles)
        {
            var game = source.PackFileSettings.Game;
            GameInformationDatabase.GetGameById(game);
            var files = source.GetAllFiles().Select(x => new LanguageFile(x.Key, x.Value, null, null)).Concat(languageFiles).ToList();
            foreach (var file in files)
            {
                if (file.File.DataSource is PackedFileSource packed)
                    packed.Parent.EnsureGame(game);
            }
            _logger.Here().Information($"Saving cache for '{source.Name}' with {files.Count} files");

            // An open file can't be deleted
            _db.Database.CloseConnection();

            // Use EF to create the schema
            using (var db = new CacheDbContext(_dbOptions))
            {
                db.Database.EnsureDeleted();
                db.Database.EnsureCreated();
            }

            var (connection, shouldDisposeConnection) = GetSqliteConnection(_dbOptions);
            if (connection.State != System.Data.ConnectionState.Open)
                connection.Open();

            try
            {
                using var transaction = connection.BeginTransaction();

                using (var cmd = connection.CreateCommand())
                {
                    cmd.Transaction = transaction;
                    cmd.CommandText = @"INSERT INTO CacheInfo (SchemaVersion, Fingerprint, ContainerName, SystemFilePath, SourcePackFilePaths, Game)
                                    VALUES ($schemaVersion, $fingerprint, $containerName, $systemFilePath, $sourcePackFilePaths, $game)";
                    cmd.Parameters.AddWithValue("$schemaVersion", CurrentSchemaVersion);
                    cmd.Parameters.AddWithValue("$fingerprint", fingerprint);
                    cmd.Parameters.AddWithValue("$containerName", source.Name);
                    cmd.Parameters.AddWithValue("$systemFilePath", source.SystemFilePath);
                    cmd.Parameters.AddWithValue("$sourcePackFilePaths", string.Join("|", source.SourcePackFilePaths));
                    cmd.Parameters.AddWithValue("$game", source.PackFileSettings.Game.ToString());
                    cmd.ExecuteNonQuery();
                }

                using (var cmd = connection.CreateCommand())
                {
                    cmd.Transaction = transaction;
                    cmd.CommandText = @"INSERT INTO FileList (RelativePath, FileName, Extension, FolderPath, SourcePackFilePath, Offset, Size, IsEncrypted, IsCompressed, CompressionFormat, UncompressedSize, TextLanguage, AudioLanguage)
                                    VALUES ($relativePath, $fileName, $extension, $folderPath, $sourcePackFilePath, $offset, $size, $isEncrypted, $isCompressed, $compressionFormat, $uncompressedSize, $textLanguage, $audioLanguage)";

                    var pRelativePath = cmd.Parameters.Add("$relativePath", SqliteType.Text);
                    var pFileName = cmd.Parameters.Add("$fileName", SqliteType.Text);
                    var pExtension = cmd.Parameters.Add("$extension", SqliteType.Text);
                    var pFolderPath = cmd.Parameters.Add("$folderPath", SqliteType.Text);
                    var pSourcePackFilePath = cmd.Parameters.Add("$sourcePackFilePath", SqliteType.Text);
                    var pOffset = cmd.Parameters.Add("$offset", SqliteType.Integer);
                    var pSize = cmd.Parameters.Add("$size", SqliteType.Integer);
                    var pIsEncrypted = cmd.Parameters.Add("$isEncrypted", SqliteType.Integer);
                    var pIsCompressed = cmd.Parameters.Add("$isCompressed", SqliteType.Integer);
                    var pCompressionFormat = cmd.Parameters.Add("$compressionFormat", SqliteType.Integer);
                    var pUncompressedSize = cmd.Parameters.Add("$uncompressedSize", SqliteType.Integer);
                    var pTextLanguage = cmd.Parameters.Add("$textLanguage", SqliteType.Text);
                    var pAudioLanguage = cmd.Parameters.Add("$audioLanguage", SqliteType.Text);

                    cmd.Prepare();

                    foreach (var (relativePath, packFile, textLanguage, audioLanguage) in files)
                    {
                        if (packFile.DataSource is not PackedFileSource fileSource)
                            continue;

                        var lastSep = relativePath.LastIndexOf(Path.DirectorySeparatorChar);
                        var folderPath = lastSep == -1 ? "" : relativePath.Substring(0, lastSep);

                        pRelativePath.Value = relativePath;
                        pFileName.Value = packFile.Name;
                        pExtension.Value = Path.GetExtension(relativePath).ToLower();
                        pFolderPath.Value = folderPath;
                        pSourcePackFilePath.Value = fileSource.Parent.FilePath;
                        pOffset.Value = fileSource.Offset;
                        pSize.Value = fileSource.Size;
                        pIsEncrypted.Value = fileSource.IsEncrypted ? 1 : 0;
                        pIsCompressed.Value = fileSource.IsCompressed ? 1 : 0;
                        pCompressionFormat.Value = (int)fileSource.CompressionFormat;
                        pUncompressedSize.Value = (long)fileSource.UncompressedSize;
                        pTextLanguage.Value = (object?)textLanguage?.ToString() ?? DBNull.Value;
                        pAudioLanguage.Value = (object?)audioLanguage?.ToString() ?? DBNull.Value;

                        cmd.ExecuteNonQuery();
                    }
                }

                transaction.Commit();
                _logger.Here().Information($"Cache saved successfully for '{source.Name}'");
            }
            finally
            {
                if (shouldDisposeConnection)
                    connection.Dispose();
            }

            // Update this container's metadata from what was saved
            Name = source.Name;
            SystemFilePath = source.SystemFilePath ?? string.Empty;
            SourcePackFilePaths = new HashSet<string>(source.SourcePackFilePaths);
            PackFileSettings.Game = source.PackFileSettings.Game;

            _filesByFolder = null;
            _lastSearch = null;

            // Recreate _db so this instance can be queried after Save()
            _db.Dispose();
            _db = new CacheDbContext(_dbOptions);
            _db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        }

        /// <summary>
        /// Loads a CachedPackFileContainer from a file-backed database.
        /// Returns null if the file doesn't exist, the DB is corrupt, or the fingerprint doesn't match.
        /// </summary>
        public static CachedPackFileContainer? CreateFromFingerPrint(string dbFilePath, string expectedFingerprint)
        {
            if (!File.Exists(dbFilePath))
            {
                _logger.Here().Information($"No cache file found at '{dbFilePath}'");
                return null;
            }

            var dbOptions = new DbContextOptionsBuilder<CacheDbContext>()
                .UseSqlite($"Data Source={dbFilePath};Pooling=False")
                .Options;

            return CreateFromFingerPrint(dbOptions, expectedFingerprint);
        }

        /// <summary>
        /// Loads a CachedPackFileContainer from the given DbContextOptions (file or in-memory).
        /// Returns null if the DB is corrupt or the fingerprint doesn't match.
        /// </summary>
        public static CachedPackFileContainer? CreateFromFingerPrint(DbContextOptions<CacheDbContext> dbOptions, string expectedFingerprint)
        {
            using var db = new CacheDbContext(dbOptions);

            try
            {
                db.Database.EnsureCreated();
            }
            catch (Exception ex)
            {
                _logger.Here().Warning($"Failed to open cache database: {ex.Message}");
                return null;
            }

            CacheInfoEntity? cacheInfo;
            try
            {
                cacheInfo = db.CacheInfo.FirstOrDefault();
            }
            catch (Exception ex)
            {
                _logger.Here().Warning($"Failed to read cache info: {ex.Message}");
                return null;
            }

            if (cacheInfo == null || cacheInfo.SchemaVersion != CurrentSchemaVersion || cacheInfo.Fingerprint != expectedFingerprint)
            {
                _logger.Here().Information($"Cache invalid - schema:{cacheInfo?.SchemaVersion} (expected {CurrentSchemaVersion}), fingerprint match:{cacheInfo?.Fingerprint == expectedFingerprint}");
                return null;
            }

            // The game is saved by name, so a game that no longer exists can't be read as a different one
            if (Enum.TryParse<Game>(cacheInfo.Game, out var game) == false)
            {
                _logger.Here().Information($"Cache invalid - unrecognised game '{cacheInfo.Game}'");
                return null;
            }

            GameInformationDatabase.GetGameById(game);

            var container = new CachedPackFileContainer(cacheInfo.ContainerName, dbOptions)
            {
                SystemFilePath = cacheInfo.SystemFilePath,
            };
            container.PackFileSettings.Game = game;

            // Without this EF opens and closes the cache file again for every query
            container._db.Database.OpenConnection();

            if (!string.IsNullOrEmpty(cacheInfo.SourcePackFilePaths))
            {
                foreach (var path in cacheInfo.SourcePackFilePaths.Split('|'))
                    container.SourcePackFilePaths.Add(path);
            }

            _logger.Here().Information($"Loaded container '{container.Name}' from cache");
            return container;
        }

        private static (SqliteConnection Connection, bool ShouldDisposeConnection) GetSqliteConnection(DbContextOptions<CacheDbContext> dbOptions)
        {
            var relationalOptions = dbOptions.Extensions
                .OfType<RelationalOptionsExtension>()
                .FirstOrDefault();

            if (relationalOptions?.Connection is SqliteConnection sqliteConnection)
                return (sqliteConnection, false);

            var connectionString = relationalOptions?.ConnectionString;
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("Unable to resolve SQLite connection from DbContextOptions.");

            return (new SqliteConnection(connectionString), true);
        }

        private static string? TryResolveFileDbPath(DbContextOptions<CacheDbContext> dbOptions)
        {
            var relationalOptions = dbOptions.Extensions
                .OfType<RelationalOptionsExtension>()
                .FirstOrDefault();

            var connectionString = relationalOptions?.Connection?.ConnectionString ?? relationalOptions?.ConnectionString;
            if (string.IsNullOrWhiteSpace(connectionString))
                return null;

            var builder = new SqliteConnectionStringBuilder(connectionString);
            if (builder.Mode == SqliteOpenMode.Memory)
                return null;
            if (string.Equals(builder.DataSource, ":memory:", StringComparison.OrdinalIgnoreCase))
                return null;

            return string.IsNullOrWhiteSpace(builder.DataSource) ? null : builder.DataSource;
        }

        /// <summary>
        /// Creates a CachedPackFileContainer from a list of file entries. Useful for testing.
        /// </summary>
        public static CachedPackFileContainer CreateFromFileList(
            string containerName,
            (string RelativePath, string FileName, long Offset, long Size, bool IsEncrypted, bool IsCompressed, CompressionFormat CompressionFormat, uint UncompressedSize)[] files,
            bool useInMemoryDb,
            Game game,
            string? dbFilePath = null,
            string systemFilePath = "",
            string? sourcePackFilePath = null)
        {
            var source = PackFileContainer.CreateReadOnlyPackFile(containerName, game, systemFilePath);
            var packParent = new PackedFileSourceParent { FilePath = sourcePackFilePath ?? @"c:\game\data\pack1.pack", Game = game };

            if (sourcePackFilePath != null)
                source.SourcePackFilePaths.Add(sourcePackFilePath);
            else
                source.SourcePackFilePaths.Add(packParent.FilePath);

            foreach (var file in files)
                source.AddOrUpdateFile(file.RelativePath, new PackFile(file.FileName, new PackedFileSource(packParent, file.Offset, file.Size, file.IsEncrypted, file.IsCompressed, file.CompressionFormat, file.UncompressedSize)));

            DbContextOptions<CacheDbContext> dbOptions;
            SqliteConnection? keepAlive = null;
            if (useInMemoryDb)
            {
                var dbName = "CachedContainer_" + Guid.NewGuid().ToString("N");
                var connectionString = new SqliteConnectionStringBuilder
                {
                    DataSource = dbName,
                    Mode = SqliteOpenMode.Memory,
                    Cache = SqliteCacheMode.Shared
                }.ToString();

                // Open a keep-alive connection for shared in-memory SQLite
                keepAlive = new SqliteConnection(connectionString);
                keepAlive.Open();

                dbOptions = new DbContextOptionsBuilder<CacheDbContext>()
                    .UseSqlite(connectionString)
                    .Options;
            }
            else
            {
                dbOptions = new DbContextOptionsBuilder<CacheDbContext>()
                    .UseSqlite($"Data Source={dbFilePath};Pooling=False")
                    .Options;
            }

            var fingerprint = "factory_fp";
            using (var temp = new CachedPackFileContainer(containerName, dbOptions))
            {
                temp.Save(fingerprint, source, []);
            }

            var result = CreateFromFingerPrint(dbOptions, fingerprint)!;
            result._keepAliveConnection = keepAlive;
            return result;
        }

        public void Dispose()
        {
            _db.Dispose();
            _keepAliveConnection?.Dispose();
            _keepAliveConnection = null;
        }

        // The cache has every language's files. Until this is called, only those that every language uses can be found.
        public void UseLanguage(GameLanguageHelper gameLanguageHelper)
        {
            _db.TextLanguage = gameLanguageHelper.TextLanguage.ToString();
            _db.AudioLanguage = gameLanguageHelper.AudioLanguage.ToString();
            SourcePackFilePaths.RemoveWhere(path => gameLanguageHelper.ShouldLoad(path) == false);
        }

        public int GetFileCount()
        {
            lock (_dbLock)
            {
                return _db.Files.Count();
            }
        }

        public PackFile? FindFile(string path)
        {
            var lowerPath = PathNormalization.NormalizeFileName(path);
            CachedFileEntity? entry;
            lock (_dbLock)
            {
                entry = _db.Files.FirstOrDefault(f => f.RelativePath == lowerPath);
            }

            return entry != null ? ToPackFile(entry) : null;
        }

        public bool ContainsFile(string path)
        {
            var lowerPath = PathNormalization.NormalizeFileName(path);
            lock (_dbLock)
            {
                return _db.Files.Any(f => f.RelativePath == lowerPath);
            }
        }

        public string? GetFullPath(PackFile file)
        {
            if (file.DataSource is not PackedFileSource source)
                return null;

            // Names are stored in lowercase. Calling ToLower on the column would stop SQLite from using its index.
            var lowerName = file.Name.ToLower();
            CachedFileEntity? entry;
            lock (_dbLock)
            {
                entry = _db.Files.FirstOrDefault(f =>
                    f.FileName == lowerName &&
                    f.SourcePackFilePath == source.Parent.FilePath &&
                    f.Offset == source.Offset &&
                    f.Size == source.Size &&
                    f.IsEncrypted == source.IsEncrypted &&
                    f.IsCompressed == source.IsCompressed &&
                    f.CompressionFormat == (int)source.CompressionFormat &&
                    f.UncompressedSize == source.UncompressedSize);
            }

            return entry?.RelativePath;
        }

        public List<(string FileName, PackFile Pack)> FindAllWithExtention(string extention)
        {
            extention = extention.ToLower();
            List<CachedFileEntity> entries;
            lock (_dbLock)
            {
                entries = _db.Files
                    .Where(f => f.Extension == extention)
                    .ToList();
            }

            return ToPackFiles(entries);
        }

        public List<(string Path, PackFile File)> SearchFiles(string? textFilter, IReadOnlyList<string>? extensions)
        {
            var key = string.Join('\0', [textFilter, .. extensions ?? []]);
            lock (_dbLock)
            {
                if (_lastSearch?.Key == key)
                    return _lastSearch.Value.Files;

                IQueryable<CachedFileEntity> query = _db.Files;

                if (extensions != null && extensions.Count > 0)
                {
                    var extList = extensions.Select(e => e.ToLowerInvariant()).ToList();
                    query = query.Where(f => extList.Any(ext => f.FileName.Contains(ext)));
                }

                if (!string.IsNullOrWhiteSpace(textFilter))
                {
                    var pattern = $"%{textFilter}%";
                    query = query.Where(f => EF.Functions.Like(f.FileName, pattern));
                }

                var files = ToPackFiles(query.OrderBy(f => f.RelativePath).ToList());
                _lastSearch = (key, files);
                return files;
            }
        }

        public SortedDictionary<string, List<string>> GetAllFilesByFolder()
        {
            var time = Stopwatch.StartNew();
            lock (_dbLock)
            {
                if (_filesByFolder != null)
                    return _filesByFolder;

                var rows = _db.Files
                    .Select(f => new { f.FolderPath, f.FileName })
                    .ToList();

                var sorted = new SortedDictionary<string, List<string>>(StringComparer.InvariantCultureIgnoreCase);
                foreach (var group in rows.GroupBy(f => f.FolderPath))
                {
                    var files = group.Select(f => f.FileName).ToList();
                    PackFileSortHelper.SortFileList(files);
                    sorted[group.Key] = files;
                }

                _logger.Here().Information("Getting all files from cached container took {ElapsedMilliseconds} ms", time.ElapsedMilliseconds);
                _filesByFolder = sorted;
                return sorted;
            }
        }

        public Dictionary<string, PackFile> GetAllFiles()
        {
            var time = Stopwatch.StartNew();
            List<CachedFileEntity> entries;
            lock (_dbLock)
            {
                entries = _db.Files.ToList();
            }
            _logger.Here().Information("Getting all files from cached container took {ElapsedMilliseconds} ms", time.ElapsedMilliseconds);

            var parentCache = new Dictionary<string, PackedFileSourceParent>(StringComparer.OrdinalIgnoreCase);
            var result = new Dictionary<string, PackFile>(entries.Count);

            foreach (var entry in entries)
            {
                if (!parentCache.TryGetValue(entry.SourcePackFilePath, out var parent))
                {
                    parent = new PackedFileSourceParent { FilePath = entry.SourcePackFilePath, Game = PackFileSettings.Game };
                    parentCache[entry.SourcePackFilePath] = parent;
                }

                var source = new PackedFileSource(
                    parent, entry.Offset, entry.Size,
                    entry.IsEncrypted, entry.IsCompressed,
                    (CompressionFormat)entry.CompressionFormat, entry.UncompressedSize);

                // Not remembered: this is every file of the game, and callers only read them
                result[entry.RelativePath] = FindInUse(entry.RelativePath) ?? new PackFile(entry.FileName, source);
            }

            _logger.Here().Information("Getting all files and processing from cached container took {ElapsedMilliseconds} ms", time.ElapsedMilliseconds);

            return result;
        }



        private PackFile? FindInUse(string path) => _filesInUse.TryGetValue(path, out var reference) && reference.TryGetTarget(out var file) ? file : null;

        private PackFile ToPackFile(CachedFileEntity entry)
        {
            lock (_filesInUse)
                return ToPackFileLocked(entry);
        }

        // One lock for the whole list: a search can return most of the game
        private List<(string Path, PackFile File)> ToPackFiles(List<CachedFileEntity> entries)
        {
            lock (_filesInUse)
                return entries.Select(e => (e.RelativePath, ToPackFileLocked(e))).ToList();
        }

        private PackFile ToPackFileLocked(CachedFileEntity entry)
        {
            if (FindInUse(entry.RelativePath) is { } inUse)
                return inUse;

            var file = CreatePackFile(entry);
            _filesInUse[entry.RelativePath] = new WeakReference<PackFile>(file);
            if (_filesInUse.Count > _pruneInUseAt)
                PruneFilesNoLongerInUse();
            return file;
        }

        // A search hands out a file for each result, and most are dropped soon after; without this every file the game
        // ever returned would keep an entry. The limit doubles with what is still alive, so pruning stays rare.
        private const int MinPruneInUseAt = 4096;
        private int _pruneInUseAt = MinPruneInUseAt;

        private void PruneFilesNoLongerInUse()
        {
            foreach (var (path, reference) in _filesInUse)
            {
                if (!reference.TryGetTarget(out _))
                    _filesInUse.TryRemove(path, out _);
            }
            _pruneInUseAt = Math.Max(MinPruneInUseAt, _filesInUse.Count * 2);
        }

        private PackFile CreatePackFile(CachedFileEntity entry)
        {
            var parent = new PackedFileSourceParent { FilePath = entry.SourcePackFilePath, Game = PackFileSettings.Game };
            var source = new PackedFileSource(
                parent, entry.Offset, entry.Size,
                entry.IsEncrypted, entry.IsCompressed,
                (CompressionFormat)entry.CompressionFormat, entry.UncompressedSize);
            return new PackFile(entry.FileName, source);
        }
    }
}
