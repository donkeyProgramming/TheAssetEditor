using Shared.Core.PackFiles;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.StandardDialog.PackFile;

namespace Shared.Ui.BaseDialogs.StandardDialog
{
    public class PackFileDialogs : IPackFileDialogs
    {
        private readonly PackFileTreeViewFactory _packFileBrowserBuilder;

        public PackFileDialogs(PackFileTreeViewFactory packFileBrowserBuilder)
        {
            _packFileBrowserBuilder = packFileBrowserBuilder;
        }

        public SaveDialogResult DisplaySaveDialog(IPackFileService pfs, List<string> extensions)
        {
            using var browser = new SavePackFileWindow(pfs, _packFileBrowserBuilder);
            browser.ViewModel.Filter.SetExtensions(extensions);

            if (browser.ShowDialog() == true)
                return new SaveDialogResult(true, browser.SelectedFile, browser.FilePath);

            return new SaveDialogResult(false, null, null);
        }

        public BrowseDialogResultFile DisplayBrowseDialog(List<string> extensions) => DisplayBrowseDialog(extensions, null);

        public BrowseDialogResultFile DisplayBrowseDialog(List<string> extensions, Func<string, bool>? pathFilter)
        {
            using var browser = new PackFileBrowserWindow(_packFileBrowserBuilder, extensions, showCaFiles: true, showFoldersOnly: false, pathFilter);

            var saveResult = browser.ShowDialog();
            var output = new BrowseDialogResultFile(saveResult, browser.SelectedFile);
            return output;
        }

        public BrowseDialogResultFolder DisplayBrowseFolderDialog()
        {
            using var browser = new PackFileBrowserWindow(_packFileBrowserBuilder, null, showCaFiles: false, showFoldersOnly: true);

            var saveResult = browser.ShowDialog();
            var output = new BrowseDialogResultFolder(saveResult, browser.SelectedFolder);
            return output;
        }
    }
}
