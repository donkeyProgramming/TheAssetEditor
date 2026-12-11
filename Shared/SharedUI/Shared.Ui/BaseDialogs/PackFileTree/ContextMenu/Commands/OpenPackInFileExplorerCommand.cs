using System.Diagnostics;
using Shared.Core.ErrorHandling;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class OpenPackInFileExplorerCommand(IPackFileService packFileService, IStandardDialogs standardDialogs, IFileSystemAccess fileSystemAccess, LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<OpenPackInFileExplorerCommand>();

        public string GetDisplayName(TreeNode node) => localization.Get("PackFileTree.ContextMenu.OpenInFileExplorer");
        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            if (container is not { IsReadOnly: false })
                return false;

            if (node.NodeType != NodeType.File)
                return true;

            return container.ContainerType == PackFileContainerType.SystemFolder;
        }

        public bool IsEnabled(TreeNode node) => true;

        private TreeNode _node = null!;

        public void Configure(TreeNode node)
        {
            _node = node;
        }

        public void Execute()
        {
            var container = NodePack.Find(_node, standardDialogs, localization, _logger);
            if (container == null)
                return;

            var systemFilePath = container.SystemFilePath;
            if (string.IsNullOrEmpty(systemFilePath))
            {
                _logger.Here().Warning($"Open in File Explorer blocked because pack '{CommandLoggingHelper.DescribePack(container)}' has not been saved to disk");
                standardDialogs.ShowDialogBox(localization.Get("PackFileTree.PackNotSaved"), localization.Get("Dialog.ErrorTitle"));
                return;
            }

            if (!fileSystemAccess.DirectoryExists(systemFilePath))
                systemFilePath = fileSystemAccess.PathGetDirectoryName(systemFilePath);

            if (systemFilePath == null)
            {
                _logger.Here().Warning($"Unable to determine folder for pack '{CommandLoggingHelper.DescribePack(container)}'");
                standardDialogs.ShowDialogBox(localization.Get("PackFileTree.PackFolderNotFound"), localization.Get("Dialog.ErrorTitle"));
                return;
            }

            using var process = fileSystemAccess.ProcessStart(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{systemFilePath}\"",
                UseShellExecute = true
            });

            if (process == null)
                _logger.Here().Warning($"Explorer launch returned null for folder '{systemFilePath}'");
            else
                _logger.Here().Information($"Opened File Explorer for '{systemFilePath}'");
        }
    }
}
