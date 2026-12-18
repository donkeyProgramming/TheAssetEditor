using System.IO;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using Editors.KitbasherEditor.Services.SceneSaving.Material;
using Shared.Core.Games;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel.LodHeader;
using Shared.GameFormats.RigidModel.Types;

namespace Editors.KitbasherEditor.Services.SceneSaving
{
    public class GeometrySaveSettings
    {
        private readonly ApplicationSettingsService _applicationSettingsService;

        public bool IsUserInitialized { get; set; } = false;    // Initialized after the user has opened a settings window once
        public string OutputName { get; set; } = "";// Init on load
        public GeometryStrategy GeometryOutputType { get; set; } = GeometryStrategy.Rmv7;
        public MaterialStrategy MaterialOutputType { get; set; } = MaterialStrategy.WsModel_Warhammer3;
        public LodStrategy LodGenerationMethod { get; set; } = LodStrategy.AssetEditor;
        public List<LodGenerationSettings> LodSettingsPerLod { get; set; } = [];
        public bool OnlySaveVisible { get; set; } = true;
        public const int DefaultNumberOfLods = 4;
        public int NumberOfLodsToGenerate { get; set; } = DefaultNumberOfLods;
        public List<RmvAttachmentPoint> AttachmentPoints { get; set; } = [];
        public bool DisplayDialogOnNextSave { get; set; } = true;
        public bool RegenerateMaterials { get; set; } = false;  // For the next save only, never remembered

        public bool HasOutput => GeometryOutputType != GeometryStrategy.None || MaterialOutputType != MaterialStrategy.None;
        public bool NeedsDialog => IsUserInitialized == false || DisplayDialogOnNextSave || HasOutput == false;

        public GeometrySaveSettings(ApplicationSettingsService applicationSettingsService)
        {
            _applicationSettingsService = applicationSettingsService;

            Game[] rmv7Games = [
                Game.Warhammer3, Game.ThreeKingdoms,    // Actually rmv8, but not supported by AE for now
                Game.Pharaoh, Game.PharaohDynasties, Game.Troy, Game.Warhammer2, Game.Warhammer];

            if (rmv7Games.Contains(_applicationSettingsService.CurrentSettings.CurrentGame) == false)
                GeometryOutputType = GeometryStrategy.Rmv6;

            MaterialOutputType = _applicationSettingsService.CurrentSettings.CurrentGame switch
            {
                Game.Warhammer3 => MaterialStrategy.WsModel_Warhammer3,
                Game.Warhammer2 => MaterialStrategy.WsModel_Warhammer2,
                Game.Pharaoh or Game.PharaohDynasties => MaterialStrategy.WsModel_Pharaoh,
                _ => MaterialStrategy.None,
            };
        }

        public void SaveBeside(string path) => OutputName = Path.ChangeExtension(path, ".rigid_model_v2");

        public void RefreshLodSettings()
        {
            LodSettingsPerLod.Clear();
            for (var i = 0; i < NumberOfLodsToGenerate; i++)
            {
                var settings = GenerateLodSettingsForIndex(i, NumberOfLodsToGenerate, null);
                LodSettingsPerLod.Add(settings);
            }
        }

        // The loaded model's own LOD headers, which the defaults are read from
        RmvLodHeader[]? _modelLodHeaders;

        /// <summary>
        /// The LOD settings for a loaded model: <paramref name="rememberedSetup"/> when there is one,
        /// otherwise the model's own LOD count, distances and quality levels with generated reduction values.
        /// </summary>
        public void InitializeLodSettings(RmvLodHeader[] lodHeaders, RememberedLodSetup? rememberedSetup = null)
        {
            _modelLodHeaders = lodHeaders;
            if (rememberedSetup != null)
                rememberedSetup.ApplyTo(this);
            else
                InitializeLodSettingsFromModel(lodHeaders);
        }

