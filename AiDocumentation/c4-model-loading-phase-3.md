# C4 model loading — Phase 3 implementation review

## Entry retrospective

Phase 2 and its tests were reviewed, along with `c4-model-loading-phase-2.md` and `c4-model-and-variant-loading.md`. The Phase 2 pipeline remains the correct boundary:

- geometry resolution stays in `ModelGeometryResolutionStage`;
- Lod/part material interpretation stays in `LodPartMaterialResolutionStage`;
- VMD composition remains separate;
- GPU/resource loading is not pulled into model format parsing.

No Phase 2 replan was required. The material split can be added compatibly around the existing `ResolvedModelMaterial` and `CapabilityMaterialFactory` APIs.

## Scope completed

Phase 3 separates the Phase 2 effective material data from renderer capability and texture ownership.

### Effective materials

Added `EffectiveModelMaterial` and `IEffectiveModelMaterialResolver` in `Rendering/Materials/EffectiveModelMaterial.cs`.

The explicit effective type contains:

- source RMV2 material;
- optional WsModel material and source path;
- resolved texture-path dictionary;
- capability shader policy;
- explicit/weighted alpha state;
- typed resolution diagnostics.

`ResolvedModelMaterial` remains the compatibility surface and now exposes `EffectiveMaterial` as an additive adapter property.

### Shader selection

Added `ICapabilityShaderSelector` and `CapabilityShaderSelector`.

Selection now owns:

- WH3/3K metal/rough defaults;
- emissive versus non-emissive WH3 WsModel policy;
- specular/gloss defaults;
- decal/dirt/skin advanced specular/gloss policy.

The selector is independently testable and no longer requires capability construction.

### Texture paths

Added `ITexturePathResolver` and `ModelTexturePathResolver`.

It owns:

- RMV2 texture extraction;
- explicit WsModel texture overrides;
- WH2-to-WH3 known-name fallback lookup;
- removal of superseded diffuse/specular/gloss fallback channels.

`ResolvedModelMaterial.Create()` delegates texture fallback lookup to this resolver instead of embedding fallback policy in the resolved result.

### Capability initialization

`CapabilityMaterialFactory.Create(IRmvMaterial, WsModelMaterialFile)` remains compatible. It now resolves an effective material and initializes capabilities from that result.

The factory also accepts `Create(EffectiveModelMaterial)`. It creates the selected capability material, initializes capability parameters, and applies resolved texture paths. It no longer owns pack lookup or `MissingTextureResolver` calls.

The existing `CreateMaterial`, `ChangeMaterial`, and `GetPossibleMaterials` APIs remain unchanged.

### Pipeline and DI adapters

`ModelAssetResolver` accepts an optional `IEffectiveModelMaterialResolver`; Lod/part resolution uses it when present and otherwise retains the existing compatibility construction.

`Rmv2ModelNodeLoader` prefers the effective overload and retains its source RMV/Ws compatibility fallback.

DI registers:

- `ITexturePathResolver -> ModelTexturePathResolver`;
- `ICapabilityShaderSelector -> CapabilityShaderSelector`;
- `IEffectiveModelMaterialResolver -> EffectiveModelMaterialResolver`.

## C4 review

### Material and texture responsibilities

Effective material resolution now owns format-derived texture values and shader policy. The texture resolver owns fallback lookup. The factory owns capability object initialization only. `MissingTextureResolver` remains a low-level WH2-to-WH3 name lookup helper consumed by the texture resolver, not by capability construction.

### Renderer dependency on RMV2 types

Renderer capability initialization still requires source RMV2/WsModel types because capabilities historically serialize and initialize from those formats. New effective resolution and shader selection are renderer-independent; `CapabilityMaterialFactory` is now an adapter from effective format data to capability objects rather than a format-policy owner.

### Compatibility

Existing public overloads and result properties remain. `ResolvedModelMaterial.Create(...)`, `CapabilityMaterialFactory.Create(...)`, `Rmv2ModelNodeLoader`, and `ModelAssetResolver` signatures are preserved. Effective types and interfaces are additive.

## Tests

Focused coverage was added or retained for:

- effective RMV2/WsModel texture overrides and RMV2 fallback;
- weighted alpha and WsModel alpha override;
- emissive shader selection;
- decal/dirt/skin advanced shader selection;
- effective texture and shader-policy separation;
- existing capability-factory metal/rough, specular/gloss, emissive, decal/dirt behavior;
- existing WH2-to-WH3 missing texture behavior.

The focused test run passed 23 tests with no failures.

## Validation

- `GameWorld.Core.csproj` builds successfully.
- Focused `GameWorld.CoreTest` classes pass 23 tests; no failures.
- Existing repository nullable/analyzer warnings remain; no new Phase 3 build failures were introduced.

## Deferred phases

No texture-cache redesign, container-aware cache identity, VMD probability work, or Phases 4-6 implementation was included.