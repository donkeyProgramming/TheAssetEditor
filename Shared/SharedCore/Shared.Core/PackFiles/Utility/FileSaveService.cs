using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;

namespace Shared.Core.PackFiles.Utility
{
    public interface IFileSaveService
    {
        PackFile? Save(string fullPathWithExtention, byte[] content, bool prompOnConflict);
        PackFile? SaveAs(string extention, byte[] content);
        /// <summary>Asks where to save, without saving: for a file whose content depends on its name. Null when cancelled.</summary>
        string? AskForSavePath(string extention);
        /// <summary>Saves the file an editor has open to its own path in the active pack or project. Asks where to save when
        /// there is no such path: nothing has been saved yet (null), or the file was deleted since it was opened.</summary>
        PackFile? SaveOpenFile(PackFile? file, string extention, byte[] content);
    }

    public class FileSaveService : IFileSaveService
    {
        private readonly ILogger _logger;
        private readonly IPackFileService _packFileService;
        private readonly IPackFileDialogs _packFileDialogs;

        public FileSaveService(IPackFileService packFileService, IPackFileDialogs packFileDialogs, IScopedLogger scopedLogger)
        {
            _logger = scopedLogger.ForContext<FileSaveService>();
            _packFileService = packFileService;
            _packFileDialogs = packFileDialogs;
        }

        public PackFile? SaveOpenFile(PackFile? file, string extention, byte[] content)
        {
            var path = file == null ? null : _packFileService.TryGetFullPath(file);
            if (path != null)
                return Save(path, content, prompOnConflict: false);

            if (file != null)
                _logger.Here().Information($"'{file.Name}' is no longer in a pack; asking where to save it");
            return SaveAs(extention, content);
        }

        public PackFile? SaveAs(string extention, byte[] content)
        {
            var activeContainer = _packFileService.GetActiveContainer();
            if (activeContainer == null)
            {
                _logger.Here().Error($"Unable to save file as '*{extention}'. No active pack or project selected");
                throw new Exception($"Unable to save file. No active pack or project selected");
            }

            _logger.Here().Information($"SaveAs requested for extension '{extention}' in '{DescribePack(activeContainer)}' ({content.Length} bytes)");

            var selectedFilePath = AskForSavePath(extention);
            return selectedFilePath == null ? null : Save(selectedFilePath, content, prompOnConflict: false);
        }

        public string? AskForSavePath(string extention)
        {
            var saveDialogResult = _packFileDialogs.DisplaySaveDialog(_packFileService, [extention]);
            if (saveDialogResult.Result == false)
            {
                _logger.Here().Information($"SaveAs cancelled for extension '{extention}'");
                return null;
            }

            if (string.IsNullOrWhiteSpace(saveDialogResult.SelectedFilePath))
            {
                _logger.Here().Warning($"SaveAs returned no selected path for extension '{extention}'");
                return null;
            }

            var selectedFilePath = NormalizeRelativePackPath(saveDialogResult.SelectedFilePath);
            if (!string.Equals(selectedFilePath, saveDialogResult.SelectedFilePath, StringComparison.Ordinal))
                _logger.Here().Information($"Normalized SaveAs path from '{saveDialogResult.SelectedFilePath}' to '{selectedFilePath}'");

            if (string.IsNullOrWhiteSpace(Path.GetFileName(selectedFilePath)))
            {
                _logger.Here().Warning($"SaveAs returned an empty file name for path '{selectedFilePath}'");
                return null;
            }

            return PathNormalization.WithExtension(selectedFilePath, extention);
        }

        
        public PackFile? Save(string fullPathWithExtention, byte[] content, bool prompOnConflict)
        {
            var activeContainer = _packFileService.GetActiveContainer();
            if (activeContainer == null)
            {
                _logger.Here().Error($"Unable to save '{fullPathWithExtention}'. No active pack or project selected");
                throw new Exception($"Unable to save file {fullPathWithExtention}. No active pack or project selected");
            }

            fullPathWithExtention = NormalizeRelativePackPath(fullPathWithExtention);

            _logger.Here().Information($"Save requested for '{fullPathWithExtention}' in '{DescribePack(activeContainer)}' (PromptOnConflict:{prompOnConflict}, Bytes:{content.Length})");

            var isExistingFile = _packFileService.FindFile(fullPathWithExtention, activeContainer);
            if (isExistingFile != null && prompOnConflict)
            {
                var extention = Path.GetExtension(fullPathWithExtention);
                _logger.Here().Information($"Existing file detected for '{fullPathWithExtention}'. Prompting user for an alternative save path");
                var saveDialogResult = _packFileDialogs.DisplaySaveDialog(_packFileService, [extention]);
                if (saveDialogResult.Result == false)
                {
                    _logger.Here().Information($"Save cancelled after conflict prompt for '{fullPathWithExtention}'");
                    return null;
                }

                if (string.IsNullOrWhiteSpace(saveDialogResult.SelectedFilePath))
                {
                    _logger.Here().Warning($"Save conflict dialog returned no selected path for '{fullPathWithExtention}'");
                    return null;
                }

                fullPathWithExtention = PathNormalization.WithExtension(NormalizeRelativePackPath(saveDialogResult.SelectedFilePath), extention);
                _logger.Here().Information($"Conflict save redirected to '{fullPathWithExtention}'");
                isExistingFile = _packFileService.FindFile(fullPathWithExtention, activeContainer);
            }

            if (isExistingFile == null)
            {
                _logger.Here().Information($"Creating new pack file '{fullPathWithExtention}' in '{DescribePack(activeContainer)}' ({content.Length} bytes)");
                var fileName = Path.GetFileName(fullPathWithExtention);
                var newPackFile = new PackFile(fileName, new MemorySource(content));
                var directoryPath = GetDirectoryPathOrRoot(fullPathWithExtention);
                var item = new NewPackFileEntry(directoryPath, newPackFile);
                _packFileService.AddFilesToPack(activeContainer, [item]);
                return newPackFile;
            }
            else
            {
                _logger.Here().Information($"Updating existing pack file '{fullPathWithExtention}' in '{DescribePack(activeContainer)}' ({content.Length} bytes)");
                _packFileService.SaveFile(isExistingFile, content);
            }

            return isExistingFile;
        }

        private static string DescribePack(IPackFileContainer pack)
        {
            return pack.SystemFilePath ?? pack.Name;
        }

        private static string NormalizeRelativePackPath(string path)
        {
            return path.Replace('/', '\\').Trim().TrimStart('\\');
        }

        private static string GetDirectoryPathOrRoot(string fullPath)
        {
            return Path.GetDirectoryName(fullPath) ?? string.Empty;
        }
    }
}
