using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Shared.Core.Misc;
using Shared.Core.Plugins;

namespace AssetEditor.Services.Plugins
{
    /// <summary>A plugin can't be installed or removed. The message says why, for the user.</summary>
    public sealed class PluginInstallException(string message, Exception? inner = null) : Exception(message, inner);

    /// <summary>A plugin unpacked into the changes folder. It's only installed if it's staged.</summary>
    public sealed record UnpackedPlugin(string Folder, PluginManifest Manifest);

    /// <summary>A change that the next start makes.</summary>
    /// <param name="Install">The plugin to install, in place of any version that's there; null to remove it.</param>
    public sealed record PendingPluginChange(string Id, PluginManifest? Install);

    /// <summary>A change that this start couldn't make.</summary>
    /// <param name="WillRetry">Whether the next start tries again.</param>
    public sealed record FailedPluginChange(string Id, string Message, bool WillRetry);

    /// <summary>Installs, updates and removes the plugins in %USERPROFILE%\AssetEditor\Plugins. A loaded
    /// plugin can't be unloaded, so a change is only prepared while AssetEditor runs, and <see cref="ApplyPending"/> makes
    /// it at the next start, before any plugin is loaded.</summary>
    /// <remarks>The changes folder has:
    /// <code>
    /// Unpacked\(a new name)\   a plugin's files
    /// Pending\(id).install     the name of the folder in Unpacked to install. Written last, so a plugin that was only
    ///                          partly unpacked is never installed.
    /// Pending\(id).remove      an empty file
    /// Old\(id)\                the installed version, while it's being replaced or removed. It goes back if that fails.
    /// Deleted\(a new name)\    installed versions that were replaced or removed. If another AssetEditor has the plugin
    ///                          loaded, its folder can be moved, but its DLL can't be deleted until that one closes.
    /// </code>
    /// A file in Pending is deleted once its change is made.
    /// </remarks>
    public sealed partial class PluginInstaller(string pluginsFolder, string changesFolder)
    {
        const string InstallExtension = ".install";
        const string RemoveExtension = ".remove";
        const long MaxUnpackedBytes = 500 * 1024 * 1024;

        readonly string _pluginsFolder = Path.GetFullPath(pluginsFolder);
        readonly string _unpackedFolder = Path.Combine(Path.GetFullPath(changesFolder), "Unpacked");
        readonly string _pendingFolder = Path.Combine(Path.GetFullPath(changesFolder), "Pending");
        readonly string _oldFolder = Path.Combine(Path.GetFullPath(changesFolder), "Old");
        readonly string _deletedFolder = Path.Combine(Path.GetFullPath(changesFolder), "Deleted");

        /// <summary>For the user's own plugins folder.</summary>
        public static PluginInstaller CreateDefault() => new(DirectoryHelper.PluginsDirectory, DirectoryHelper.PluginChangesDirectory);

        /// <summary>What <see cref="ApplyPending"/> couldn't do.</summary>
        public IReadOnlyList<FailedPluginChange> Failures { get; private set; } = [];

        // The same rule as the online list's. The id names files and folders, so it can't have a path in it.
        [GeneratedRegex(@"^[A-Za-z0-9]([A-Za-z0-9._-]{0,62}[A-Za-z0-9])?\z")]
        private static partial Regex IdRegex();

        public static bool IsValidId(string id) => IdRegex().IsMatch(id);

