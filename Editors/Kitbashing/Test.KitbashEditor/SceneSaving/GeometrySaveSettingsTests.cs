using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using Editors.KitbasherEditor.Services.SceneSaving.Material;
using Moq;
using Shared.Core.Games;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel.LodHeader;

namespace Test.KitbashEditor.SceneSaving
{
    internal class GeometrySaveSettingsTests
    {
        [TestCase]
        public void Initialize_Wh3()
        {
            // Arrange
            var gameSettings = new ApplicationSettingsService(GameTypeEnum.Warhammer3);

            // Act
            var saveSettings = new GeometrySaveSettings(gameSettings);

            // Assert
            Assert.That(saveSettings.GeometryOutputType, Is.EqualTo(GeometryStrategy.Rmv7));
            Assert.That(saveSettings.MaterialOutputType, Is.EqualTo(MaterialStrategy.WsModel_Warhammer3));
            Assert.That(saveSettings.LodGenerationMethod, Is.EqualTo(LodStrategy.AssetEditor));
        }

        [TestCase(GameTypeEnum.Pharaoh)]
        [TestCase(GameTypeEnum.PharaohDynasties)]
        public void Initialize_BothPharaohGames(GameTypeEnum game)
        {
            var saveSettings = new GeometrySaveSettings(new ApplicationSettingsService(game));

            Assert.That(saveSettings.GeometryOutputType, Is.EqualTo(GeometryStrategy.Rmv7));
            Assert.That(saveSettings.MaterialOutputType, Is.EqualTo(MaterialStrategy.WsModel_Pharaoh));
        }

        [TestCase]
        public void Initialize_OldGame()
        {
            // Arrange
            var gameSettings = new ApplicationSettingsService(GameTypeEnum.Rome2);

            // Act
            var saveSettings = new GeometrySaveSettings(gameSettings);

            // Assert
            Assert.That(saveSettings.GeometryOutputType, Is.EqualTo(GeometryStrategy.Rmv6));
            Assert.That(saveSettings.MaterialOutputType, Is.EqualTo(MaterialStrategy.None));
            Assert.That(saveSettings.LodGenerationMethod, Is.EqualTo(LodStrategy.AssetEditor));
        }


        [TestCase]
        public void InitializeLodSettings_2_LodsFromHeader()
        {
            // Arrange
            var gameSettings = new ApplicationSettingsService(GameTypeEnum.Rome2);
            RmvLodHeader[] lodHeader = [
                new Mock<RmvLodHeader>().Object,
                new Mock<RmvLodHeader>().Object];

            // Act
            var saveSettings = new GeometrySaveSettings(gameSettings);
            saveSettings.InitializeLodSettings(lodHeader);

            // Assert
            AssertLodHeaderSettings(saveSettings, 2, [false, false]);
        }

        [TestCase]
        public void InitializeLodSettings_4_LodsFromHeader()
        {
            // Arrange
            var gameSettings = new ApplicationSettingsService(GameTypeEnum.Rome2);
            RmvLodHeader[] lodHeader = [
                new Mock<RmvLodHeader>().Object,
                new Mock<RmvLodHeader>().Object,
                new Mock<RmvLodHeader>().Object,
                new Mock<RmvLodHeader>().Object ];

            // Act
            var saveSettings = new GeometrySaveSettings(gameSettings);
            saveSettings.InitializeLodSettings(lodHeader);

            // Assert
            AssertLodHeaderSettings(saveSettings, 4, [false, false, true, true]);
        }


        [TestCase]
        public void InitializeLodSettings_RefreshNumberOfLods_2()
        {
            // Arrange
            var gameSettings = new ApplicationSettingsService(GameTypeEnum.Rome2);
            RmvLodHeader[] lodHeader = [
                new Mock<RmvLodHeader>().Object,
                new Mock<RmvLodHeader>().Object,
                new Mock<RmvLodHeader>().Object,
                new Mock<RmvLodHeader>().Object ];

            // Act
            var saveSettings = new GeometrySaveSettings(gameSettings);
            saveSettings.InitializeLodSettings(lodHeader);
            saveSettings.NumberOfLodsToGenerate = 2;
            saveSettings.RefreshLodSettings();

            // Assert
            AssertLodHeaderSettings(saveSettings, 2, [false, false]);
        }

