using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using GameWorld.Core.Rendering.Materials.Shaders;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Rendering.Materials
{
    public class CapabilityMaterialFactory
    {
        private readonly ApplicationSettingsService _applicationSettingsService;
        private readonly IScopedResourceLibrary _resourceLibrary;
        private readonly IPackFileService? _packFileService;

        public CapabilityMaterialFactory(ApplicationSettingsService applicationSettingsService, IScopedResourceLibrary resourceLibrary, IPackFileService? packFileService = null)
        {
            _applicationSettingsService = applicationSettingsService;
            _resourceLibrary = resourceLibrary;
            _packFileService = packFileService;
        }

        public CapabilityMaterial Create(IRmvMaterial rmvMaterial, WsModelMaterialFile? wsModelMaterial = null)
        {
            var activeGame = _applicationSettingsService.CurrentSettings.ActiveGame;

            var preferredMaterial = GetDefaultMaterial(activeGame);
            if (wsModelMaterial != null)
                UpdatedPreferedMaterialBasedOnWsMaterial(activeGame, wsModelMaterial, ref preferredMaterial);
            else
                UpdatedPreferedMaterialBasedOnRmv(activeGame, rmvMaterial, ref preferredMaterial);

            try
            {
                var material = CreateMaterial(preferredMaterial);
                material.Initialize(wsModelMaterial, rmvMaterial);
                FillInWh3Textures(material, rmvMaterial);
                return material;
            }
            catch (Exception ex)
            {
                throw new Exception($"Failed to initialize material '{preferredMaterial}' for game {activeGame}. RmrMaterial={rmvMaterial.MaterialId} wsModelMaterial={wsModelMaterial?.Name} ", ex);
            }
        }

        void FillInWh3Textures(CapabilityMaterial material, IRmvMaterial? rmvMaterial)
        {
            var metalRough = material.TryGetCapability<MetalRoughCapability>();
            if (_packFileService == null || rmvMaterial == null || metalRough == null)
                return;

            FillIn(metalRough.BaseColour);
            FillIn(metalRough.MaterialMap);

            void FillIn(TextureInput texture)
            {
                if (texture.UseTexture)
                    return;

                var path = MissingTextureResolver.FindWh3Texture(_packFileService, rmvMaterial, texture.Type);
                if (path == null)
                    return;

                texture.TexturePath = path;
                texture.UseTexture = true;
            }
        }

        void UpdatedPreferedMaterialBasedOnWsMaterial(Game activeGame, WsModelMaterialFile wsModelMaterial, ref CapabilityMaterialsEnum preferredMaterial)
        {
            if (UsesMetalRough(activeGame) == false)
                return;

            var isEmissive = wsModelMaterial.ShaderPath.Contains("emissive", StringComparison.InvariantCultureIgnoreCase);
            var isPropEmissive = wsModelMaterial.ShaderPath.Contains("prop_emissive", StringComparison.InvariantCultureIgnoreCase);
            if (isEmissive && !isPropEmissive)
                preferredMaterial = CapabilityMaterialsEnum.MetalRoughPbr_Emissive;
        }

        void UpdatedPreferedMaterialBasedOnRmv(Game activeGame, IRmvMaterial material, ref CapabilityMaterialsEnum preferredMaterial)
        {
            if (material is WeightedMaterial weighterMaterial)
            {
                var isDecal = RmvMaterialUtil.IsDecal(material);
                var isDirt = RmvMaterialUtil.IsDirt(material);
                var isSkin = RmvMaterialUtil.IsSkin(material);

                if (isDecal || isDirt || isSkin)
                    preferredMaterial = CapabilityMaterialsEnum.SpecGlossPbr_Advanced;
            }
        }

        static bool UsesMetalRough(Game activeGame) => activeGame == Game.Warhammer3 || activeGame == Game.ThreeKingdoms || activeGame == Game.FruitOfTheDragon;

        CapabilityMaterialsEnum GetDefaultMaterial(Game activeGame)
        {
            if (UsesMetalRough(activeGame))
                return CapabilityMaterialsEnum.MetalRoughPbr_Default;
            return CapabilityMaterialsEnum.SpecGlossPbr_Default;
        }

        public CapabilityMaterial CreateMaterial(CapabilityMaterialsEnum type)
        {
            return type switch
            {
                CapabilityMaterialsEnum.MetalRoughPbr_Default => new Shaders.MetalRough.MetalRough_DefaultMaterial(_resourceLibrary),
                CapabilityMaterialsEnum.MetalRoughPbr_Emissive => new Shaders.MetalRough.MetalRough_EmissiveMaterial(_resourceLibrary),
                CapabilityMaterialsEnum.SpecGlossPbr_Default => new Shaders.SpecGloss.SpecGloss_DefaultMaterial(_resourceLibrary),
                CapabilityMaterialsEnum.SpecGlossPbr_Advanced => new Shaders.SpecGloss.SpecGloss_AdvancedRmvMaterial(_resourceLibrary),

                _ => throw new Exception($"Material of type {type} is not supported by {nameof(CapabilityMaterialFactory)}"),
            };
        }

        public List<CapabilityMaterialsEnum> GetPossibleMaterials()
        {
            var activeGame = _applicationSettingsService.CurrentSettings.ActiveGame;
            switch (activeGame)
            {
                case Game.Unknown:
                case Game.Attila:
                case Game.Empire:
                case Game.Napoleon:
                case Game.RomeRemastered:
                case Game.Rome2:
                case Game.Shogun2:
                case Game.Troy:
                case Game.Pharaoh:
                case Game.PharaohDynasties:
                case Game.ThronesOfBritannia:
                case Game.Warhammer:
                case Game.Warhammer2:
                    return [CapabilityMaterialsEnum.SpecGlossPbr_Default, CapabilityMaterialsEnum.SpecGlossPbr_Advanced];

                case Game.Warhammer3:
                case Game.ThreeKingdoms:
                case Game.FruitOfTheDragon:
                    return [CapabilityMaterialsEnum.MetalRoughPbr_Default, CapabilityMaterialsEnum.MetalRoughPbr_Emissive];
                default:
                    throw new Exception($"Unkown game {activeGame} in {nameof(GetPossibleMaterials)}");
            }

        }

        public CapabilityMaterial ChangeMaterial(CapabilityMaterial source, CapabilityMaterialsEnum newMaterialType)
        {
            var newMaterial = CreateMaterial(newMaterialType);
            newMaterial.LoadedFrom = source.LoadedFrom; // A save compares what it would write, so a changed type still regenerates

            for (var sourceCapIndex = 0; sourceCapIndex < source.Capabilities.Length; sourceCapIndex++)
            {
                for (var newCapIndex = 0; newCapIndex < newMaterial.Capabilities.Length; newCapIndex++)
                {
                    if (source.Capabilities[sourceCapIndex].GetType() == newMaterial.Capabilities[newCapIndex].GetType())
                    {
                        newMaterial.Capabilities[newCapIndex] = source.Capabilities[sourceCapIndex].Clone();
                    }
                }
            }

            return newMaterial;
        }
    }
}

