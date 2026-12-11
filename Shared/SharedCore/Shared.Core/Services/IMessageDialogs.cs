namespace Shared.Core.Services
{
    /// <summary>The dialogs code below the UI can show, such as the pack-file layer.</summary>
    public interface IMessageDialogs
    {
        void ShowDialogBox(string message, string title = "Error");
        ShowMessageBoxResult ShowYesNoBox(string message, string title);
        IWaitCursor ShowWaitCursor();
    }
}
