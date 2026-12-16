using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.History;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;
using Shared.Ui.Common;

namespace Shared.Ui.BaseDialogs.PackFileTree
{
    public class PackFileTreeViewFactory
    {
        private readonly ApplicationSettingsService _applicationSettingsService;
        private readonly IPackFileService _packFileService;
        private readonly IEventHub _eventHub;
        private readonly PackFileContextMenuComposer _contextMenuComposer;
        private readonly IWindowsKeyboard _windowKeyboard;
        private readonly IMessageDialogs _messageDialogs;
        private readonly LocalizationManager _localization;
        private readonly PackFileIconLookup _fileIcons;
        private readonly PackFileTooltipService _tooltips;
        private readonly FileExplorerHistory _history;

        public PackFileTreeViewFactory(ApplicationSettingsService applicationSettingsService, IPackFileService packFileService, IEventHub eventHub, PackFileContextMenuComposer contextMenuComposer, IWindowsKeyboard windowKeyboard, IMessageDialogs messageDialogs, LocalizationManager localization, PackFileIconLookup fileIcons, PackFileTooltipService tooltips, FileExplorerHistory history)
        {
            _applicationSettingsService = applicationSettingsService;
            _packFileService = packFileService;
            _eventHub = eventHub;
            _contextMenuComposer = contextMenuComposer;
            _windowKeyboard = windowKeyboard;
            _messageDialogs = messageDialogs;
            _localization = localization;
            _fileIcons = fileIcons;
            _tooltips = tooltips;
            _history = history;
        }

        public PackFileBrowserViewModel Create(ContextMenuType contextMenu, bool showCaFiles, bool showFoldersOnly)
        {
            var fileTree = new PackFileBrowserViewModel(_applicationSettingsService, _contextMenuComposer, contextMenu, _packFileService, _eventHub, _windowKeyboard, showCaFiles, showFoldersOnly, _messageDialogs, _localization, _fileIcons, _tooltips, _history);
            return fileTree;
        }
    }
}
