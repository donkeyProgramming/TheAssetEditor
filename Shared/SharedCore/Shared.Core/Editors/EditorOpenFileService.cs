using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Shared.Core.Editors
{
    /// <summary>Opens files from the open packs in the editor for them, as File > Open File and a double-click in the File
    /// Explorer do.</summary>
    public class EditorOpenFileService(
        IEditorManager editorManager,
        IEditorDatabase editorDatabase,
        IPackFileService packFileService,
        IPackFileDialogs packFileDialogs,
        IMessageDialogs messageDialogs,
        LocalizationManager localizationManager,
        IEnumerable<IFileOpenInterceptor>? interceptors = null)
    {
        private readonly IReadOnlyList<IFileOpenInterceptor> _interceptors = [.. (interceptors ?? [])];
        /// <summary>Asks which file to open, from all the open packs, then opens it.</summary>
        public void OpenFile()
        {
            // Choosing a folder gives a result with no file
            var selection = packFileDialogs.DisplayBrowseDialog([]);
            if (selection.Result && selection.File != null)
                OpenFile(selection.File);
        }

        /// <summary>Switches to the file's tab if it is open, or opens it in a new one, or in the selected one if that is
        /// empty and can be reused (<see cref="IReusableFileEditor"/>). The user picks the editor when more than one can open
        /// it, and is told when none can.</summary>
        public void OpenFile(PackFile file)
        {
            var path = packFileService.GetFullPath(file);
            foreach (var interceptor in _interceptors)
            {
                if (interceptor.CanOpen(file, path) && interceptor.TryOpen(file, path))
                    return;
            }
            if (editorDatabase.HasEditorFor(path))
                editorManager.CreateFromFile(file);
            else
                messageDialogs.ShowDialogBox(string.Format(localizationManager.Get("EditorOpenFileService.NoEditorForFile"), path), localizationManager.Get("EditorOpenFileService.NoEditorForFileTitle"));
        }
    }
}
