using Editors.AnimationMeta.Presentation;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.Core.ToolCreation;

namespace Editors.AnimationMeta.MetaEditor.Commands
{
    // A META file picked from the loaded packs, the way a tab opened from the Tools menu gets one
    class OpenMetaFileCommand : IAeCommand
    {
        private readonly UnsavedChangesGuard _unsavedChanges;
        private readonly IPackFileDialogs _packFileDialogs;

        void IAeCommand.Execute() => throw new NotSupportedException("Use Execute(MetaDataEditorViewModel) instead.");

        public OpenMetaFileCommand(UnsavedChangesGuard unsavedChanges, IPackFileDialogs packFileDialogs)
        {
            _unsavedChanges = unsavedChanges;
            _packFileDialogs = packFileDialogs;
        }

        public void Execute(MetaDataEditorViewModel editor)
        {
            if (!_unsavedChanges.MayReplace(editor))
                return;
            var result = _packFileDialogs.DisplayBrowseDialog([".anm.meta", ".snd.meta", ".meta"]);
            if (result.Result && result.File != null)
                editor.LoadFile(result.File);
        }
    }
}
