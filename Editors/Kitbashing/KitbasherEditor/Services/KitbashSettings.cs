using System.Text.Json.Serialization;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using Editors.KitbasherEditor.Services.SceneSaving.Material;
using Shared.Core.Games;
using Shared.Core.Settings;

namespace Editors.KitbasherEditor.Services
{
    /// <summary>Kitbash's section of ApplicationSettings.json.</summary>
    public class KitbashSettings
    {
        /// <summary>The save dialog's choices, per game, used as the defaults for the next model saved.</summary>
        public List<ModelSaveDefaults> ModelSaveDefaultsPerGame { get; set; } = [];

        /// <summary>The LOD grid last saved with, per game, used for the next model in place of the generated defaults.</summary>
        public List<RememberedLodSetup> LodSetupPerGame { get; set; } = [];

        public record ModelSaveDefaults(
            [property: JsonConverter(typeof(JsonStringEnumConverter<Game>))] Game Game,
            [property: JsonConverter(typeof(JsonStringEnumConverter<GeometryStrategy>))] GeometryStrategy GeometryStrategy,
            [property: JsonConverter(typeof(JsonStringEnumConverter<MaterialStrategy>))] MaterialStrategy MaterialStrategy,
            [property: JsonConverter(typeof(JsonStringEnumConverter<LodStrategy>))] LodStrategy LodStrategy,
            bool OnlySaveVisible);

        public void ApplyDefaults(GeometrySaveSettings saveSettings, Game game)
        {
            var defaults = ModelSaveDefaultsPerGame.FirstOrDefault(x => x.Game == game);
            if (defaults == null)
                return;

            saveSettings.GeometryOutputType = defaults.GeometryStrategy;
            saveSettings.MaterialOutputType = defaults.MaterialStrategy;
            saveSettings.LodGenerationMethod = defaults.LodStrategy;
            saveSettings.OnlySaveVisible = defaults.OnlySaveVisible;
        }

        public void RememberDefaults(GeometrySaveSettings saveSettings, Game game)
        {
            ModelSaveDefaultsPerGame.RemoveAll(x => x.Game == game);
            ModelSaveDefaultsPerGame.Add(new ModelSaveDefaults(
                game,
                saveSettings.GeometryOutputType,
                saveSettings.MaterialOutputType,
                saveSettings.LodGenerationMethod,
                saveSettings.OnlySaveVisible));
        }

        /// <summary>The game's remembered LOD setup, or null when there is none or it can't be used.</summary>
        public RememberedLodSetup? GetLodSetup(Game game)
        {
            var setup = LodSetupPerGame.FirstOrDefault(x => x.Game == game);
            return setup?.IsUsable() == true ? setup : null;
        }

        public void RememberLodSetup(GeometrySaveSettings saveSettings, Game game)
        {
            ForgetLodSetup(game);
            LodSetupPerGame.Add(RememberedLodSetup.FromSettings(saveSettings, game));
        }

        public void ForgetLodSetup(Game game) => LodSetupPerGame.RemoveAll(x => x.Game == game);
    }
}
