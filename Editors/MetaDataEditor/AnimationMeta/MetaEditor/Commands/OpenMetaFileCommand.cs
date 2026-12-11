using Editors.AnimationMeta.Presentation;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;

namespace Editors.AnimationMeta.MetaEditor.Commands
{
    // A META file picked from the loaded packs, the way a tab opened from the Tools menu gets one
    class OpenMetaFileCommand : IAeCommand
    {
        private readonly IStandardDialogs _standardDialogs;
        private readonly IPackFileDialogs _packFileDialogs;

        void IAeCommand.Execute() => throw new NotSupportedException("Use Execute(MetaDataEditorViewModel) instead.");

        public OpenMetaFileCommand(IStandardDialogs standardDialogs, IPackFileDialogs packFileDialogs)
        {
            _standardDialogs = standardDialogs;
            _packFileDialogs = packFileDialogs;
        }

        public void Execute(MetaDataEditorViewModel editor)
        {
            if (editor.HasUnsavedChanges && _standardDialogs.ShowYesNoBox($"{editor.DisplayName} has edits that are not saved. Open another file and lose them?", "Unsaved edits") != ShowMessageBoxResult.OK)
                return;
            var result = _packFileDialogs.DisplayBrowseDialog([".anm.meta", ".snd.meta", ".meta"]);
            if (result.Result && result.File != null)
                editor.LoadFile(result.File);
        }
    }
}
