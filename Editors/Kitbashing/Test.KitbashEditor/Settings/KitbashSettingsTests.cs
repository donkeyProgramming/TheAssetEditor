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
    }
}
