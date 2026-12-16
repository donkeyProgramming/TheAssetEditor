using System.IO;
using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.History;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    /// <summary>Makes a file from a plugin's <see cref="NewFileTemplate"/> in the folder the menu was opened on. One
    /// menu item for each template, under Create.</summary>
    public class NewFileFromTemplateCommand(NewFileTemplate template, IPackFileService packFileService, FileExplorerHistory history, IStandardDialogs standardDialogs,
        LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<NewFileFromTemplateCommand>();
        private TreeNode _node = null!;

        public NewFileTemplate Template => template;

        public string GetDisplayName(TreeNode node) => localization.Get(template.LanguageKey);

        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            return node.NodeType != NodeType.File && container is { IsReadOnly: false };
        }

        public bool IsEnabled(TreeNode node) => true;

        public void Configure(TreeNode node) => _node = node;

        public void Execute()
        {
            var container = NodePack.FindEditable(_node, standardDialogs, localization, _logger);
            if (container == null)
                return;

            var title = string.Format(localization.Get("PackFileTree.NewFile.Title"), localization.Get(template.LanguageKey));
            var answer = standardDialogs.ShowTextInputDialog(title, template.DefaultName + template.Extension);
            if (answer.Result == false || string.IsNullOrWhiteSpace(answer.Text))
            {
                _logger.Here().Information($"New {template.Extension} file cancelled under '{CommandLoggingHelper.DescribeNode(_node)}'");
                return;
            }

            var name = answer.Text.Trim();
            if (name.EndsWith(template.Extension, StringComparison.OrdinalIgnoreCase) == false)
                name += template.Extension;

            if (IsValidName(name) == false)
            {
                standardDialogs.ShowDialogBox(string.Format(localization.Get("PackFileTree.NewFile.InvalidName"), name), localization.Get("Dialog.ErrorTitle"));
                return;
            }

            var folder = _node.GetFullPath();
            var path = string.IsNullOrEmpty(folder) ? name : $"{folder}\\{name}";
            if (packFileService.IsPathTaken(container, path))
            {
                _logger.Here().Warning($"New file '{path}' refused: the name is taken in '{CommandLoggingHelper.DescribePack(container)}'");
                standardDialogs.ShowDialogBox(string.Format(localization.Get("PackFileTree.NewFile.NameTaken"), name), localization.Get("Dialog.ErrorTitle"));
                return;
            }

            var file = new PackFile(name, new MemorySource(template.CreateContent()));
            using (history.Record(string.Format(localization.Get("PackFileTree.Undo.CreateFile"), name), folder))
                packFileService.AddFilesToPack(container, [new NewPackFileEntry(folder, file)]);
            _logger.Here().Information($"Created '{path}' from plugin '{template.PluginId}''s {template.Extension} template in '{CommandLoggingHelper.DescribePack(container)}'");
        }

        // Only the name: the folder is the one the menu was opened on
        static bool IsValidName(string name) =>
            name.IndexOfAny(Path.GetInvalidFileNameChars()) == -1 && name.Trim('.').Length > 0 && name != "." && name != "..";
    }
}
