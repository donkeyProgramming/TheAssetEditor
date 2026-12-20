using System.IO;
using System.Windows;
using Shared.Core.DependencyInjection;
using Shared.Core.Editors;
using Shared.Core.ErrorHandling;
using Shared.Core.ErrorHandling.Exceptions;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.ErrorListDialog;
using Shared.Ui.BaseDialogs.PackExportFilterDialog;
using Shared.Ui.BaseDialogs.StandardDialog.ExceptionHandling;

namespace Shared.Ui.BaseDialogs.StandardDialog
{
    public class StandardDialogs : MessageDialogs, IStandardDialogs
    {
        private readonly IExceptionService _exceptionService;
        private readonly IScopeRepository _scopeRepository;
        private readonly IEventHub _eventHub;
        private readonly ScopeToken _scopeToken;
        private readonly LocalizationManager _localizationManager;

        public StandardDialogs(IExceptionService exceptionService, IScopeRepository scopeRepository, IEventHub eventHub, ScopeToken scopeToken, LocalizationManager localizationManager)
        {
            _exceptionService = exceptionService;
            _scopeRepository = scopeRepository;
            _eventHub = eventHub;
            _scopeToken = scopeToken;
            _localizationManager = localizationManager;
        }

        public SystemOpenFileDialogResult ShowSystemOpenFileDialog(bool multiselect = false, string filter = "All files|*.*")
        {
            using var dialog = new System.Windows.Forms.OpenFileDialog
            {
                Multiselect = multiselect,
                Filter = filter
            };

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                return new SystemOpenFileDialogResult(true, dialog.FileNames);

            return new SystemOpenFileDialogResult(false, Array.Empty<string>());
        }

        public SystemSaveFileDialogResult ShowSystemSaveFileDialog(string initialFileName, string filter, string defaultExt)
        {
            using var dialog = new System.Windows.Forms.SaveFileDialog
            {
                FileName = initialFileName,
                Filter = filter,
                DefaultExt = defaultExt
            };

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                return new SystemSaveFileDialogResult(true, dialog.FileName);

            return new SystemSaveFileDialogResult(false, null);
        }

        public SystemBrowseFolderDialogResult ShowSystemFolderBrowserDialog()
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog();

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                return new SystemBrowseFolderDialogResult(true, dialog.SelectedPath);

            return new SystemBrowseFolderDialogResult(false, null);
        }

        public string ShowFolderNameDialog(IEnumerable<string> existingNames, string currentValue = "")
        {
            var isInputCorrect = false;
            var dialogTextBoxValue = currentValue;
            var normalizedExistingNames = new HashSet<string>(existingNames.Select(x => x.ToLower().Trim()));

            while (!isInputCorrect)
            {
                isInputCorrect = true;
                var window = new TextInputWindow(_localizationManager.Get("Dialog.FolderName.Title"), dialogTextBoxValue, true);

                if (window.ShowDialog() == false)
                    return string.Empty;

                dialogTextBoxValue = window.TextValue;
                var newFolderName = window.TextValue.ToLower().Trim();

                if (string.IsNullOrWhiteSpace(newFolderName))
                {
                    ShowFolderNameError("Dialog.FolderName.Empty");
                    isInputCorrect = false;
                }

                if (isInputCorrect && normalizedExistingNames.Contains(newFolderName))
                {
                    ShowFolderNameError("Dialog.FolderName.Exists", newFolderName);
                    isInputCorrect = false;
                }

                if (isInputCorrect)
                {
                    var listOfInvalidChars = Path.GetInvalidFileNameChars();
                    foreach (var c in newFolderName)
                    {
                        if (listOfInvalidChars.Contains(c))
                        {
                            ShowFolderNameError("Dialog.FolderName.InvalidCharacter", c);
                            isInputCorrect = false;
                            break;
                        }
                    }
                }

                if (isInputCorrect && PathNormalization.IsValidName(newFolderName) == false)
                {
                    ShowFolderNameError("Dialog.FolderName.Invalid", newFolderName);
                    isInputCorrect = false;
                }

                if (isInputCorrect)
                    return newFolderName;
            }

            return string.Empty;
        }

        void ShowFolderNameError(string key, params object[] args) =>
            ShowDialogBox(string.Format(_localizationManager.Get(key), args), _localizationManager.Get("Dialog.ErrorTitle"));

        public void ShowExceptionWindow(Exception e, string userInfo = "")
        {
            if (e is GameMismatchException or InvalidProjectPathException)
            {
                var message = string.IsNullOrWhiteSpace(userInfo) ? e.Message : userInfo + "\n\n" + e.Message;
                ShowDialogBox(message, _localizationManager.Get("Dialog.ErrorTitle"));
                return;
            }

            var extendedException = _exceptionService.Create(e);
            var errorWindow = new CustomExceptionWindow(extendedException, this, _eventHub, _scopeToken, _scopeRepository);
            errorWindow.Owner = ErrorWindowOwner(errorWindow, Application.Current.MainWindow);
            errorWindow.ShowDialog();
        }

        // Null until the main window shows: WPF throws when a window that never did is made an owner, so an error while
        // the main window is set up would close AE without a word. The first window made is the main window, if there is
        // no other, so that can be the error window itself.
        public static Window? ErrorWindowOwner(Window errorWindow, Window? mainWindow) =>
            mainWindow != null && mainWindow != errorWindow && mainWindow.IsVisible ? mainWindow : null;

        public void ShowErrorViewDialog(string title, ErrorList errorItems, bool modal = true)
        {
            ErrorListWindow.ShowDialog(title, errorItems, modal);
        }

        public TextInputDialogResult ShowTextInputDialog(string title, string initialText = "")
        {
            var window = new TextInputWindow(title, initialText);
            var result = window.ShowDialog();

            return new TextInputDialogResult(result!.Value, window.TextValue);
        }

        public PackExportFilter? ShowPackExportFilterDialog(PackExportAnalysis analysis)
        {
            var viewModel = new PackExportFilterViewModel(analysis, _localizationManager);
            var window = new PackExportFilterWindow(viewModel);
            return window.ShowDialog() == true ? viewModel.CreateFilter() : null;
        }


        // Show Editor?
    }
}
