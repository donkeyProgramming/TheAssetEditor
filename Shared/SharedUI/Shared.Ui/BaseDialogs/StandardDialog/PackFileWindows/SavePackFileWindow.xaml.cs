using System.ComponentModel;
using System.Windows;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Utility;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;
using Shared.Ui.Common;

namespace Shared.Ui.BaseDialogs.StandardDialog.PackFile
{
    public partial class SavePackFileWindow : Window, IDisposable, INotifyPropertyChanged
    {
        private static readonly ILogger s_logger = Logging.Create<SavePackFileWindow>();
        readonly IPackFileService _packfileService;
        readonly IReadOnlyList<string> _extensions;

        public Core.PackFiles.Models.PackFile SelectedFile { get; set; }
        public PackFileBrowserViewModel ViewModel { get; set; }

        TreeNode _selectedNode;
        string _currentFileName;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string CurrentFileName { get => _currentFileName; set { _currentFileName = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("CurrentFileName")); SelectedFile = null; } }


        public string FilePath { get; private set; }

        public SavePackFileWindow(IPackFileService packfileService, PackFileTreeViewFactory packFileBrowserBuilder, List<string> extensions)
        {
            _packfileService = packfileService;
            _extensions = extensions;
            ViewModel = packFileBrowserBuilder.Create(ContextMenuType.Simple, showCaFiles: false, showFoldersOnly: false);
            ViewModel.Filter.SetExtensions(extensions);
            ViewModel.FileOpen += ViewModel_FileOpen;
            ViewModel.NodeSelected += ViewModel_FileSelected;
            InitializeComponent();
            DataContext = this;
        }

        private void ViewModel_FileSelected(TreeNode node)
        {
            _selectedNode = node;
            SelectedFile = ViewModel.FindPackFile(node);

            if (SelectedFile == null)
                CurrentFileName = "";
            else
                CurrentFileName = SelectedFile.Name;
        }

        private void ViewModel_FileOpen(Core.PackFiles.Models.PackFile file)
        {
            SelectedFile = file;
            Button_Click(null, null);
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(CurrentFileName))
            {
                s_logger.Here().Warning("Save pack file dialog was confirmed without a file name");
                MessageBox.Show(LocExtension.GetText("Dialog.SavePackFile.NoName"), LocExtension.GetText("Dialog.ErrorTitle"));
                return;
            }

            var path = BuildTargetPath(_selectedNode, SelectedFile, CurrentFileName, _extensions, _packfileService).ToLower();
            if (FindFileToReplace(path, _packfileService) is { } existing)
            {
                if (MessageBox.Show(string.Format(LocExtension.GetText("Dialog.SavePackFile.ConfirmReplace"), existing.Name), LocExtension.GetText("Dialog.SavePackFile.ConfirmReplaceTitle"), MessageBoxButton.YesNo) == MessageBoxResult.No)
                {
                    s_logger.Here().Information($"Save pack file dialog replace declined for '{path}'");
                    return;
                }
            }

            FilePath = path;
            s_logger.Here().Information($"Save pack file dialog accepted path '{FilePath}'");
            DialogResult = true;
            Close();
        }

        public void Dispose()
        {
            ViewModel.FileOpen -= ViewModel_FileOpen;
            ViewModel.NodeSelected -= ViewModel_FileSelected;
            ViewModel.Dispose();
            ViewModel = null;
            DataContext = null;
        }

        internal static string BuildTargetPath(TreeNode? selectedNode, Core.PackFiles.Models.PackFile? selectedFile, string currentFileName, IReadOnlyList<string> extensions, IPackFileService packfileService)
        {
            if (selectedFile != null)
                return packfileService.GetFullPath(selectedFile);

            var directoryPath = GetSelectedDirectoryPath(selectedNode);
            var normalizedFileName = currentFileName.Replace('/', '\\').Trim().TrimStart('\\');
            var path = string.IsNullOrWhiteSpace(directoryPath)
                ? normalizedFileName
                : directoryPath + "\\" + normalizedFileName;
            if (extensions.Count == 0 || extensions.Any(x => path.EndsWith(x, StringComparison.OrdinalIgnoreCase)))
                return path;

            return PathNormalization.WithExtension(path, extensions[0]);
        }

        // Saving goes to the active pack or project, whichever pack the folder or file was picked in
        internal static Core.PackFiles.Models.PackFile? FindFileToReplace(string path, IPackFileService packfileService)
        {
            var activeContainer = packfileService.GetActiveContainer();
            return activeContainer == null ? null : packfileService.FindFile(path, activeContainer);
        }

        private static string GetSelectedDirectoryPath(TreeNode? selectedNode)
        {
            if (selectedNode == null || selectedNode.NodeType == NodeType.Root)
                return string.Empty;

            if (selectedNode.NodeType == NodeType.File)
                return PathNormalization.NormalizeDirectoryPath(System.IO.Path.GetDirectoryName(selectedNode.GetFullPath()));

            return PathNormalization.NormalizeDirectoryPath(selectedNode.GetFullPath());
        }
    }
}