        /// <summary>Gives the settings the model's LOD count, which saving without generating LODs needs. Settings that
        /// already have it are left as they are.</summary>
        public void MatchLodCount(int lodCount)
        {
            if (NumberOfLodsToGenerate == lodCount)
                return;
            if (_modelLodHeaders?.Length == lodCount)
            {
                InitializeLodSettingsFromModel(_modelLodHeaders);
                return;
            }
            NumberOfLodsToGenerate = lodCount;
            RefreshLodSettings();
        }

        /// <summary>What the LOD settings are with nothing remembered: from the loaded model, or generated when there is none.</summary>
        public void ResetLodSettingsToDefaults()
        {
            if (_modelLodHeaders != null)
            {
                InitializeLodSettingsFromModel(_modelLodHeaders);
                return;
            }
            NumberOfLodsToGenerate = DefaultNumberOfLods;
            RefreshLodSettings();
        }

        void InitializeLodSettingsFromModel(RmvLodHeader[] lodHeaders)
        {
            LodSettingsPerLod.Clear();
            NumberOfLodsToGenerate = lodHeaders.Length;

            for (var i = 0; i < NumberOfLodsToGenerate; i++)
            {
                var settings = GenerateLodSettingsForIndex(i, NumberOfLodsToGenerate, lodHeaders);
                LodSettingsPerLod.Add(settings);
            }
        }

        // Medians over vanilla WH3 unit models: camera distances 10, 20, 30 with the last LOD at 10000, quality 2
        // for LOD0 and 0 after, triangles kept 1, 0.65, 0.31, 0.105, 0.027. Rome 2/Attila unit models (RMV2 v6)
        // use distances 100, 200, 400, 500 and reduce about as much.
        public const float LastLodCameraDistance = 10000;
        static readonly float[] s_defaultLodReductionFactors = [1, 0.65f, 0.3f, 0.1f, 0.03f];
        static readonly float[] s_rmv6LodCameraDistances = [100, 200, 400, 500];

        float GetDefaultCameraDistance(int lodIndex, int lodCount)
        {
            if (GeometryOutputType == GeometryStrategy.Rmv6)
                return lodIndex < s_rmv6LodCameraDistances.Length
                    ? s_rmv6LodCameraDistances[lodIndex]
                    : s_rmv6LodCameraDistances[^1] + 100 * (lodIndex - s_rmv6LodCameraDistances.Length + 1);

            var isLastLod = lodIndex == lodCount - 1;
            return isLastLod ? LastLodCameraDistance : 10 * (lodIndex + 1);
        }

        LodGenerationSettings GenerateLodSettingsForIndex(int lodIndex, int lodCount, RmvLodHeader[]? lodHeaders)
        {
            var cameraDistance = GetDefaultCameraDistance(lodIndex, lodCount);
            var qualityLvl = (byte)(lodIndex == 0 ? 2 : 0);

            if (lodHeaders != null)
            {
                var numLodsInGeometry = lodHeaders.Length;
                if (lodIndex < numLodsInGeometry)
                {
                    var lodHeader = lodHeaders[lodIndex];
                    cameraDistance = lodHeader.LodCameraDistance;
                    qualityLvl = lodHeader.QualityLvl;
                }
            }

            var setting = new LodGenerationSettings()
            {
                CameraDistance = cameraDistance,
                QualityLvl = qualityLvl,
                LodRectionFactor = s_defaultLodReductionFactors[Math.Min(lodIndex, s_defaultLodReductionFactors.Length - 1)],
                OptimizeAlpha = lodIndex >= 2,
                OptimizeVertex = lodIndex >= 2,
            };
            return setting;
        }
    }

    public class LodGenerationSettings
    {
        public float LodRectionFactor { get; set; }
        public bool OptimizeAlpha { get; set; }
        public bool OptimizeVertex { get; set; }
        public byte QualityLvl { get; set; }
        public float CameraDistance { get; set; }
    }
}
