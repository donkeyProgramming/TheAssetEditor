using System.IO;
using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.History;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class ImportFileCommand(IPackFileService packFileService, FileExplorerHistory history, IStandardDialogs standardDialogs, IFileSystemAccess fileSystemAccess, LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<ImportFileCommand>();

        public string GetDisplayName(TreeNode node) => localization.Get("PackFileTree.ContextMenu.ImportFile");
        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            return node.NodeType != NodeType.File && container is { IsReadOnly: false };
        }

        public bool IsEnabled(TreeNode node) => true;

        private TreeNode _node = null!;

        public void Configure(TreeNode node)
        {
            _node = node;
        }

        public void Execute()
        {
            var container = NodePack.FindEditable(_node, standardDialogs, localization, _logger);
            if (container == null)
                return;

            var dialogResult = standardDialogs.ShowSystemOpenFileDialog(multiselect: true);
            if (dialogResult.Result)
            {
                var parentPath = _node.GetFullPath();
                string GetTargetPath(string filePath) => string.IsNullOrEmpty(parentPath) ? Path.GetFileName(filePath) : $"{parentPath}\\{Path.GetFileName(filePath)}";
                var files = ProjectSettingsFileNotice.LeaveOut(container, dialogResult.FilePaths, GetTargetPath, standardDialogs, localization);
                if (files.Count == 0)
                    return;

                _logger.Here().Information($"Importing {files.Count} file(s) into '{CommandLoggingHelper.DescribeNode(_node)}'");
                if (ReplaceFilesQuestion.MayReplace(container, files.Select(GetTargetPath), standardDialogs, localization) == false)
                    return;

                var description = files.Count == 1
                    ? string.Format(localization.Get("PackFileTree.Undo.Import"), Path.GetFileName(files[0]))
                    : string.Format(localization.Get("PackFileTree.Undo.ImportFiles"), files.Count);
                using (history.Record(description, parentPath))
                {
                    foreach (var file in files)
                    {
                        var fileName = Path.GetFileName(file);
                        var importedFile = new PackFile(fileName, new MemorySource(fileSystemAccess.FileReadAllBytes(file)));
                        var item = new NewPackFileEntry(parentPath, importedFile);
                        packFileService.AddFilesToPack(container, [item]);
                    }
                }

                _logger.Here().Information($"Imported {files.Count} file(s) into '{CommandLoggingHelper.DescribeNode(_node)}'");
            }
            else
            {
                _logger.Here().Information($"Import file cancelled for '{CommandLoggingHelper.DescribeNode(_node)}'");
            }
        }
    }
}
