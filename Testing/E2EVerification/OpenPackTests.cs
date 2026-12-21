using AssetEditor.UiCommands;
using Moq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // Opening a pack, from File ▸ Open Pack or from Windows
    public class OpenPackTests
    {
        private string _dataDir = null!;
        private string _packPath = null!;
        private ApplicationSettingsService _settings = null!;
        private Mock<IPackFileService> _packFileService = null!;
        private Mock<IPackFileContainerLoader> _loader = null!;
        private Mock<IStandardDialogs> _dialogs = null!;
        private Mock<IUiCommandFactory> _uiCommandFactory = null!;

        [SetUp]
        public void Setup()
        {
            _dataDir = Path.Combine(Path.GetTempPath(), "OpenPack_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dataDir);
            _packPath = Path.Combine(_dataDir, "mymod.pack");
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { [@"db\units.tsv"] = "units" });

            _settings = new ApplicationSettingsService(Game.Warhammer3);
            _packFileService = new Mock<IPackFileService>();
            _loader = new Mock<IPackFileContainerLoader>();
            _dialogs = new Mock<IStandardDialogs>();
            _uiCommandFactory = new Mock<IUiCommandFactory>();
            _uiCommandFactory.Setup(x => x.Create(It.IsAny<Action<ImportReferencePackCommand>?>())).Returns((Action<ImportReferencePackCommand>? configure) =>
            {
                var command = CreateReadOnlyCommand();
                configure?.Invoke(command);
                return command;
            });
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_dataDir, true);

        private ImportReferencePackCommand CreateReadOnlyCommand() => new(_packFileService.Object, _loader.Object, _dialogs.Object, new LocalizationManager());

        private OpenPackCommand CreateCommand() => new(_uiCommandFactory.Object, _dialogs.Object, _loader.Object, _settings);

        [Test]
        public void Open_pack_opens_it_read_only()
        {
            var container = new Mock<IPackFileContainer>().Object;
            _loader.Setup(x => x.CreateFromPackFile(PackFileContainerType.Normal, _packPath, true)).Returns(container);

            CreateCommand().Open(_packPath);

            _packFileService.Verify(x => x.AddContainer(container, false), Times.Once);
        }

        [Test]
        public void A_game_pack_opens_read_only_even_when_always_editing_packs_directly()
        {
            var container = new Mock<IPackFileContainer>().Object;
            _loader.Setup(x => x.IsGamePack(_packPath)).Returns(true);
            _loader.Setup(x => x.CreateFromPackFile(PackFileContainerType.Normal, _packPath, true)).Returns(container);
            _settings.CurrentSettings.AlwaysEditPacksDirectly = true;

            CreateCommand().Open(_packPath);

            _packFileService.Verify(x => x.AddContainer(container, false), Times.Once);
            _uiCommandFactory.Verify(x => x.Create(It.IsAny<Action<OpenPackForEditingCommand>?>()), Times.Never);
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void A_pack_that_no_longer_exists_is_not_opened()
        {
            File.Delete(_packPath);

            var command = CreateReadOnlyCommand();
            command.Configure(_packPath);
            command.Execute();

            _loader.VerifyNoOtherCalls();
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }
    }
}