        [TestCase]
        public void InitializeLodSettings_RefreshNumberOfLods_5()
        {
            // Arrange
            var gameSettings = new ApplicationSettingsService(GameTypeEnum.Rome2);
            RmvLodHeader[] lodHeader = [
                new Mock<RmvLodHeader>().Object,
                new Mock<RmvLodHeader>().Object,
                new Mock<RmvLodHeader>().Object,
                new Mock<RmvLodHeader>().Object ];

            // Act
            var saveSettings = new GeometrySaveSettings(gameSettings);
            saveSettings.InitializeLodSettings(lodHeader);
            saveSettings.NumberOfLodsToGenerate = 5;
            saveSettings.RefreshLodSettings();

            // Assert
            AssertLodHeaderSettings(saveSettings, 5, [false, false, true, true, true]);
        }


        [TestCase]
        public void RefreshLodSettings_4_Lods_UsesVanillaDefaults()
        {
            // Arrange
            var saveSettings = new GeometrySaveSettings(new ApplicationSettingsService(GameTypeEnum.Warhammer3));
            saveSettings.NumberOfLodsToGenerate = 4;

            // Act
            saveSettings.RefreshLodSettings();

            // Assert: the most common vanilla WH3 unit model setup
            var lods = saveSettings.LodSettingsPerLod;
            Assert.That(lods.Select(x => x.CameraDistance), Is.EqualTo(new float[] { 10, 20, 30, 10000 }));
            Assert.That(lods.Select(x => x.QualityLvl), Is.EqualTo(new byte[] { 2, 0, 0, 0 }));
            Assert.That(lods.Select(x => x.LodRectionFactor), Is.EqualTo(new float[] { 1, 0.65f, 0.3f, 0.1f }));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(5)]
        public void RefreshLodSettings_LastLodIsUsedAtAnyDistance(int lodCount)
        {
            // Arrange
            var saveSettings = new GeometrySaveSettings(new ApplicationSettingsService(GameTypeEnum.Warhammer3));
            saveSettings.NumberOfLodsToGenerate = lodCount;

            // Act
            saveSettings.RefreshLodSettings();

            // Assert (WH3 is an RMV2 v7 game)
            var lods = saveSettings.LodSettingsPerLod;
            Assert.That(lods.Last().CameraDistance, Is.EqualTo(GeometrySaveSettings.LastLodCameraDistance));
            Assert.That(lods.Select(x => x.CameraDistance), Is.Ordered.Ascending);
            Assert.That(lods.Select(x => x.LodRectionFactor), Is.Ordered.Descending);
        }

        [TestCase(GameTypeEnum.Rome2)]
        [TestCase(GameTypeEnum.Attila)]
        public void RefreshLodSettings_Rmv6Game_UsesRome2EraDistances(GameTypeEnum game)
        {
            // Arrange
            var saveSettings = new GeometrySaveSettings(new ApplicationSettingsService(game));
            Assert.That(saveSettings.GeometryOutputType, Is.EqualTo(GeometryStrategy.Rmv6), "Precondition");
            saveSettings.NumberOfLodsToGenerate = 4;

            // Act
            saveSettings.RefreshLodSettings();

            // Assert: vanilla Rome 2/Attila unit models use 100, 200, 400, 500
            Assert.That(saveSettings.LodSettingsPerLod.Select(x => x.CameraDistance), Is.EqualTo(new float[] { 100, 200, 400, 500 }));
            Assert.That(saveSettings.LodSettingsPerLod.Select(x => x.LodRectionFactor), Is.EqualTo(new float[] { 1, 0.65f, 0.3f, 0.1f }));
        }

        void AssertLodHeaderSettings(GeometrySaveSettings settings, int expectedCount, bool[] shouldBeOptimized)
        {
            Assert.That(settings.LodSettingsPerLod.Count, Is.EqualTo(expectedCount));
            Assert.That(settings.NumberOfLodsToGenerate, Is.EqualTo(expectedCount));
            Assert.That(shouldBeOptimized.Count, Is.EqualTo(expectedCount));

            for (var i = 0; i < expectedCount; i++)
            {
                Assert.That(settings.LodSettingsPerLod[i].OptimizeAlpha, Is.EqualTo(shouldBeOptimized[i]));
                Assert.That(settings.LodSettingsPerLod[i].OptimizeVertex, Is.EqualTo(shouldBeOptimized[i]));
            }
        }
    }
}
