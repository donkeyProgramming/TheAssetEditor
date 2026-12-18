using Editors.AnimationMeta.Presentation;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.GameFormats.AnimationMeta.Parsing;

namespace Editors.AnimationMeta.MetaEditor.Commands
{
    class SaveCommand : IAeCommand
    {
        private readonly ILogger _logger = Logging.Create<SaveCommand>();
        private readonly IPackFileService _packFileService;
        private readonly IEventHub _eventHub;
        private readonly IFileSaveService _packFileSaveService;
        private readonly IStandardDialogs _standardDialogs;
        private readonly MetaDataFileParser _metaDataFileParser;

        void IAeCommand.Execute() => throw new NotSupportedException("Use Save(MetaDataEditorViewModel) or SaveAs(MetaDataEditorViewModel) instead.");

        public SaveCommand(IPackFileService packFileService, IEventHub eventHub, IFileSaveService packFileSaveService, IStandardDialogs standardDialogs, MetaDataFileParser metaDataFileParser)
        {
            _packFileService = packFileService;
            _eventHub = eventHub;
            _packFileSaveService = packFileSaveService;
            _standardDialogs = standardDialogs;
            _metaDataFileParser = metaDataFileParser;
        }

        public bool Save(MetaDataEditorViewModel editor) =>
            Save(editor, bytes => _packFileSaveService.SaveOpenFile(editor.CurrentFile, ExtensionOf(editor.CurrentFile!), bytes));

        public bool SaveAs(MetaDataEditorViewModel editor) =>
            Save(editor, bytes => _packFileSaveService.SaveAs(ExtensionOf(editor.CurrentFile!), bytes));

        bool Save(MetaDataEditorViewModel editor, Func<byte[], PackFile?> save)
        {
            if (editor.ParsedFile == null || editor.CurrentFile == null)
                return false;

            // Ensure there are no errors
            foreach (var tag in editor.Tags)
            {
                var currentErrorMessage = tag.HasError();
                if (string.IsNullOrWhiteSpace(currentErrorMessage) == false)
                {
                    _standardDialogs.ShowDialogBox($"Unable to save : {currentErrorMessage}");
                    return false;
                }
            }

            // Save the file
            _logger.Here().Information("Creating metadata file. TagCount=" + editor.Tags.Count + " " + editor.CurrentFile.Name);

            var bytes = _metaDataFileParser.GenerateBytes(editor.MetaDataFileVersion, editor.ParsedFile);
            _logger.Here().Information("Saving");
            var res = save(bytes);
            if (res == null)
                return false;

            editor.CurrentFile = res;
            editor.DisplayName = res.Name;
            editor.HasUnsavedChanges = false;

            _logger.Here().Information("Creating metadata file complete");
            var saveEvent = new ScopedFileSavedEvent()
            {
                FileOwner = editor,
                NewPath = _packFileService.GetFullPath(res),
            };
            _eventHub.Publish(saveEvent);

            return true;
        }

        // An animation's and a sound's META keep their kind: Path.GetExtension gives ".meta" for both
        static string ExtensionOf(PackFile file) =>
            new[] { ".anm.meta", ".snd.meta" }.FirstOrDefault(x => file.Name.EndsWith(x, StringComparison.OrdinalIgnoreCase)) ?? ".meta";
    }
}
