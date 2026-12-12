using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Ui.BaseDialogs.PackFileTree.Commands;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;
using Shared.Ui.Common;

namespace Shared.Ui.BaseDialogs.PackFileTree
{
    public delegate void FileSelectedDelegate(PackFile file);
    public delegate void NodeSelectedDelegate(TreeNode node);

    public partial class PackFileBrowserViewModel : ObservableObject, IDisposable, IDropTarget<TreeNode>
    {
        protected IPackFileService _packFileService;
        private readonly IEventHub? _eventHub;
        private readonly ApplicationSettingsService _applicationSettingsService;
        private readonly PackFileContextMenuComposer _contextMenuComposer;
        private readonly ContextMenuType _contextMenuType;
        private readonly DoubleClickCommand _doubleClickCommand;
        private readonly IMessageDialogs? _messageDialogs;
        private readonly LocalizationManager? _localization;
        private readonly bool _showCaFiles;
        private readonly PackFileIconLookup? _fileIcons;
        private readonly PackFileTooltipService? _tooltips;

        public event FileSelectedDelegate FileOpen;
        public event NodeSelectedDelegate NodeSelected;

        public ObservableCollection<RootTreeNode> Files { get; set; } = [];
        public SearchFilter Filter { get; private set; }

        [ObservableProperty] TreeNode _selectedItem;
        [ObservableProperty] ObservableCollection<ContextMenuItem> _contextMenu = [];

        public bool ShowFoldersOnly { get; }

        public PackFileBrowserViewModel(
            ApplicationSettingsService applicationSettingsService, 
            PackFileContextMenuComposer contextMenuComposer, 
            ContextMenuType contextMenuType, 
            IPackFileService packFileService,
            IEventHub? eventHub, 
            IWindowsKeyboard windowKeyboard,
            bool showCaFiles, bool showFoldersOnly,
            IMessageDialogs? messageDialogs = null,
            LocalizationManager? localization = null,
            PackFileIconLookup? fileIcons = null,
            PackFileTooltipService? tooltips = null)
        {
            _tooltips = tooltips;
            _fileIcons = fileIcons;
            _messageDialogs = messageDialogs;
            _localization = localization;
            _showCaFiles = showCaFiles;
            _packFileService = packFileService;
            _eventHub = eventHub;
            _applicationSettingsService = applicationSettingsService;
            _contextMenuComposer = contextMenuComposer;
            _contextMenuType = contextMenuType;
            _doubleClickCommand = new DoubleClickCommand(packFileService, windowKeyboard);

            ShowFoldersOnly = showFoldersOnly;

            _eventHub?.Register<PackFileContainerSetAsMainEditableEvent>(this, OnMainEditablePackChanged);
            _eventHub?.Register<PackFileContainerRemovedEvent>(this, OnPackFileContainerRemoved);
            _eventHub?.Register<PackFileContainerAddedEvent>(this, OnPackFileContainerAddedEvent);
            _eventHub?.Register<PackFileContainerFileRenamedEvent>(this, OnPackFileContainerFileRenamedEvent);
            _eventHub?.Register<PackFileContainerFilesUpdatedEvent>(this, OnPackFileContainerFilesUpdatedEvent);
            _eventHub?.Register<PackFileContainerFilesAddedEvent>(this, x => OnPackFileContainerFilesAddedEvent(x.Container, x.AddedFiles));
            _eventHub?.Register<PackFileContainerFilesRemovedEvent>(this, x => OnPackFileContainerFilesRemovedEvent(x.Container, x.RemovedPaths));
            _eventHub?.Register<PackFileContainerFolderRemovedEvent>(this, x => OnPackFileContainerFolderRemovedEvent(x.Container, x.Folder));
            _eventHub?.Register<PackFileContainerFolderRenamedEvent>(this, x => OnPackFileContainerFolderRenamedEvent(x.Container, x.OldNodePath, x.NewNodePath));
            _eventHub?.Register<PackFileContainerSavedEvent>(this, OnPackFileContainerSavedEvent);
            _eventHub?.Register<PackFileContainerReloadedEvent>(this, OnPackFileContainerReloadedEvent);

            Filter = new SearchFilter(Files, messageDialogs)
            {
                ShowFoldersOnly = showFoldersOnly
            };

            foreach (var item in _packFileService.GetAllPackfileContainers())
            {
                if (IsShown(item))
                    ReloadTree(item);
            }
        }

        public void Dispose()
        {
            _eventHub?.UnRegister(this);
            Filter?.Dispose();
        }

        partial void OnSelectedItemChanged(TreeNode value)
        {
            ContextMenu = _contextMenuComposer.Build(_contextMenuType, value);
            NodeSelected?.Invoke(_selectedItem);
        }

        private bool IsShown(IPackFileContainer container) => _showCaFiles || container.IsCaPackFile == false;

