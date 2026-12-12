using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.GameFormats.AnimationPack;
using Shared.Ui.BaseDialogs;


namespace Editors.AnimationFragmentEditor.AnimationPack.Commands
{
    public class CreateExampleAnimationDbCommand : IAeCommand
    {
        private readonly IFileSaveService _saveHelper;
        private readonly IPackFileService _pfs;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;

        void IAeCommand.Execute() => throw new NotSupportedException("Use specific methods instead.");

        public CreateExampleAnimationDbCommand(IFileSaveService saveHelper, IPackFileService pfs, IStandardDialogs standardDialogs, LocalizationManager localizationManager)
        {
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            _saveHelper = saveHelper;
            _pfs = pfs;
        }

        public PackFile? CreateAnimationDbWarhammer3()
        {
            var window = new TextInputWindow("New AnimPack name", "");
            if (window.ShowDialog() == true)
                return CreateAnimationDbWarhammer3(window.TextValue);
            return null;
        }

        static string GenerateWh3AnimPackName(string name)
        {
            var fileName = SaveUtility.EnsureEnding(name, ".animpack");
            var filePath = @"animations/database/battle/bin/" + fileName;
            return filePath;
        }

        PackFile? CreateAnimationDbWarhammer3(string name)
        {
            var filePath = GenerateWh3AnimPackName(name);

            if (!SaveUtility.IsFilenameUnique(_pfs, filePath))
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("AnimPackEditor.FileExists"), filePath), _localizationManager.Get("Dialog.ErrorTitle"));
                return null;
            }

            var animPack = new AnimationPackFileDatabase("Placeholder");
            return _saveHelper.Save(filePath, AnimationPackSerializer.ConvertToBytes(animPack), false);
        }

        public void CreateAnimationDb3k()
        {
            var window = new TextInputWindow("New AnimPack name", "");
            if (window.ShowDialog() == true)
            {
                var fileName = SaveUtility.EnsureEnding(window.TextValue, ".animpack");
                var filePath = @"animations/database/battle/bin/" + fileName;
                if (!SaveUtility.IsFilenameUnique(_pfs, filePath))
                {
                    _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("AnimPackEditor.FileExists"), filePath), _localizationManager.Get("Dialog.ErrorTitle"));
                    return;
                }

                // Create dummy data
                var animPack = new AnimationPackFileDatabase("Placeholder");
                _saveHelper.Save(filePath, AnimationPackSerializer.ConvertToBytes(animPack), false);
            }
        }


     
    }
}
