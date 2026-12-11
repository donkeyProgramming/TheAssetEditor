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
            var first = new GeometrySaveSettings(new ApplicationSettingsService(GameTypeEnum.Warhammer3))
            {
                GeometryOutputType = GeometryStrategy.Rmv6,
                MaterialOutputType = MaterialStrategy.None,
                LodGenerationMethod = LodStrategy.Lod0ForAll,
                OnlySaveVisible = false,
            };
            settings.RememberDefaults(first, GameTypeEnum.Warhammer3);

            var next = new GeometrySaveSettings(new ApplicationSettingsService(GameTypeEnum.Warhammer3));
            settings.ApplyDefaults(next, GameTypeEnum.Warhammer3);

            Assert.That(next.GeometryOutputType, Is.EqualTo(GeometryStrategy.Rmv6));
            Assert.That(next.MaterialOutputType, Is.EqualTo(MaterialStrategy.None));
            Assert.That(next.LodGenerationMethod, Is.EqualTo(LodStrategy.Lod0ForAll));
            Assert.That(next.OnlySaveVisible, Is.False);
        }

        [Test]
        public void Other_games_keep_their_own_defaults()
        {
            var settings = new KitbashSettings();
            settings.RememberDefaults(new GeometrySaveSettings(new ApplicationSettingsService(GameTypeEnum.Warhammer3)) { MaterialOutputType = MaterialStrategy.None }, GameTypeEnum.Warhammer3);

            var wh2 = new GeometrySaveSettings(new ApplicationSettingsService(GameTypeEnum.Warhammer2));
            settings.ApplyDefaults(wh2, GameTypeEnum.Warhammer2);

            Assert.That(wh2.MaterialOutputType, Is.EqualTo(MaterialStrategy.WsModel_Warhammer2));
        }

        // ApplicationSettings.json as a version before plugin settings wrote it: the defaults in core settings,
        // the game as a number and the strategies by name
        static readonly string OldSettingsJson = $$"""
            {
              "Theme": 0,
              "CurrentGame": {{(int)GameTypeEnum.Warhammer3}},
              "ModelSaveDefaultsPerGame": [
                { "Game": {{(int)GameTypeEnum.Warhammer3}}, "GeometryStrategy": "Rmv6", "MaterialStrategy": "None", "LodStrategy": "Lod0ForAll", "OnlySaveVisible": false },
                { "Game": {{(int)GameTypeEnum.Warhammer2}}, "GeometryStrategy": "NoSuchStrategy", "MaterialStrategy": "None", "LodStrategy": "AssetEditor", "OnlySaveVisible": true }
              ]
            }
            """;

        [Test]
        public void Defaults_saved_in_core_settings_move_into_Kitbashs_section()
        {
            var service = new ApplicationSettingsService();
            service.LoadFromJson(OldSettingsJson);

            var settings = service.GetPluginSettings<KitbashSettings>("kitbash");

            var defaults = settings.ModelSaveDefaultsPerGame.Single();
            Assert.That(defaults, Is.EqualTo(new KitbashSettings.ModelSaveDefaults(GameTypeEnum.Warhammer3, GeometryStrategy.Rmv6, MaterialStrategy.None, LodStrategy.Lod0ForAll, false)));

            // Saved once in the new place, and read back from there
            var saved = service.ToJson();
            Assert.That(saved, Does.Not.Contain("NoSuchStrategy"));
            var reloaded = new ApplicationSettingsService();
            reloaded.LoadFromJson(saved);
            Assert.That(reloaded.CurrentSettings.OtherFields, Is.Null.Or.Empty);
            Assert.That(reloaded.GetPluginSettings<KitbashSettings>("kitbash").ModelSaveDefaultsPerGame, Is.EqualTo(settings.ModelSaveDefaultsPerGame));
        }
    }
}
