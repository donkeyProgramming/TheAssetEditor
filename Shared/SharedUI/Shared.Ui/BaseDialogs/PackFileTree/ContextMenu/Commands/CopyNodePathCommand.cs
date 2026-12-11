using System.Windows;
using Shared.Core.ErrorHandling;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class CopyNodePathCommand : IContextMenuCommand
    {
        private readonly ILogger _logger;
        private readonly LocalizationManager _localization;
        private readonly Action<string> _setClipboardText;

        public CopyNodePathCommand(LocalizationManager localization, IScopedLogger scopedLogger) : this(localization, scopedLogger, Clipboard.SetText) { }

        // Tests pass their own, so they don't overwrite the user's clipboard
        internal CopyNodePathCommand(LocalizationManager localization, IScopedLogger scopedLogger, Action<string> setClipboardText)
        {
            _localization = localization;
            _logger = scopedLogger.ForContext<CopyNodePathCommand>();
            _setClipboardText = setClipboardText;
        }

        public string GetDisplayName(TreeNode node) => _localization.Get("PackFileTree.ContextMenu.CopyFullPath");
        public bool ShouldAdd(TreeNode node) => node.NodeType == NodeType.File;
        public bool IsEnabled(TreeNode node) => true;

        private TreeNode _node = null!;

        public void Configure(TreeNode node)
        {
            _node = node;
        }

        public void Execute()
        {
            var path = _node.GetFullPath();
            _setClipboardText(path);
            _logger.Here().Information($"Copied full path '{path}' from node '{CommandLoggingHelper.DescribeNode(_node)}'");
        }
    }


}
