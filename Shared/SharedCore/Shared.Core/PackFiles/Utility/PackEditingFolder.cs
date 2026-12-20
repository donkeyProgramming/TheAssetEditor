using System.Text.Json;
using Shared.Core.Misc;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;

namespace Shared.Core.PackFiles.Utility
{
    /// <summary>The folder a pack being edited is unpacked into, under AssetEditor's Temp folder. It is kept when the pack
    /// closes, as a project's folder is, and opening the pack again carries on in it while the pack is as AssetEditor last
    /// read or saved it. A lock file in it keeps any other running AssetEditor from using or deleting it, and a record
    /// beside the project's folder says which pack it is for. Disposing it releases it; <see cref="Delete"/> deletes it.</summary>
    public sealed class PackEditingFolder : IDisposable
    {
        private const string LockFileName = "pack_editing.lock";
        private const string RecordFileName = "pack_editing.json";
        private static readonly ILogger _logger = Logging.CreateStatic(typeof(PackEditingFolder));
        private static readonly JsonSerializerOptions s_recordOptions = new() { WriteIndented = true };

        private readonly string _folderPath;
        private readonly FileStream _lock;

        public static string DefaultRoot => Path.Combine(DirectoryHelper.Temp, "Packs");

        /// <summary>The project's folder, named after the pack.</summary>
        public string ProjectFolderPath { get; }
        public string ProjectFilePath { get; }

        private PackEditingFolder(string folderPath, FileStream lockStream, string projectFilePath)
        {
            _folderPath = folderPath;
            _lock = lockStream;
            ProjectFilePath = projectFilePath;
            ProjectFolderPath = Path.GetDirectoryName(projectFilePath)!;
        }

