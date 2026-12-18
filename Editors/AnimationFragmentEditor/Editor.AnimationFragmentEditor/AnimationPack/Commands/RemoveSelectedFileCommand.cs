using Shared.Core.Events;

namespace Editors.AnimationFragmentEditor.AnimationPack.Commands
{
    public class RemoveSelectedFileCommand : IAeCommand
    {
        private AnimPackViewModel _editor = null!;

        public void Configure(AnimPackViewModel editor)
        {
            _editor = editor;
        }

        public void Execute()
        {
            var selectedFile = _editor.AnimationPackItems.SelectedItem;
            _editor.AnimationPackItems.PossibleValues.Remove(selectedFile);
            _editor.AnimationPackItems.RefreshFilter();
            _editor.PackEdited(selectedFile);
        }
    }

}
