namespace Shared.Core.Services
{
    /// <summary>The dialogs code below the UI can show. It is split from <see cref="IStandardDialogs"/>, whose pack-file
    /// browser needs <see cref="PackFiles.IPackFileService"/>, so that the pack-file layer can use it too.</summary>
    public interface IMessageDialogs
    {
        void ShowDialogBox(string message, string title = "Error");
        ShowMessageBoxResult ShowYesNoBox(string message, string title);
        IWaitCursor ShowWaitCursor();
    }
}
