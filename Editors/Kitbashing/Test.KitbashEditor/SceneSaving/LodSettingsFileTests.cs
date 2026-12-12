using System.IO;
using System.Text;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using Moq;
using Shared.Core.Games;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace Test.KitbashEditor.SceneSaving
{
    internal class LodSettingsFileTests
    {
        static GeometrySaveSettings NewSettings(int lodCount)
        {
            var settings = new GeometrySaveSettings(new ApplicationSettingsService(Game.Warhammer3)) { NumberOfLodsToGenerate = lodCount };
            settings.RefreshLodSettings();
            return settings;
        }

        static GeometrySaveSettings EditedSettings()
        {
            var settings = NewSettings(3);
            settings.LodGenerationMethod = LodStrategy.Lod0ForAll;
            for (var i = 0; i < 3; i++)
            {
                var lod = settings.LodSettingsPerLod[i];
                lod.CameraDistance = 11 + i;
                lod.QualityLvl = (byte)(3 - i);
                lod.LodRectionFactor = 0.9f - i * 0.25f;
                lod.OptimizeAlpha = i == 1;
                lod.OptimizeVertex = i != 1;
            }
            return settings;
        }

        static void AssertSameLods(GeometrySaveSettings actual, GeometrySaveSettings expected)
        {
            Assert.That(actual.LodGenerationMethod, Is.EqualTo(expected.LodGenerationMethod));
            Assert.That(actual.NumberOfLodsToGenerate, Is.EqualTo(expected.NumberOfLodsToGenerate));
            Assert.That(actual.LodSettingsPerLod, Has.Count.EqualTo(expected.NumberOfLodsToGenerate));
            for (var i = 0; i < expected.NumberOfLodsToGenerate; i++)
            {
                var a = actual.LodSettingsPerLod[i];
                var e = expected.LodSettingsPerLod[i];
                Assert.That(a.CameraDistance, Is.EqualTo(e.CameraDistance), $"LOD {i} distance");
                Assert.That(a.QualityLvl, Is.EqualTo(e.QualityLvl), $"LOD {i} quality");
                Assert.That(a.LodRectionFactor, Is.EqualTo(e.LodRectionFactor), $"LOD {i} reduction");
                Assert.That(a.OptimizeAlpha, Is.EqualTo(e.OptimizeAlpha), $"LOD {i} merge alpha");
                Assert.That(a.OptimizeVertex, Is.EqualTo(e.OptimizeVertex), $"LOD {i} fast anim vertex");
            }
        }

        [Test]
        public void RoundTrip_KeepsStrategyAndEveryLodValue()
        {
            var source = EditedSettings();
            var json = LodSettingsFile.FromSettings(source).ToJson();

            var file = LodSettingsFile.TryParse(json, out var error);
            Assert.That(file, Is.Not.Null, error);

            var target = NewSettings(3);
            file!.ApplyTo(target);
            AssertSameLods(target, source);
        }

        [Test]
        public void Json_NamesTheStrategyAsText()
        {
            var json = LodSettingsFile.FromSettings(EditedSettings()).ToJson();
            Assert.That(json, Does.Contain("\"Lod0ForAll\""));
        }

        [TestCase(1)]
        [TestCase(5)]
        public void Apply_TakesTheFilesLodCount(int targetCount)
        {
            var source = EditedSettings();
            var target = NewSettings(targetCount);

            LodSettingsFile.TryParse(LodSettingsFile.FromSettings(source).ToJson(), out _)!.ApplyTo(target);

            AssertSameLods(target, source);
        }

        [Test]
        public void FromSettings_WritesOnlyTheLodsInUse()
        {
            var settings = NewSettings(4);
            settings.NumberOfLodsToGenerate = 2;   // the list isn't trimmed until a refresh

            Assert.That(LodSettingsFile.FromSettings(settings).Lods, Has.Count.EqualTo(2));
        }

        [TestCase("not json")]
        [TestCase("")]
        [TestCase("null")]
        [TestCase("{}")]
        [TestCase("{\"Lods\":[]}")]
        [TestCase("{\"Lods\":[{},{},{},{},{},{}]}")]
        [TestCase("{\"Lods\":[{\"ReductionFactor\":1.5}]}")]
        [TestCase("{\"Lods\":[{\"CameraDistance\":-1}]}")]
        [TestCase("{\"Lods\":[{\"QualityLevel\":300}]}")]
        [TestCase("{\"LodStrategy\":\"Nonsense\",\"Lods\":[{}]}")]
        [TestCase("{\"Version\":99,\"Lods\":[{}]}")]
        [TestCase("{\"Lods\":[null]}")]
        public void TryParse_RejectsABadFile(string json)
        {
            var file = LodSettingsFile.TryParse(json, out var error);

            Assert.That(file, Is.Null);
            Assert.That(error, Is.Not.Empty);
        }

        [Test]
        public void TryParse_AcceptsAMinimalFile()
        {
            var file = LodSettingsFile.TryParse("{\"Lods\":[{\"CameraDistance\":10,\"ReductionFactor\":1}]}", out var error);

            Assert.That(file, Is.Not.Null, error);
            Assert.That(file!.LodStrategy, Is.EqualTo(LodStrategy.AssetEditor));
        }

        // The service, with the dialogs and the disk mocked

        Mock<IStandardDialogs> _dialogs = null!;
        Mock<IFileSystemAccess> _fileSystem = null!;
        LodSettingsFileService _service = null!;

        [SetUp]
        public void SetUp()
        {
            _dialogs = new Mock<IStandardDialogs>();
            _fileSystem = new Mock<IFileSystemAccess>();
            _service = new LodSettingsFileService(_dialogs.Object, _fileSystem.Object, new LocalizationManager());
        }

        void PickOpenFile(string path, string contents)
        {
            _dialogs.Setup(x => x.ShowSystemOpenFileDialog(false, It.IsAny<string>())).Returns(new SystemOpenFileDialogResult(true, [path]));
            _fileSystem.Setup(x => x.FileReadAllBytes(path)).Returns(Encoding.UTF8.GetBytes(contents));
        }

        [Test]
        public void Service_SaveThenLoad_RestoresTheSettings()
        {
            byte[]? written = null;
            _dialogs.Setup(x => x.ShowSystemSaveFileDialog(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns(new SystemSaveFileDialogResult(true, @"C:\lods.json"));
            _fileSystem.Setup(x => x.FileWriteAllBytes(@"C:\lods.json", It.IsAny<byte[]>())).Callback<string, byte[]>((_, b) => written = b);

            var source = EditedSettings();
            _service.Save(source);
            Assert.That(written, Is.Not.Null);

            PickOpenFile(@"C:\lods.json", Encoding.UTF8.GetString(written!));
            var target = NewSettings(5);
            Assert.That(_service.Load(target), Is.True);

            AssertSameLods(target, source);
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void Service_Save_Cancelled_WritesNothing()
        {
            _dialogs.Setup(x => x.ShowSystemSaveFileDialog(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns(new SystemSaveFileDialogResult(false, null));

            _service.Save(EditedSettings());

            _fileSystem.Verify(x => x.FileWriteAllBytes(It.IsAny<string>(), It.IsAny<byte[]>()), Times.Never);
        }

        [Test]
        public void Service_Load_Cancelled_ChangesNothing()
        {
            _dialogs.Setup(x => x.ShowSystemOpenFileDialog(false, It.IsAny<string>())).Returns(new SystemOpenFileDialogResult(false, []));
            var settings = EditedSettings();
            var expected = EditedSettings();

            Assert.That(_service.Load(settings), Is.False);
            AssertSameLods(settings, expected);
        }

        [Test]
        public void Service_Load_BadFile_ShowsAnErrorAndChangesNothing()
        {
            PickOpenFile(@"C:\bad.json", "{ this is not json");
            var settings = EditedSettings();
            var expected = EditedSettings();

            Assert.That(_service.Load(settings), Is.False);

            AssertSameLods(settings, expected);
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void Service_Load_UnreadableFile_ShowsAnError()
        {
            _dialogs.Setup(x => x.ShowSystemOpenFileDialog(false, It.IsAny<string>())).Returns(new SystemOpenFileDialogResult(true, [@"C:\locked.json"]));
            _fileSystem.Setup(x => x.FileReadAllBytes(@"C:\locked.json")).Throws(new IOException("locked"));

            Assert.That(_service.Load(EditedSettings()), Is.False);
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }
    }
}
