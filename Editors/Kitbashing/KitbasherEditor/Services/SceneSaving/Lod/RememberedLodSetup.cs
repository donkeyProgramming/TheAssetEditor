using System.Text.Json.Serialization;
using Shared.Core.Games;

namespace Editors.KitbasherEditor.Services.SceneSaving.Lod
{
    /// <summary>
    /// The save dialog's LOD grid as last saved with, for one game: the number of LODs (the length of <see cref="Lods"/>)
    /// and each LOD's values. Kept in Kitbash's settings and used for the next model in place of the generated defaults.
    /// </summary>
    public class RememberedLodSetup
    {
        public const int MaxLodCount = 5;

        [JsonConverter(typeof(JsonStringEnumConverter<Game>))]
        public Game Game { get; set; }
        public List<RememberedLod> Lods { get; set; } = [];

        public static RememberedLodSetup FromSettings(GeometrySaveSettings settings, Game game) => new()
        {
            Game = game,
            Lods = settings.LodSettingsPerLod
                .Take(settings.NumberOfLodsToGenerate)
                .Select(x => new RememberedLod
                {
                    CameraDistance = x.CameraDistance,
                    QualityLevel = x.QualityLvl,
                    ReductionFactor = x.LodRectionFactor,
                    MergeAlpha = x.OptimizeAlpha,
                    FastAnimVertex = x.OptimizeVertex,
                })
                .ToList(),
        };

        /// <summary>False for a setup the dialog couldn't show: no LODs or more than it offers, or a value out of range.</summary>
        public bool IsUsable()
        {
            if (Lods == null || Lods.Count < 1 || Lods.Count > MaxLodCount)
                return false;
            return Lods.All(x => x != null
                && float.IsFinite(x.CameraDistance) && x.CameraDistance >= 0
                && float.IsFinite(x.ReductionFactor) && x.ReductionFactor >= 0 && x.ReductionFactor <= 1);
        }

        /// <summary>Replaces the LOD count and every LOD's values in <paramref name="settings"/>.</summary>
        public void ApplyTo(GeometrySaveSettings settings)
        {
            settings.NumberOfLodsToGenerate = Lods.Count;
            settings.LodSettingsPerLod.Clear();
            foreach (var lod in Lods)
            {
                settings.LodSettingsPerLod.Add(new LodGenerationSettings
                {
                    CameraDistance = lod.CameraDistance,
                    QualityLvl = lod.QualityLevel,
                    LodRectionFactor = lod.ReductionFactor,
                    OptimizeAlpha = lod.MergeAlpha,
                    OptimizeVertex = lod.FastAnimVertex,
                });
            }
        }
    }

    public class RememberedLod
    {
        public float CameraDistance { get; set; }
        public byte QualityLevel { get; set; }
        public float ReductionFactor { get; set; }
        public bool MergeAlpha { get; set; }
        public bool FastAnimVertex { get; set; }
    }
}