        /// <summary>Whether the plugin in <paramref name="folder"/> is one the user installed, which can be updated and
        /// removed, rather than a built-in one or a dev build.</summary>
        public bool Manages(string? folder) =>
            folder != null && string.Equals(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))), _pluginsFolder, StringComparison.OrdinalIgnoreCase);

        /// <summary>Unpacks a plugin's zip and checks that there's a plugin in it. It can also be in a folder in the zip, as
        /// it is when someone zips the plugin's folder.</summary>
        /// <exception cref="PluginInstallException"/>
        public UnpackedPlugin Unpack(Stream zip)
        {
            var root = Path.Combine(_unpackedFolder, Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                using (var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true))
                {
                    if (archive.Entries.Sum(x => x.Length) > MaxUnpackedBytes)
                        throw new PluginInstallException($"It unpacks to over {MaxUnpackedBytes / 1024 / 1024} MB");
                    // Refuses files that would land outside the folder
                    archive.ExtractToDirectory(root);
                }

                var folder = root;
                if (HasManifest(root) == false)
                {
                    if (Directory.GetDirectories(root) is not [var only] || HasManifest(only) == false)
                        throw new PluginInstallException($"It has no {PluginManifest.FileName}, so it isn't a plugin");
                    folder = only;
                }
                return new UnpackedPlugin(folder, ReadManifest(folder));
            }
            catch (Exception e)
            {
                TryDelete(root);
                if (e is InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException)
                    throw new PluginInstallException($"It couldn't be unpacked: {e.Message}", e);
                throw;
            }
        }

        static bool HasManifest(string folder) => File.Exists(Path.Combine(folder, PluginManifest.FileName));

        static PluginManifest ReadManifest(string folder)
        {
            var candidate = PluginDiscovery.Read(folder);
            if (candidate.Manifest is not { } manifest)
                throw new PluginInstallException($"Its {PluginManifest.FileName} couldn't be read: {candidate.Error}");
            if (IsValidId(manifest.Id) == false)
                throw new PluginInstallException($"Its id, '{manifest.Id}', isn't valid. An id can only have letters, digits, dots, dashes and underscores, and must start and end with a letter or digit.");
            if (manifest.EntryAssembly != Path.GetFileName(manifest.EntryAssembly) || File.Exists(Path.Combine(folder, manifest.EntryAssembly)) == false)
                throw new PluginInstallException($"It doesn't have the DLL that its {PluginManifest.FileName} names, {manifest.EntryAssembly}");
            return manifest;
        }

        /// <summary>Has the next start install the plugin, in place of any version that's there.</summary>
        /// <exception cref="PluginInstallException"/>
        public void Stage(UnpackedPlugin plugin)
        {
            Cancel(plugin.Manifest.Id);
            WritePending(plugin.Manifest.Id + InstallExtension, Path.GetRelativePath(_unpackedFolder, plugin.Folder));
        }

        /// <summary>Has the next start remove the plugin.</summary>
        /// <exception cref="PluginInstallException"/>
        public void StageRemoval(string id)
        {
            if (IsValidId(id) == false)
                throw new PluginInstallException($"AssetEditor can't remove a plugin with the id '{id}'. Delete its folder instead, while AssetEditor is closed.");
            Cancel(id);
            WritePending(id + RemoveExtension, "");
        }

        void WritePending(string name, string content)
        {
            try
            {
                Directory.CreateDirectory(_pendingFolder);
                File.WriteAllText(Path.Combine(_pendingFolder, name), content);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new PluginInstallException(e.Message, e);
            }
        }

        /// <summary>Drops the change to the plugin that's waiting for the next start, if there is one.</summary>
        /// <exception cref="PluginInstallException"/>
        public void Cancel(string id)
        {
            try
            {
                var install = PendingFile(id, InstallExtension);
                if (File.Exists(install))
                {
                    var unpacked = ReadUnpackedFolder(install);
                    File.Delete(install);
                    DiscardUnpacked(unpacked);
                }

                var remove = PendingFile(id, RemoveExtension);
                if (File.Exists(remove))
                    File.Delete(remove);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new PluginInstallException(e.Message, e);
            }
        }

        /// <summary>Deletes an unpacked plugin that won't be staged.</summary>
        public void Discard(UnpackedPlugin plugin) => DiscardUnpacked(plugin.Folder);

        void DiscardUnpacked(string folder)
        {
            // The plugin can be in a subfolder of the one that was made for it
            var name = FirstFolder(Path.GetRelativePath(_unpackedFolder, folder));
            if (name is not ("" or "." or ".."))
                TryDelete(Path.Combine(_unpackedFolder, name));
        }

        static string FirstFolder(string relativePath) => relativePath.Split(Path.DirectorySeparatorChar)[0];

        /// <summary>The changes that the next start makes, by id.</summary>
        public IReadOnlyList<PendingPluginChange> GetPending()
        {
            var pending = new List<PendingPluginChange>();
            foreach (var id in PendingIds())
            {
                var install = PendingFile(id, InstallExtension);
                if (File.Exists(install) == false)
                    pending.Add(new PendingPluginChange(id, null));
                else if (PluginDiscovery.Read(ReadUnpackedFolder(install)).Manifest is { } manifest)
                    pending.Add(new PendingPluginChange(id, manifest));
            }
            return pending;
        }

        IReadOnlyList<string> PendingIds()
        {
            if (Directory.Exists(_pendingFolder) == false)
                return [];
            return Directory.GetFiles(_pendingFolder)
                .Where(x => Path.GetExtension(x) is InstallExtension or RemoveExtension)
                .Select(x => Path.GetFileNameWithoutExtension(x))
                .Where(IsValidId)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        string PendingFile(string id, string extension) => Path.Combine(_pendingFolder, id + extension);

        string ReadUnpackedFolder(string installFile) => Path.Combine(_unpackedFolder, File.ReadAllText(installFile).Trim());

        /// <summary>Makes the changes prepared earlier. Call it before looking for plugins. If one can't be made, the version
        /// that was installed stays, and <see cref="Failures"/> says why.</summary>
        public void ApplyPending()
        {
            var failures = new List<FailedPluginChange>();
            try
            {
                foreach (var id in PendingIds())
                {
                    try
                    {
                        Apply(id);
                    }
                    catch (PluginInstallException e)
                    {
                        // Something's wrong with the plugin itself, so trying again won't help
                        failures.Add(new FailedPluginChange(id, e.Message, false));
                        Cancel(id);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        failures.Add(new FailedPluginChange(id, e.Message, true));
                    }
                }
                DeleteLeftovers();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or PluginInstallException)
            {
                // AssetEditor has to start whatever happens here
                Logging.CreateStatic(typeof(PluginInstaller)).Here().Error($"Couldn't finish the plugin changes: {e.Message}");
            }
            Failures = failures;
        }

        void Apply(string id)
        {
            var installFile = PendingFile(id, InstallExtension);
            var unpacked = File.Exists(installFile) ? ReadUnpackedFolder(installFile) : null;
            var old = Path.Combine(_oldFolder, id);

            // If AssetEditor stopped after moving the new version into place, only the file in Pending is left to delete.
            // If it stopped before that, the old version goes back and this starts over.
            var isInPlace = unpacked != null && Directory.Exists(unpacked) == false && FindInstalled(id).Count != 0;
            if (isInPlace == false)
            {
                PutBack(old);
                if (unpacked != null)
                {
                    if (Directory.Exists(unpacked) == false)
                        throw new PluginInstallException("Its files are gone from the folder they were unpacked into");
                    ReadManifest(unpacked);
                }

                try
                {
                    foreach (var folder in FindInstalled(id))
                    {
                        Directory.CreateDirectory(old);
                        Directory.Move(folder, Path.Combine(old, Path.GetFileName(folder)));
                    }

                    if (unpacked != null)
                    {
                        Directory.CreateDirectory(_pluginsFolder);
                        Directory.Move(unpacked, FreeFolder(id));
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    PutBack(old);
                    throw;
                }
            }

            if (Directory.Exists(old))
            {
                Directory.CreateDirectory(_deletedFolder);
                Directory.Move(old, Path.Combine(_deletedFolder, Guid.NewGuid().ToString("N")));
            }

            if (unpacked != null)
                File.Delete(installFile);
            else
                File.Delete(PendingFile(id, RemoveExtension));
        }

        // Normally one folder, named after the id. But one that the user unpacked by hand can have any name, and there can
        // be several.
        List<string> FindInstalled(string id)
        {
            if (Directory.Exists(_pluginsFolder) == false)
                return [];
            return Directory.GetDirectories(_pluginsFolder)
                .Where(HasManifest)
                .Where(x => string.Equals(PluginDiscovery.Read(x).Id, id, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        string FreeFolder(string id)
        {
            var folder = Path.Combine(_pluginsFolder, id);
            for (var i = 2; Directory.Exists(folder); i++)
                folder = Path.Combine(_pluginsFolder, $"{id}-{i}");
            return folder;
        }

        void PutBack(string old)
        {
            if (Directory.Exists(old) == false)
                return;
            foreach (var folder in Directory.GetDirectories(old))
                Directory.Move(folder, FreeFolder(Path.GetFileName(folder)));
        }

        // Replaced and removed versions, and plugins that were unpacked but never staged. Another AssetEditor could be
        // about to stage one of those, so they're only deleted after a day.
        void DeleteLeftovers()
        {
            if (Directory.Exists(_deletedFolder))
            {
                foreach (var folder in Directory.GetDirectories(_deletedFolder))
                    TryDelete(folder);
            }

            if (Directory.Exists(_unpackedFolder))
            {
                var used = PendingIds()
                    .Select(x => PendingFile(x, InstallExtension))
                    .Where(File.Exists)
                    .Select(x => FirstFolder(File.ReadAllText(x).Trim()))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var folder in Directory.GetDirectories(_unpackedFolder))
                {
                    if (used.Contains(Path.GetFileName(folder)) == false && Directory.GetCreationTimeUtc(folder) < DateTime.UtcNow.AddDays(-1))
                        TryDelete(folder);
                }
            }
        }

        static void TryDelete(string folder)
        {
            try
            {
                if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A later start tries again
                Logging.CreateStatic(typeof(PluginInstaller)).Here().Warning($"Couldn't delete {folder}: {e.Message}");
            }
        }
    }
}
