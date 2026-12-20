using CommunityToolkit.Diagnostics;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Shared.Core.PackFiles.Models.Containers
{
    /// <summary>A pack being edited. Underneath it is a project in a folder AssetEditor keeps, which the pack was unpacked
    /// into and which each save builds the pack from, so its files are edited, undone and saved as a project's are. To the
    /// rest of AssetEditor it is the pack: its path is the pack's, and it is shown as one. Closing it keeps the folder for
    /// the next time the pack is opened, unless it has changes the user chose not to save or was never saved.</summary>
    public class PackEditingContainer : SystemFolderContainer
    {
        private readonly PackEditingFolder _folder;
        private string? _packPath;
        // The pack as AssetEditor last read or wrote it, to notice another program changing it
        private PackFileStamp? _packStamp;
        private readonly PackExportService _packExportService;
        private bool _isDisposed;

        /// <param name="packPath">Null for a new pack, which the first save asks where to put.</param>
        public PackEditingContainer(PackEditingFolder folder, string name, string? packPath, PackFileStamp? packStamp, Game game, IFileSystemAccess fileSystemAccess, PackExportService packExportService)
            : base(folder.ProjectFilePath, game, fileSystemAccess)
        {
            _folder = folder;
            // The project file can have another name, when the pack has a file with the pack's name for a project file
            Name = name;
            _packPath = packPath;
            _packStamp = packStamp;
            _packExportService = packExportService;
            _folder.WriteRecord(_packPath, _packStamp);
        }

        public override string? SystemFilePath => _packPath;
        /// <summary>The pack's files that weren't unpacked when it was last opened or reloaded, because a folder can't hold
        /// them as they are in the pack. Saving removes them from the pack.</summary>
        public IReadOnlyList<string> LeftOutPaths { get; internal set; } = [];
        public override PackFileContainerType ContainerType => PackFileContainerType.Normal;
        internal bool IsDisposed => _isDisposed;

        internal bool HasChangedOnDisk() => _packPath != null && PackFileStamp.Read(_packPath) != _packStamp;

        internal bool HasUnsavedChanges() => GetChangedPaths().Count > 0;

        public override void SaveToDisk(string path, bool createBackup, GameInformation gameInformation)
        {
            // Writing over a pack another program changed would lose that program's changes. Saving it somewhere else is safe,
            // as the files are read from the folder.
            if (_packPath != null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(_packPath), StringComparison.OrdinalIgnoreCase) && HasChangedOnDisk())
                throw new IOException($"'{Path.GetFileName(path)}' was changed on disk by another program since AssetEditor last read or saved it, so saving over it would lose that program's changes. Right-click the pack and choose \"Reload from disk\" to pick up the changes, or save it somewhere else with Save As.");

            base.SaveToDisk(path, createBackup, gameInformation);
            _packPath = path;
            _packStamp = PackFileStamp.Read(path);
            _folder.WriteRecord(_packPath, _packStamp);
            Name = Path.GetFileNameWithoutExtension(path);
        }

        /// <summary>Unpacks the pack into the folder again after another program changed it. The files changed since the
        /// last save are kept as they are, renamed ones included, and still count as changed. Files deleted or renamed
        /// since then are back from the pack under their old paths. Files the folder can't hold, beside the ones kept, are
        /// left out (<see cref="LeftOutPaths"/>). Returns the files kept.</summary>
        internal List<PackFile> ReloadFromPack(Game game)
        {
            Guard.IsNotNullOrWhiteSpace(_packPath, "Only a pack opened from disk can be reloaded");
            var gameInformation = GameInformationDatabase.GetGameById(game);
            GameInformationDatabase.ValidateGame(gameInformation, PackFileSettings.Game);

            var packStamp = PackFileStamp.Read(_packPath);
            var duplicates = new RecordingDuplicateFileResolver();
            PackFileContainer pack;
            using (var stream = File.OpenRead(_packPath))
            using (var reader = new BinaryReader(stream, System.Text.Encoding.ASCII))
                pack = PackFileSerializerLoader.Load(_packPath, stream.Length, reader, duplicates, gameInformation.Game);
            pack.TrackChangesOnDisk();

            var reason = pack.WhyCannotBeSaved();
            if (reason == null && duplicates.Duplicates.Count > 0)
                reason = $"it now lists {duplicates.Duplicates.Count} file path(s) more than once (e.g. '{duplicates.Duplicates[0]}')";
            if (reason != null)
                throw new InvalidDataException($"AssetEditor can't edit '{Name}' any more, because {reason}. Close it and open it again to look at it read-only.");

            var keptPaths = GetChangedPaths().Where(ContainsFile).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var packFiles = pack.GetAllFiles()
                .Where(x => keptPaths.Contains(x.Key) == false)
                .ToDictionary(x => x.Key, x => x.Value);

            // The files kept are already in the folder, so it is the pack's that make way
            var leftOut = PackExportService.FindPathsFolderCantHold(FolderPath, packFiles.Keys.Concat(keptPaths).ToList())
                .Where(x => keptPaths.Contains(x) == false)
                .ToList();
            leftOut.AddRange(packFiles.Keys.Where(IsOwnProjectFile));
            foreach (var leftOutPath in leftOut)
                packFiles.Remove(leftOutPath);

            DeleteFilesNotIn(packFiles.Keys.Concat(keptPaths).ToHashSet(StringComparer.OrdinalIgnoreCase));
            _packExportService.Unpack(packFiles, FolderPath);
            TakeUnpackedFiles(packFiles.Keys, keptPaths);

            ProjectFile.CopyTypeAndDependencies(pack);
            SaveSettings();
            _packStamp = packStamp;
            _folder.WriteRecord(_packPath, _packStamp);
            LeftOutPaths = leftOut;

            return keptPaths.Select(x => FindFile(x)!).ToList();
        }

        public override void Dispose()
        {
            if (_isDisposed)
                return;
            _isDisposed = true;

            // Closing with unsaved changes means the user chose not to save them, so the folder goes, as it would no longer
            // match the pack
            var shouldDeleteFolder = _packPath == null || HasUnsavedChanges();
            base.Dispose();
            if (shouldDeleteFolder)
                _folder.Delete();
            else
                _folder.Dispose();
        }
    }
}
