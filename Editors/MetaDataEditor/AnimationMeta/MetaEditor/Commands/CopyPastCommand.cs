using Editors.AnimationMeta.Presentation;
using Shared.Core.Events;
using Shared.Core.Misc;
using Shared.Core.Services;
using Shared.GameFormats.AnimationMeta.Parsing;

namespace Editors.AnimationMeta.MetaEditor.Commands
{
    public class MetaDataTagCopyItem : ICopyPastItem
    {
        public string Description => "Copy object for MetaDataTag";
        public List<ParsedMetadataAttribute> Items { get; set; } = [];
    }

    class CopyPastCommand : IAeCommand
    {
        private readonly CopyPasteManager _copyPasteManager;
        private readonly IStandardDialogs _standardDialogs;

        public CopyPastCommand(CopyPasteManager copyPasteManager, IStandardDialogs standardDialogs)
        {
            _copyPasteManager = copyPasteManager;
            _standardDialogs = standardDialogs;
        }

        void IAeCommand.Execute() => throw new NotSupportedException("Use ExecuteCopy or ExecutePaste instead.");

        public void ExecuteCopy(MetaDataEditorViewModel controller)
        {
            var selectedTags = controller.Tags
                .Where(x => x.IsSelected)
                .ToList();

            // Check for errors
            foreach (var tag in selectedTags)
            {
                if (string.IsNullOrWhiteSpace(tag.HasError()) == false || tag._input == null)
                {
                    _standardDialogs.ShowDialogBox($"Can not copy object due to: {tag.HasError()}");
                    return;
                }
            }

            var copyPastItem = new MetaDataTagCopyItem();
            foreach (var item in selectedTags)
            {
                var copy = ReflectionHelper.CreateShallowCopy(item._input);
                copyPastItem.Items.Add(copy);

            }
            _copyPasteManager.SetCopyItem(copyPastItem);
        }

        public bool CanPaste(MetaDataEditorViewModel controller) =>
            controller.ParsedFile != null && _copyPasteManager.GetPasteObject<MetaDataTagCopyItem>() != null;

        public void ExecutePaste(MetaDataEditorViewModel controller)
        {
            var pastObject = _copyPasteManager.GetPasteObject<MetaDataTagCopyItem>();
            if (controller.ParsedFile == null || pastObject == null)
                return;

            // A copy for each paste, or editing one pasted entry would change them all
            foreach (var item in pastObject.Items)
                controller.ParsedFile.Attributes.Add(ReflectionHelper.CreateShallowCopy(item)!);

            controller.UpdateView();
        }
    }
}

