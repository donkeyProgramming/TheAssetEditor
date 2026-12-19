using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles.Utility;

namespace Shared.Core.Services
{
    public interface IStandardDialogs : IMessageDialogs
    {
        SystemOpenFileDialogResult ShowSystemOpenFileDialog(bool multiselect = false, string filter = "All files|*.*");
        SystemSaveFileDialogResult ShowSystemSaveFileDialog(string initialFileName, string filter, string defaultExt);
        SystemBrowseFolderDialogResult ShowSystemFolderBrowserDialog();
        string ShowFolderNameDialog(IEnumerable<string> existingNames, string currentValue = "");

        void ShowExceptionWindow(Exception e, string userInfo = "");
        void ShowErrorViewDialog(string title, ErrorList errorItems, bool modal = true);

        TextInputDialogResult ShowTextInputDialog(string title, string initialText = "");

        // Lets the user pick which root folders and file formats to export. Returns null when cancelled.
        PackExportFilter? ShowPackExportFilterDialog(PackExportAnalysis analysis);
    }

    public record SystemOpenFileDialogResult(bool Result, IReadOnlyList<string> FilePaths);
    public record SystemSaveFileDialogResult(bool Result, string? FilePath);
    public record SystemBrowseFolderDialogResult(bool Result, string? FolderPath);
    public record TextInputDialogResult(bool Result, string Text);

    public enum ShowMessageBoxResult
    {
        OK,
        Cancel,
    }

    public interface IWaitCursor : IDisposable{}
}