        private void OnPackFileContainerAddedEvent(PackFileContainerAddedEvent e)
        {
            if (IsShown(e.Container))
                ReloadTree(e.Container);
        }

        private void OnPackFileContainerFolderRemovedEvent(IPackFileContainer container, string folder)
        {
            var root = FindRootNode(container);
            if (root == null)
                return;

            var nodeToDelete = GetNodeFromPath(root, folder, false);
            if (nodeToDelete == null)
                return;

            root.UnsavedChanges.RemoveWithDescendants(nodeToDelete);
            PackFileTreeMutationService.RemoveNode(nodeToDelete);

            root.UnsavedChanges.MarkChanged(root);
            Filter.Reapply();
        }

        private void OnPackFileContainerFolderRenamedEvent(IPackFileContainer container, string oldPath, string newPath)
        {
            var root = FindRootNode(container);
            if (root == null)
                return;

            var node = GetNodeFromPath(root, oldPath, false);
            if (node == null)
                return;

            var newLeafName = newPath;
            var lastSep = newPath.LastIndexOf(Path.DirectorySeparatorChar);
            if (lastSep != -1)
                newLeafName = newPath.Substring(lastSep + 1);

            node.Name = newLeafName;
            root.UnsavedChanges.MarkChangedWithAncestors(node, root);
            Filter.Reapply();
        }

        private void OnPackFileContainerSavedEvent(PackFileContainerSavedEvent e)
        {
            var root = FindRootNode(e.Container);
            if (root == null)
                return;

            root.UnsavedChanges.ClearAll();
            Filter.Reapply();
        }

        // Rebuilt rather than patched file by file, which would mark every reloaded file as an unsaved change.
        // Only the AE edits kept on top of the new version are marked.
        private void OnPackFileContainerReloadedEvent(PackFileContainerReloadedEvent e)
        {
            if (FindRootNode(e.Container) == null)
                return;

            ReloadTree(e.Container);

            var root = FindRootNode(e.Container)!;
            foreach (var file in e.UnsavedFiles)
            {
                var node = GetFileNode(root, file);
                if (node != null)
                    root.UnsavedChanges.MarkChangedWithAncestors(node, root);
            }
        }

        private void OnPackFileContainerFilesRemovedEvent(IPackFileContainer container, List<string> paths)
        {
            var root = FindRootNode(container);
            if (root == null)
                return;

            root.UnsavedChanges.MarkChanged(root);

            foreach (var path in paths)
            {
                var node = GetFileNode(root, path);
                if (node == null)
                    continue;

                root.UnsavedChanges.Remove(node);
                PackFileTreeMutationService.RemoveNode(node);
            }

            Filter.Reapply();
        }

        // Only the name; the FilesUpdated event that follows marks the file as changed
        private void OnPackFileContainerFileRenamedEvent(PackFileContainerFileRenamedEvent e)
        {
            var root = FindRootNode(e.Container);
            var node = root == null ? null : GetFileNode(root, e.OldPath);
            if (node != null)
                node.Name = e.File.Name;
        }

        private void OnPackFileContainerFilesUpdatedEvent(PackFileContainerFilesUpdatedEvent e)
        {
            var root = FindRootNode(e.Container);
            if (root == null)
                return;

            foreach (var file in e.ChangedFiles)
            {
                var node = GetFileNode(root, file);
                if (node == null)
                    continue;

                root.UnsavedChanges.MarkChangedWithAncestors(node, root);
            }

            Filter.Reapply();
        }

        [RelayCommand]
        protected virtual void OnClearText()
        {
            Filter.FilterText = "";
        }

        [RelayCommand]
        protected virtual void OnDoubleClick(TreeNode node)
        {
            _doubleClickCommand.Configure(node, SelectedItem, n => SelectedItem = n, file => FileOpen?.Invoke(file));
            _doubleClickCommand.Execute();
        }

        private void OnMainEditablePackChanged(PackFileContainerSetAsMainEditableEvent e)
        {
            foreach (var item in Files)
                item.IsMainEditabelPack = item.Owner == e.Container;
        }

        private void OnPackFileContainerFilesAddedEvent(IPackFileContainer container, List<PackFile> files)
        {
            var root = FindRootNode(container);
            if (root == null)
                return;

            foreach (var item in files)
            {
                if (container.IsCaPackFile && _applicationSettingsService.CurrentSettings.ShowCAWemFiles == false)
                {
                    var isWemFile = item.Name.EndsWith(".wem", StringComparison.InvariantCultureIgnoreCase);
                    if (isWemFile)
                        continue;
                }

                var fullPath = _packFileService.GetFullPath(item, container);
                var numSeperators = fullPath.Count(x => x == Path.DirectorySeparatorChar);

                var directoryEnd = fullPath.LastIndexOf(Path.DirectorySeparatorChar);

                TreeNode newNode;
                if (numSeperators == 0)
                {
                    PackFileTreeMutationService.RemoveExistingFileNode(root, item.Name);
                    newNode = new TreeNode(item.Name, NodeType.File, root);
                    PackFileTreeMutationService.InsertChildSorted(root, newNode);
                }
                else
                {
                    var directory = fullPath.Substring(0, directoryEnd);
                    var folder = GetNodeFromPath(root, directory)!;
                    PackFileTreeMutationService.RemoveExistingFileNode(folder, item.Name);

                    newNode = new TreeNode(item.Name, NodeType.File, folder);
                    PackFileTreeMutationService.InsertChildSorted(folder, newNode);
                }

                root.UnsavedChanges.MarkChangedWithAncestors(newNode, root);
            }

            Filter.Reapply();
        }

