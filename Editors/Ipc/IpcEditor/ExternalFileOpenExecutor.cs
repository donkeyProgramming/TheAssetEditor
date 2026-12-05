using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.ToolCreation;

namespace Editors.Ipc
{
    public class ExternalFileOpenExecutor : IExternalFileOpenExecutor
    {
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly IEditorManager _editorManager;
        private readonly IEditorDatabase _editorDatabase;

        public ExternalFileOpenExecutor(IUiCommandFactory uiCommandFactory, IEditorManager editorManager, IEditorDatabase editorDatabase)
        {
            _uiCommandFactory = uiCommandFactory;
            _editorManager = editorManager;
            _editorDatabase = editorDatabase;
        }

        public async Task OpenAsync(PackFile file, bool bringToFront, bool openInExistingKitbashTab, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var app = Application.Current;
            if (app?.Dispatcher == null)
            {
                OpenOnUiThread(file, bringToFront, openInExistingKitbashTab);
                return;
            }

            if (app.Dispatcher.CheckAccess())
            {
                OpenOnUiThread(file, bringToFront, openInExistingKitbashTab);
                return;
            }

            await app.Dispatcher.InvokeAsync(() => OpenOnUiThread(file, bringToFront, openInExistingKitbashTab));
        }

        private void OpenOnUiThread(PackFile file, bool bringToFront, bool openInExistingKitbashTab)
        {
            // The flag keeps its Kitbash name for the callers that send it. Kitbash is the editor that accepts
            // imported files.
            if (openInExistingKitbashTab && TryImportIntoOpenEditor(file))
            {
                if (bringToFront)
                    BringMainWindowToFront();
                return;
            }

            var command = _uiCommandFactory.Create<OpenEditorCommand>();
            var importEditor = ShouldOpenInImportEditor(file) ? FindImportEditor(file) : null;

            if (importEditor != null)
                command.Execute(file, importEditor.Value);
            else
                command.Execute(file);

            if (bringToFront == false)
                return;

            BringMainWindowToFront();
        }

        private void BringMainWindowToFront()
        {
            var app = Application.Current;
            var window = app?.MainWindow ?? app?.Windows.OfType<Window>().FirstOrDefault();
            if (window == null)
                return;

            if (window.WindowState == WindowState.Minimized)
                window.WindowState = WindowState.Normal;

            window.Activate();
            _ = window.Focus();

            if (window.Topmost == false)
            {
                window.Topmost = true;
                window.Topmost = false;
            }

            window.Activate();
        }

        internal bool TryImportIntoOpenEditor(PackFile file)
        {
            var target = _editorManager.GetAllEditors()
                .OfType<IAcceptsImportedFile>()
                .LastOrDefault(x => x.CanImport(file));
            if (target == null)
                return false;

            target.Import(file);
            _editorManager.SetEditorAsCurrent((IEditorInterface)target);
            return true;
        }

        /// <summary>The editor that accepts imported files of this type, so a mesh sent here opens in Kitbash
        /// without asking which editor to use. Null if no loaded editor does.</summary>
        public EditorId? FindImportEditor(PackFile file)
        {
            var editor = _editorDatabase.GetEditorInfos().FirstOrDefault(info =>
                typeof(IAcceptsImportedFile).IsAssignableFrom(info.ViewModel)
                && info.Extensions.Any(x => string.Equals(x.Extension, file.Extension, StringComparison.InvariantCultureIgnoreCase)));
            return editor?.Id;
        }

        /// <summary>Files that open in the editor that imports them, instead of asking which editor to use.</summary>
        public static bool ShouldOpenInImportEditor(PackFile file)
        {
            return string.Equals(file.Extension, ".wsmodel", StringComparison.InvariantCultureIgnoreCase)
                || string.Equals(file.Extension, ".variantmeshdefinition", StringComparison.InvariantCultureIgnoreCase);
        }
    }
}
