using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    /// <summary>The pack of the node a command works on. Null when the command can't go on, once the user has been told why.</summary>
    internal static class NodePack
    {
        public static IPackFileContainer? Find(TreeNode node, IStandardDialogs dialogs, LocalizationManager localization, ILogger logger)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            if (container == null)
            {
                logger.Here().Warning($"Blocked: no container was resolved for '{CommandLoggingHelper.DescribeNode(node)}'");
                dialogs.ShowDialogBox(localization.Get("PackFileTree.PackNotFound"), localization.Get("Dialog.ErrorTitle"));
            }
            return container;
        }

        public static IPackFileContainer? FindEditable(TreeNode node, IStandardDialogs dialogs, LocalizationManager localization, ILogger logger)
        {
            var container = Find(node, dialogs, localization, logger);
            if (container is not { IsReadOnly: true })
                return container;

            logger.Here().Warning($"Blocked: '{CommandLoggingHelper.DescribeNode(node)}' is in a read-only pack");
            dialogs.ShowDialogBox(localization.Get("PackFileTree.PackReadOnly"), localization.Get("Dialog.ErrorTitle"));
            return null;
        }
    }
}
