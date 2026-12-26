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
    public class DuplicateFileCommand(IPackFileService packFileService, FileExplorerHistory history, IStandardDialogs standardDialogs, LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<DuplicateFileCommand>();

        public string GetDisplayName(TreeNode node) => localization.Get("PackFileTree.ContextMenu.Duplicate");
        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            var packFile = TreeNodeHelper.GetPackFile(node);
            return node.NodeType == NodeType.File && packFile != null && container is { IsReadOnly: false };
        }

        public bool IsEnabled(TreeNode node) => true;

        private TreeNode _node = null!;

        public void Configure(TreeNode node)
        {
            _node = node;
        }

        public void Execute()
        {
            var packFile = TreeNodeHelper.GetPackFile(_node);
            if (packFile == null)
                return;

            _logger.Here().Information($"Duplicating file node '{CommandLoggingHelper.DescribeNode(_node)}'");
            DuplicatePackFile(packFile);
        }

        public void DuplicatePackFile(PackFile item)
        {
            var fileName = item.Name;
            var extension = "";
            if (Path.HasExtension(item.Name) == true)
            {
                var index = item.Name.IndexOf('.');
                fileName = item.Name.Substring(0, index);
                extension = item.Name.Substring(index);
            }
            ReadAndSave(fileName + "_copy", extension, item);
        }

        private void ReadAndSave(string newNameStart, string extension, PackFile item)
        {
            var activeContainer = packFileService.GetActiveContainer();
            if (activeContainer == null)
            {
                _logger.Here().Warning($"Duplicate requested for '{item.Name}' but no active pack or project is selected");
                standardDialogs.ShowDialogBox(localization.Get("Dialog.NoActivePackOrProject"), localization.Get("Dialog.ErrorTitle"));
                return;
            }

            var bytes = item.DataSource.ReadData();
            var parentPath = packFileService.GetFullPath(item);
            var path = Path.GetDirectoryName(parentPath);

            // The first free name: _copy, _copy2, _copy3 ...
            var newName = newNameStart + extension;
            for (var i = 2; packFileService.IsPathTaken(activeContainer, PathOf(newName)); i++)
                newName = newNameStart + i + extension;
            string PathOf(string name) => string.IsNullOrWhiteSpace(path) ? name : $"{path}\\{name}";

            var duplicatePath = PathOf(newName);
            var packFile = new PackFile(newName, new MemorySource(bytes));

            var fileEntry = new NewPackFileEntry(path, packFile);
            using (history.Record(string.Format(localization.Get("PackFileTree.Undo.Duplicate"), item.Name)))
                packFileService.AddFilesToPack(activeContainer, [fileEntry]);
            _logger.Here().Information($"Duplicated file '{parentPath}' as '{duplicatePath}' in active pack or project '{CommandLoggingHelper.DescribePack(activeContainer)}'");
        }
    }
}
