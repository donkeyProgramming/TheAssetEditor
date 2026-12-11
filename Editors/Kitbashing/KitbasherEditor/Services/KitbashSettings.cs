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
    public class KitbashSettings : IMigratesRetiredSettings
    {
        /// <summary>The save dialog's choices, per game, used as the defaults for the next model saved.</summary>
        public List<ModelSaveDefaults> ModelSaveDefaultsPerGame { get; set; } = [];

        public record ModelSaveDefaults(
            [property: JsonConverter(typeof(JsonStringEnumConverter<GameTypeEnum>))] GameTypeEnum Game,
            [property: JsonConverter(typeof(JsonStringEnumConverter<GeometryStrategy>))] GeometryStrategy GeometryStrategy,
            [property: JsonConverter(typeof(JsonStringEnumConverter<MaterialStrategy>))] MaterialStrategy MaterialStrategy,
            [property: JsonConverter(typeof(JsonStringEnumConverter<LodStrategy>))] LodStrategy LodStrategy,
            bool OnlySaveVisible);

        public void ApplyDefaults(GeometrySaveSettings saveSettings, GameTypeEnum game)
        {
            var defaults = ModelSaveDefaultsPerGame.FirstOrDefault(x => x.Game == game);
            if (defaults == null)
                return;

            saveSettings.GeometryOutputType = defaults.GeometryStrategy;
            saveSettings.MaterialOutputType = defaults.MaterialStrategy;
            saveSettings.LodGenerationMethod = defaults.LodStrategy;
            saveSettings.OnlySaveVisible = defaults.OnlySaveVisible;
        }

        public void RememberDefaults(GeometrySaveSettings saveSettings, GameTypeEnum game)
        {
            ModelSaveDefaultsPerGame.RemoveAll(x => x.Game == game);
            ModelSaveDefaultsPerGame.Add(new ModelSaveDefaults(
                game,
                saveSettings.GeometryOutputType,
                saveSettings.MaterialOutputType,
                saveSettings.LodGenerationMethod,
                saveSettings.OnlySaveVisible));
        }

        // The old field in core ApplicationSettings, which stored the strategies by name
        record RetiredModelSaveDefaults(GameTypeEnum Game, string GeometryStrategy, string MaterialStrategy, string LodStrategy, bool OnlySaveVisible);

        public void Migrate(RetiredSettingsFields retired)
        {
            if (retired.TryTake<List<RetiredModelSaveDefaults>>("ModelSaveDefaultsPerGame", out var old) == false || old == null)
                return;

            foreach (var entry in old)
            {
                // An entry naming a strategy that no longer exists is dropped; the save dialog's own defaults apply
                if (Enum.TryParse<GeometryStrategy>(entry.GeometryStrategy, out var geometry)
                    && Enum.TryParse<MaterialStrategy>(entry.MaterialStrategy, out var material)
                    && Enum.TryParse<LodStrategy>(entry.LodStrategy, out var lod))
                {
                    ModelSaveDefaultsPerGame.RemoveAll(x => x.Game == entry.Game);
                    ModelSaveDefaultsPerGame.Add(new ModelSaveDefaults(entry.Game, geometry, material, lod, entry.OnlySaveVisible));
                }
            }
        }
    }
}
