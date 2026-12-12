using System.Text.Json;
using System.Text.Json.Serialization;

namespace Editors.KitbasherEditor.Services.SceneSaving.Lod
{
    /// <summary>
    /// The save dialog's LOD section as a small JSON file, so one setup can be reused across models and shared.
    /// The number of LODs is the length of <see cref="Lods"/>.
    /// </summary>
    public class LodSettingsFile
    {
        public const int CurrentVersion = 1;
        public const int MaxLodCount = 5;

        public int Version { get; set; } = CurrentVersion;
        public LodStrategy LodStrategy { get; set; } = LodStrategy.AssetEditor;
        public List<LodSettingsFileEntry> Lods { get; set; } = [];

        static readonly JsonSerializerOptions s_options = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() },
        };

        public static LodSettingsFile FromSettings(GeometrySaveSettings settings) => new()
        {
            LodStrategy = settings.LodGenerationMethod,
            Lods = settings.LodSettingsPerLod
                .Take(settings.NumberOfLodsToGenerate)
                .Select(x => new LodSettingsFileEntry
                {
                    CameraDistance = x.CameraDistance,
                    QualityLevel = x.QualityLvl,
                    ReductionFactor = x.LodRectionFactor,
                    MergeAlpha = x.OptimizeAlpha,
                    FastAnimVertex = x.OptimizeVertex,
                })
                .ToList(),
        };

        public string ToJson() => JsonSerializer.Serialize(this, s_options);

        /// <summary>Reads a file written by <see cref="ToJson"/>. On failure returns null and says why in <paramref name="error"/>.</summary>
        public static LodSettingsFile? TryParse(string json, out string error)
        {
            LodSettingsFile? file;
            try
            {
                file = JsonSerializer.Deserialize<LodSettingsFile>(json, s_options);
            }
            catch (JsonException e)
            {
                error = e.Message;
                return null;
            }

            error = Validate(file) ?? "";
            return error.Length == 0 ? file : null;
        }

        static string? Validate(LodSettingsFile? file)
        {
            if (file == null || file.Lods == null)
                return "The file has no LOD list.";
            if (file.Version > CurrentVersion)
                return $"The file is version {file.Version}; this version of Asset Editor reads up to version {CurrentVersion}.";
            if (Enum.IsDefined(file.LodStrategy) == false)
                return $"Unknown LOD strategy {file.LodStrategy}.";
            if (file.Lods.Count < 1 || file.Lods.Count > MaxLodCount)
                return $"The file has {file.Lods.Count} LODs; it must have between 1 and {MaxLodCount}.";

            for (var i = 0; i < file.Lods.Count; i++)
            {
                var lod = file.Lods[i];
                if (lod == null)
                    return $"LOD {i} is empty.";
                if (float.IsFinite(lod.CameraDistance) == false || lod.CameraDistance < 0)
                    return $"LOD {i} has an invalid camera distance ({lod.CameraDistance}).";
                if (float.IsFinite(lod.ReductionFactor) == false || lod.ReductionFactor < 0 || lod.ReductionFactor > 1)
                    return $"LOD {i} has a reduction factor of {lod.ReductionFactor}; it must be between 0 and 1.";
            }
            return null;
        }

        /// <summary>Replaces the LOD count, strategy and per-LOD values in <paramref name="settings"/> with the file's.</summary>
        public void ApplyTo(GeometrySaveSettings settings)
        {
            settings.LodGenerationMethod = LodStrategy;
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

    public class LodSettingsFileEntry
    {
        public float CameraDistance { get; set; }
        public byte QualityLevel { get; set; }
        public float ReductionFactor { get; set; }
        public bool MergeAlpha { get; set; }
        public bool FastAnimVertex { get; set; }
    }
}
