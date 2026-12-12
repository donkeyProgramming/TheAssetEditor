using CommunityToolkit.Diagnostics;
using Editors.AnimationMeta.Presentation;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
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

        void IAeCommand.Execute() => throw new NotSupportedException("Use Execute(MetaDataEditorViewModel) instead.");

        public SaveCommand(IPackFileService packFileService, IEventHub eventHub, IFileSaveService packFileSaveService, IStandardDialogs standardDialogs, MetaDataFileParser metaDataFileParser)
        {
            _packFileService = packFileService;
            _eventHub = eventHub;
            _packFileSaveService = packFileSaveService;
            _standardDialogs = standardDialogs;
            _metaDataFileParser = metaDataFileParser;
        }

        public bool Execute(MetaDataEditorViewModel controller)
        {
            Guard.IsNotNull(controller.ParsedFile, $"{nameof(controller.ParsedFile)} - Can not save when no file is loaded");
            Guard.IsNotNull(controller.CurrentFile, $"{nameof(controller.CurrentFile)} - Can not save when no file is loaded");

            // Ensure there are no errors
            foreach (var tag in controller.Tags)
            {
                var currentErrorMessage = tag.HasError();
                if (string.IsNullOrWhiteSpace(currentErrorMessage) == false)
                {
                    _standardDialogs.ShowDialogBox($"Unable to save : {currentErrorMessage}");
                    return false;
                }
            }

            // Save the file
            _logger.Here().Information("Creating metadata file. TagCount=" + controller.Tags.Count + " " + controller.CurrentFile.Name);

            var bytes = _metaDataFileParser.GenerateBytes(controller.MetaDataFileVersion, controller.ParsedFile);
            _logger.Here().Information("Saving");
            var res = _packFileSaveService.SaveOpenFile(controller.CurrentFile, System.IO.Path.GetExtension(controller.CurrentFile.Name), bytes);
            if (res == null)
                return false;

            controller.CurrentFile = res;
            controller.DisplayName = res.Name;
            controller.HasUnsavedChanges = false;

            _logger.Here().Information("Creating metadata file complete");
            var saveEvent = new ScopedFileSavedEvent()
            {
                FileOwner = controller,
                NewPath = _packFileService.GetFullPath(res),
            };
            _eventHub.Publish(saveEvent);
            
            return true;
        }
    }
}

