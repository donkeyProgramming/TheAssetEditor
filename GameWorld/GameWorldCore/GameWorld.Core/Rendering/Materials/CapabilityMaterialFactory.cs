using System;
using System.Collections.Generic;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using GameWorld.Core.Rendering.Materials.Shaders;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Rendering.Materials
{
    public class CapabilityMaterialFactory
    {
        private readonly ApplicationSettingsService _applicationSettingsService;
        private readonly IScopedResourceLibrary _resourceLibrary;
        private readonly ICapabilityShaderSelector _shaderSelector;
        private readonly IEffectiveModelMaterialResolver _effectiveModelMaterialResolver;

        public CapabilityMaterialFactory(ApplicationSettingsService applicationSettingsService, IScopedResourceLibrary resourceLibrary, IPackFileService? packFileService = null)
            : this(applicationSettingsService, resourceLibrary, new CapabilityShaderSelector(), new ModelTexturePathResolver(packFileService))
        {
        }

        public CapabilityMaterialFactory(
            ApplicationSettingsService applicationSettingsService,
            IScopedResourceLibrary resourceLibrary,
            ICapabilityShaderSelector shaderSelector,
            ITexturePathResolver texturePathResolver)
        {
            _applicationSettingsService = applicationSettingsService;
            _resourceLibrary = resourceLibrary;
            _shaderSelector = shaderSelector;
            _effectiveModelMaterialResolver = new EffectiveModelMaterialResolver(applicationSettingsService, texturePathResolver, shaderSelector);
        }

        public CapabilityMaterial Create(IRmvMaterial rmvMaterial, WsModelMaterialFile? wsModelMaterial = null)
        {
            var currentGame = _applicationSettingsService.CurrentSettings.CurrentGame;

            try
            {
                if (rmvMaterial == null)
                {
                    var preferred = _shaderSelector.Select(currentGame, null!, wsModelMaterial);
                    var wsOnlyMaterial = CreateMaterial(preferred);
                    if (wsModelMaterial != null)
                    {
                        foreach (var capability in wsOnlyMaterial.Capabilities)
                        {
                            // Ws-only compatibility is used by editor tests and legacy callers; no RMV alpha/type data exists.
                            capability.Initialize(wsModelMaterial, null!);
                        }
                    }
                    return wsOnlyMaterial;
                }

                var effective = _effectiveModelMaterialResolver.Resolve(rmvMaterial, wsModelMaterial);
                return Create(effective);
            }
            catch (Exception ex)
            {
                throw new Exception($"Failed to initialize material for game {currentGame}. RmvMaterial={rmvMaterial?.MaterialId} wsModelMaterial={wsModelMaterial?.Name}", ex);
            }
        }

        public CapabilityMaterial Create(EffectiveModelMaterial effectiveMaterial)
        {
            ArgumentNullException.ThrowIfNull(effectiveMaterial);

            var currentGame = _applicationSettingsService.CurrentSettings.CurrentGame;
            try
            {
                var material = CreateMaterial(effectiveMaterial.ShaderPolicy);
                material.Initialize(effectiveMaterial.WsModelMaterial, effectiveMaterial.SourceMaterial);
                ApplyResolvedTexturePaths(material, effectiveMaterial.ResolvedTexturePaths);
                return material;
            }
            catch (Exception ex)
            {
                throw new Exception($"Failed to initialize material '{effectiveMaterial.ShaderPolicy}' for game {currentGame}. RmvMaterial={effectiveMaterial.SourceMaterial.MaterialId} wsModelMaterial={effectiveMaterial.WsModelMaterial?.Name}", ex);
            }
        }

        private static void ApplyResolvedTexturePaths(CapabilityMaterial material, IReadOnlyDictionary<TextureType, string> texturePaths)
        {
            var metalRough = material.TryGetCapability<MetalRoughCapability>();
            if (metalRough != null)
            {
                Apply(metalRough.BaseColour, TextureType.BaseColour);
                Apply(metalRough.MaterialMap, TextureType.MaterialMap);
                Apply(metalRough.NormalMap, TextureType.Normal);
                Apply(metalRough.Mask, TextureType.Mask);
                Apply(metalRough.Distortion, TextureType.Distortion);
                Apply(metalRough.DistortionNoise, TextureType.DistortionNoise);
            }

            var specGloss = material.TryGetCapability<SpecGlossCapability>();
            if (specGloss != null)
            {
                Apply(specGloss.SpecularMap, TextureType.Specular);
                Apply(specGloss.GlossMap, TextureType.Gloss);
                Apply(specGloss.DiffuseMap, TextureType.Diffuse);
                Apply(specGloss.NormalMap, TextureType.Normal);
                Apply(specGloss.Mask, TextureType.Mask);
            }

            var advanced = material.TryGetCapability<AdvancedMaterialCapability>();
            if (advanced != null)
            {
                Apply(advanced.DirtMap, TextureType.Decal_dirtmap);
                Apply(advanced.DirtMask, TextureType.Decal_dirtmask);
                Apply(advanced.DecalMask, TextureType.Decal_mask);
                Apply(advanced.SkinMask, TextureType.Skin_mask);
            }

            var emissive = material.TryGetCapability<EmissiveCapability>();
            if (emissive != null)
            {
                Apply(emissive.Emissive, TextureType.Emissive);
                Apply(emissive.EmissiveDistortion, TextureType.EmissiveDistortion);
            }

            void Apply(TextureInput texture, TextureType type)
            {
                if (!texturePaths.TryGetValue(type, out var path))
                    return;

                texture.TexturePath = path;
                texture.UseTexture = !string.IsNullOrWhiteSpace(path);
            }
        }

        void UpdatedPreferedMaterialBasedOnWsMaterial(Game currentGame, WsModelMaterialFile wsModelMaterial, ref CapabilityMaterialsEnum preferredMaterial)
        {
            if ((currentGame == Game.Warhammer3 || currentGame == Game.ThreeKingdoms) == false)
                return;

            var isEmissive = wsModelMaterial.ShaderPath.Contains("emissive", StringComparison.InvariantCultureIgnoreCase);
            var isPropEmissive = wsModelMaterial.ShaderPath.Contains("prop_emissive", StringComparison.InvariantCultureIgnoreCase);
            if (isEmissive && !isPropEmissive)
                preferredMaterial = CapabilityMaterialsEnum.MetalRoughPbr_Emissive;
        }

        void UpdatedPreferedMaterialBasedOnRmv(Game currentGame, IRmvMaterial material, ref CapabilityMaterialsEnum preferredMaterial)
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

        CapabilityMaterialsEnum GetDefaultMaterial(Game currentGame)
        {
            if (currentGame == Game.Warhammer3 || currentGame == Game.ThreeKingdoms)
                return CapabilityMaterialsEnum.MetalRoughPbr_Default;
            return CapabilityMaterialsEnum.SpecGlossPbr_Default;
        }

        public CapabilityMaterial CreateMaterial(CapabilityMaterialsEnum type)
        {
            return type switch
            {
                CapabilityMaterialsEnum.MetalRoughPbr_Default => new Shaders.MetalRough.DefaultMaterial(_resourceLibrary),
                CapabilityMaterialsEnum.MetalRoughPbr_Emissive => new Shaders.MetalRough.EmissiveMaterial(_resourceLibrary),
                CapabilityMaterialsEnum.SpecGlossPbr_Default => new Shaders.SpecGloss.DefaultMaterial(_resourceLibrary),
                CapabilityMaterialsEnum.SpecGlossPbr_Advanced => new Shaders.SpecGloss.AdvancedRmvMaterial(_resourceLibrary),

                _ => throw new Exception($"Material of type {type} is not supported by {nameof(CapabilityMaterialFactory)}"),
            };
        }

        public List<CapabilityMaterialsEnum> GetPossibleMaterials()
        {
            var currentGame = _applicationSettingsService.CurrentSettings.CurrentGame;
            switch (currentGame)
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
                    throw new Exception($"Unkown game {currentGame} in {nameof(GetPossibleMaterials)}");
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