        private TreeNode? GetNodeFromPath(TreeNode parent, string path, bool createIfMissing = true)
        {
            if (path.Length == 0)
                return parent;

            var currentIndex = path.IndexOf(Path.DirectorySeparatorChar, 0);
            var nodeName = currentIndex == -1 ? path : path.Substring(0, currentIndex);
            var remainingStr = currentIndex == -1 ? string.Empty : path.Substring(currentIndex + 1);

            foreach (var child in parent.Children)
            {
                if (child.Name.Equals(nodeName, StringComparison.OrdinalIgnoreCase) && child.NodeType == NodeType.Directory)
                    return GetNodeFromPath(child, remainingStr, createIfMissing);
            }

            if (createIfMissing)
            {
                var newNode = PackFileTreeMutationService.CreateDirectoryChild(parent, nodeName);
                return GetNodeFromPath(newNode, remainingStr, createIfMissing);
            }
            return null;
        }

        private TreeNode? GetFileNode(RootTreeNode root, PackFile file) => GetFileNode(root, _packFileService.GetFullPath(file, root.Owner));

        private TreeNode? GetFileNode(RootTreeNode root, string path)
        {
            var folder = GetNodeFromPath(root, Path.GetDirectoryName(path) ?? "", false);
            var name = Path.GetFileName(path);
            return folder?.Children.FirstOrDefault(x => x.NodeType == NodeType.File && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        private void ReloadTree(IPackFileContainer container)
        {
            // A container that is already shown keeps its place in the tree
            var index = -1;
            for (var i = 0; i < Files.Count; i++)
            {
                if (Files[i].Owner == container)
                {
                    index = i;
                    Files.RemoveAt(i);
                    break;
                }
            }

            var skipWemFiles = container.IsCaPackFile && _applicationSettingsService.CurrentSettings.ShowCAWemFiles == false;

            var root = new RootTreeNode(container.Name, container) { FileIcons = _fileIcons };
            PackFileTreeBuilder.BuildTreeFromFiles(root, container, skipWemFiles);
            root.IsMainEditabelPack = _packFileService.GetEditablePack() == container;

            if (index >= 0)
                Files.Insert(index, root);
            else
                Files.Add(root);
            Filter.Reapply();
        }

        private void OnPackFileContainerRemoved(PackFileContainerRemovedEvent e)
        {
            foreach (var file in Files)
            {
                if (file.Owner == e.Container)
                {
                    Files.Remove(file);
                    break;
                }
            }
        }

        public bool AllowDrop(TreeNode node, TreeNode? targetNode = null) => DropHandler.AllowDrop(node, targetNode, _packFileService);

        public bool Drop(TreeNode node, TreeNode? targeNode) => DropHandler.Drop(node, targeNode, _packFileService,
            (container, path) => _messageDialogs != null && _localization != null && ReplaceFilesQuestion.MayReplace(container, [path], _messageDialogs, _localization));

        // Null for a pack this tree doesn't show, as the game's packs in the save dialog. Its events come here too.
        private RootTreeNode? FindRootNode(IPackFileContainer container) => Files.FirstOrDefault(x => x.Owner == container);

        public IPackFileContainer? FindFileOwner(TreeNode? node)
        {
            if (node == null)
                return null;

            var root = TreeNodeHelper.GetRootNode(node);
            return root.Owner;
        }

        /// <summary>The tooltip a plugin gives this file (<see cref="IPackFileTooltipProvider"/>), or null for none
        /// or for a folder. Asked each time the mouse rests on the file.</summary>
        public object? GetTooltip(TreeNode? node)
        {
            if (_tooltips == null || _tooltips.IsEmpty || node == null || node.NodeType != NodeType.File)
                return null;
            return _tooltips.GetTooltip(node.GetFullPath(), () => FindPackFile(node));
        }

        public PackFile? FindPackFile(TreeNode? node)
        {
            if (node == null || node.NodeType != NodeType.File)
                return null;

            var container = FindFileOwner(node);
            if (container == null)
                return null;

            return _packFileService.FindFile(node.GetFullPath(), container);
        }
    }
}