        /// <summary>Makes an empty folder for <paramref name="packName"/> in <paramref name="root"/>, whose project file
        /// will be named <paramref name="projectName"/>.</summary>
        public static PackEditingFolder Create(string root, string packName, string projectName)
        {
            // A kept folder can have the same name, so another is picked until it is new
            var folderPath = NewFolderPath(root);
            while (Directory.Exists(folderPath))
                folderPath = NewFolderPath(root);
            Directory.CreateDirectory(folderPath);

            // The lock file is outside the project's folder, so it isn't one of the project's files
            var lockStream = new FileStream(Path.Combine(folderPath, LockFileName), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            var folder = new PackEditingFolder(folderPath, lockStream, Path.Combine(folderPath, packName, projectName + AssetEditorProjectFile.Extension));
            Directory.CreateDirectory(folder.ProjectFolderPath);
            return folder;
        }

        /// <summary>The folder in <paramref name="root"/> kept for the pack at <paramref name="packPath"/>, if the pack is
        /// still as <paramref name="packStamp"/> says and no running AssetEditor is using the folder. A kept folder for the
        /// pack that no longer matches it is deleted, so the pack is unpacked again.</summary>
        public static PackEditingFolder? FindKept(string root, string packPath, PackFileStamp packStamp)
        {
            if (Directory.Exists(root) == false)
                return null;

            foreach (var folderPath in Directory.EnumerateDirectories(root))
            {
                var record = ReadRecord(folderPath);
                if (record == null || record.PackPath == null || string.Equals(Path.GetFullPath(record.PackPath), Path.GetFullPath(packPath), StringComparison.OrdinalIgnoreCase) == false)
                    continue;

                var lockStream = TryLock(folderPath);
                if (lockStream == null)
                    continue;

                var projectFilePath = Path.Combine(folderPath, record.ProjectFile);
                if (record.Stamp == packStamp && File.Exists(projectFilePath))
                    return new PackEditingFolder(folderPath, lockStream, projectFilePath);

                lockStream.Dispose();
                TryDelete(folderPath);
            }
            return null;
        }

        /// <summary>Deletes the folders in <paramref name="root"/> that no running AssetEditor is using and that opening a
        /// pack can't carry on in: those of new packs never saved, of packs gone or changed since, and those left by an
        /// AssetEditor too old to say which pack they are for.</summary>
        public static void DeleteUnusable(string root)
        {
            if (Directory.Exists(root) == false)
                return;

            foreach (var folderPath in Directory.EnumerateDirectories(root))
            {
                if (IsInUse(folderPath) || CanBeCarriedOn(folderPath))
                    continue;

                TryDelete(folderPath);
            }
        }

        /// <summary>Deletes the records of the folders in <paramref name="folderPath"/> that no running AssetEditor is using,
        /// so that a folder only partly deleted afterwards is never carried on in.</summary>
        public static void DeleteUnusedRecords(string folderPath)
        {
            // Links to folders elsewhere aren't followed
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var recordPath in Directory.EnumerateFiles(folderPath, RecordFileName, options))
            {
                if (IsInUse(Path.GetDirectoryName(recordPath)!))
                    continue;

                try
                {
                    File.Delete(recordPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _logger.Here().Warning($"Couldn't delete the pack editing record '{recordPath}': {exception.Message}");
                }
            }
        }

        /// <summary>Notes which pack the folder is for, and the pack as AssetEditor last read or wrote it. Null for a new pack
        /// not yet saved.</summary>
        public void WriteRecord(string? packPath, PackFileStamp? packStamp)
        {
            var record = new PackEditingRecord(packPath, packStamp, Path.GetRelativePath(_folderPath, ProjectFilePath));
            File.WriteAllText(Path.Combine(_folderPath, RecordFileName), JsonSerializer.Serialize(record, s_recordOptions));
        }

        public void Delete()
        {
            // The record goes first, so that a folder only partly deleted is never carried on in
            try
            {
                File.Delete(Path.Combine(_folderPath, RecordFileName));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.Here().Warning($"Couldn't delete the pack editing record in '{_folderPath}': {exception.Message}");
            }
            TryDelete(ProjectFolderPath);
            Dispose();
            TryDelete(_folderPath);
        }

        /// <summary>Whether a running AssetEditor is editing a pack in <paramref name="folderPath"/> or in a folder inside it.</summary>
        public static bool HasFolderInUse(string folderPath)
        {
            // Links to folders elsewhere aren't followed
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            return Directory.EnumerateFiles(folderPath, LockFileName, options).Any(x => IsInUse(Path.GetDirectoryName(x)!));
        }

        /// <summary>Whether a running AssetEditor is editing a pack in <paramref name="folderPath"/>.</summary>
        public static bool IsInUse(string folderPath)
        {
            var lockPath = Path.Combine(folderPath, LockFileName);
            if (File.Exists(lockPath) == false)
                return false;

            try
            {
                using var lockStream = new FileStream(lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return false;
            }
            catch (IOException)
            {
                return true;
            }
        }

        public void Dispose() => _lock.Dispose();

        // A short name keeps the paths of the pack's files short
        private static string NewFolderPath(string root) => Path.Combine(root, Guid.NewGuid().ToString("N")[..8]);

        private static bool CanBeCarriedOn(string folderPath)
        {
            var record = ReadRecord(folderPath);
            return record != null && record.PackPath != null && record.Stamp != null && record.Stamp == PackFileStamp.Read(record.PackPath)
                && File.Exists(Path.Combine(folderPath, record.ProjectFile));
        }

        private static PackEditingRecord? ReadRecord(string folderPath)
        {
            var recordPath = Path.Combine(folderPath, RecordFileName);
            try
            {
                if (File.Exists(recordPath))
                    return JsonSerializer.Deserialize<PackEditingRecord>(File.ReadAllText(recordPath));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                _logger.Here().Warning($"Couldn't read the pack editing record '{recordPath}': {exception.Message}");
            }
            return null;
        }

        private static FileStream? TryLock(string folderPath)
        {
            try
            {
                return new FileStream(Path.Combine(folderPath, LockFileName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException)
            {
                return null;
            }
        }

        private static void TryDelete(string folderPath)
        {
            try
            {
                if (Directory.Exists(folderPath))
                    Directory.Delete(folderPath, true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The next start deletes what is left, as the pack no longer matches it or it has no record
                _logger.Here().Warning($"Couldn't delete the pack editing folder '{folderPath}': {exception.Message}");
            }
        }
    }

    internal record PackEditingRecord(string? PackPath, PackFileStamp? Stamp, string ProjectFile);
}
