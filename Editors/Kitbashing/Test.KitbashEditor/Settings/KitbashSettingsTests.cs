using Editors.KitbasherEditor.Services;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using Editors.KitbasherEditor.Services.SceneSaving.Material;
using Shared.Core.Games;
using Shared.Core.Settings;

namespace Test.KitbashEditor.Settings
{
    public class KitbashSettingsTests
    {
        [Test]
        public void Remembered_defaults_are_where_the_next_save_for_the_same_game_starts()
        {
            var settings = new KitbashSettings();
            var first = new GeometrySaveSettings(new ApplicationSettingsService(Game.Warhammer3))
            {
                GeometryOutputType = GeometryStrategy.Rmv6,
                MaterialOutputType = MaterialStrategy.None,
                LodGenerationMethod = LodStrategy.Lod0ForAll,
                OnlySaveVisible = false,
            };
            settings.RememberDefaults(first, Game.Warhammer3);

            var next = new GeometrySaveSettings(new ApplicationSettingsService(Game.Warhammer3));
            settings.ApplyDefaults(next, Game.Warhammer3);

            Assert.That(next.GeometryOutputType, Is.EqualTo(GeometryStrategy.Rmv6));
            Assert.That(next.MaterialOutputType, Is.EqualTo(MaterialStrategy.None));
            Assert.That(next.LodGenerationMethod, Is.EqualTo(LodStrategy.Lod0ForAll));
            Assert.That(next.OnlySaveVisible, Is.False);
        }

        [Test]
        public void Other_games_keep_their_own_defaults()
        {
            var settings = new KitbashSettings();
            settings.RememberDefaults(new GeometrySaveSettings(new ApplicationSettingsService(Game.Warhammer3)) { MaterialOutputType = MaterialStrategy.None }, Game.Warhammer3);

            var wh2 = new GeometrySaveSettings(new ApplicationSettingsService(Game.Warhammer2));
            settings.ApplyDefaults(wh2, Game.Warhammer2);

            Assert.That(wh2.MaterialOutputType, Is.EqualTo(MaterialStrategy.WsModel_Warhammer2));
        }

        [Test]
        public void The_remembered_LOD_setup_survives_saving_and_loading_the_settings_file()
        {
            var service = new ApplicationSettingsService(Game.Warhammer3);
            var settings = service.GetPluginSettings<KitbashSettings>("kitbash");
            var saveSettings = new GeometrySaveSettings(service) { NumberOfLodsToGenerate = 2 };
            saveSettings.RefreshLodSettings();
            saveSettings.LodSettingsPerLod[1].CameraDistance = 77;
            saveSettings.LodSettingsPerLod[1].QualityLvl = 3;
            saveSettings.LodSettingsPerLod[1].LodRectionFactor = 0.25f;
            saveSettings.LodSettingsPerLod[1].OptimizeAlpha = true;
            settings.RememberLodSetup(saveSettings, Game.Warhammer3);

            var reloaded = new ApplicationSettingsService(Game.Warhammer3);
            reloaded.LoadFromJson(service.ToJson());
            var setup = reloaded.GetPluginSettings<KitbashSettings>("kitbash").GetLodSetup(Game.Warhammer3);

            Assert.That(setup, Is.Not.Null);
            Assert.That(setup!.Lods, Has.Count.EqualTo(2));
            Assert.That(setup.Lods[1].CameraDistance, Is.EqualTo(77));
            Assert.That(setup.Lods[1].QualityLevel, Is.EqualTo(3));
            Assert.That(setup.Lods[1].ReductionFactor, Is.EqualTo(0.25f));
            Assert.That(setup.Lods[1].MergeAlpha, Is.True);
        }

        [Test]
        public void Forgetting_the_LOD_setup_leaves_other_games_alone()
        {
            var settings = new KitbashSettings();
            var saveSettings = new GeometrySaveSettings(new ApplicationSettingsService(Game.Warhammer3));
            saveSettings.RefreshLodSettings();
            settings.RememberLodSetup(saveSettings, Game.Warhammer3);
            settings.RememberLodSetup(saveSettings, Game.Warhammer2);

            settings.ForgetLodSetup(Game.Warhammer3);

            Assert.That(settings.GetLodSetup(Game.Warhammer3), Is.Null);
            Assert.That(settings.GetLodSetup(Game.Warhammer2), Is.Not.Null);
        }
    }
}
