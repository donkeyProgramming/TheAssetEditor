using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace Shared.Core.PackFiles.Utility
{
    /// <summary>Makes the projects packs are edited in. AssetEditor closing doesn't close the packs, so disposing this closes
    /// those still open.</summary>
    public class PackEditingContainerFactory(IFileSystemAccess fileSystemAccess, PackExportService packExportService, AssetEditorProjectFileService projectFileService, ApplicationSettingsService settingsService, IMessageDialogs messageDialogs, LocalizationManager localizationManager) : IDisposable
    {
        private readonly ILogger _logger = Logging.Create<PackEditingContainerFactory>();
        private readonly List<PackEditingContainer> _containers = [];

        /// <summary>Where the temporary projects are made. Tests change it.</summary>
        public string Root { get; set; } = PackEditingFolder.DefaultRoot;

        /// <summary>Opens a pack loaded from disk for editing, in the folder kept from the last time if the pack hasn't
        /// changed since, or else unpacked into a new one. A read-only pack is returned as it is. Files a folder can't hold
        /// are left out, and the user is told that saving removes them from the pack.</summary>
        public IPackFileContainer Open(IPackFileContainer pack)
        {
            if (pack.IsReadOnly)
                return pack;

            var packPath = pack.SystemFilePath!;
            var packStamp = PackFileStamp.Read(packPath)!;
            var files = pack.GetAllFiles().ToDictionary(x => x.Key, x => x.Value);

            var keptFolder = PackEditingFolder.FindKept(Root, packPath, packStamp);
            if (keptFolder != null && IsForAnotherGame(keptFolder))
            {
                // A pack records no game, so it opens for any, but its project then records the one it was opened for
                _logger.Here().Information($"Unpacking '{packPath}' again, as '{keptFolder.ProjectFolderPath}' is for another game");
                keptFolder.Delete();
                keptFolder = null;
            }

            if (keptFolder != null)
            {
                try
                {
                    _logger.Here().Information($"Carrying on editing '{packPath}' in '{keptFolder.ProjectFolderPath}'");
                    var leftOutOfKept = PackExportService.FindPathsFolderCantHold(keptFolder.ProjectFolderPath, files.Keys);
                    return CreateContainer(keptFolder, pack.Name, packPath, packStamp, leftOutOfKept);
                }
                catch
                {
                    keptFolder.Dispose();
                    throw;
                }
            }

            var folder = CreateFolder(pack.Name, files.Keys);
            try
            {
                var leftOut = PackExportService.FindPathsFolderCantHold(folder.ProjectFolderPath, files.Keys);
                foreach (var leftOutPath in leftOut)
                    files.Remove(leftOutPath);

                using (messageDialogs.ShowWaitCursor())
                    packExportService.Unpack(files, folder.ProjectFolderPath);

                var projectFile = CreateProjectFile();
                projectFile.CopyTypeAndDependencies(pack);
                projectFileService.Save(folder.ProjectFilePath, projectFile);
                return CreateContainer(folder, pack.Name, packPath, packStamp, leftOut);
            }
            catch
            {
                folder.Delete();
                throw;
            }
        }

        /// <summary>An empty pack, which its first save asks where to put.</summary>
        public PackEditingContainer CreateNew(string name)
        {
            var folder = CreateFolder(name, []);
            try
            {
                projectFileService.Save(folder.ProjectFilePath, CreateProjectFile());
                return CreateContainer(folder, name, null, null, []);
            }
            catch
            {
                folder.Delete();
                throw;
            }
        }

        private bool IsForAnotherGame(PackEditingFolder folder)
        {
            var game = projectFileService.Load(folder.ProjectFilePath).Game;
            return game != Game.Unknown && game != settingsService.GameInformation.Game;
        }

        // The project file is named after the pack, unless the pack has a file of that name
        private PackEditingFolder CreateFolder(string packName, IEnumerable<string> paths)
        {
            var taken = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var projectName = packName;
            while (taken.Contains(projectName + AssetEditorProjectFile.Extension))
                projectName += "_";

            return PackEditingFolder.Create(Root, packName, projectName);
        }

        // Nothing is left out of the pack and nothing is added to it, so a save changes only what the user changed
        private static AssetEditorProjectFile CreateProjectFile() => new()
        {
            EnablePackFileCorruptionDetection = false,
            PackIgnoredPaths = [],
            ProjectExcludedPaths = []
        };

        private PackEditingContainer CreateContainer(PackEditingFolder folder, string name, string? packPath, PackFileStamp? packStamp, IReadOnlyList<string> leftOut)
        {
            var container = new PackEditingContainer(folder, name, packPath, packStamp, settingsService.GameInformation.Game, fileSystemAccess, packExportService)
            {
                LeftOutPaths = leftOut
            };
            lock (_containers)
            {
                _containers.RemoveAll(x => x.IsDisposed);
                _containers.Add(container);
            }

            if (leftOut.Count > 0)
            {
                _logger.Here().Warning($"Left {leftOut.Count} file(s) of '{packPath}' out, as a folder can't hold them");
                messageDialogs.ShowDialogBox(string.Format(localizationManager.Get("PackEditing.LeftOut"), name, PackExportService.ListPaths(leftOut)), localizationManager.Get("PackEditing.LeftOutTitle"));
            }
            return container;
        }

        public void Dispose()
        {
            lock (_containers)
            {
                foreach (var container in _containers)
                    container.Dispose();
                _containers.Clear();
            }
        }
    }
}
