using System.Windows;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs.StandardDialog
{
    // Takes nothing from the container: the services that StandardDialogs is built from use it
    public class MessageDialogs : IMessageDialogs
    {
        public void ShowDialogBox(string message, string title = "Error") => MessageBox.Show(message, title);

        public ShowMessageBoxResult ShowYesNoBox(string message, string title)
        {
            var result = MessageBox.Show(message, title, MessageBoxButton.YesNo);
            return result == MessageBoxResult.Yes ? ShowMessageBoxResult.OK : ShowMessageBoxResult.Cancel;
        }

        public IWaitCursor ShowWaitCursor() => new AeWaitCursor();
    }
}
