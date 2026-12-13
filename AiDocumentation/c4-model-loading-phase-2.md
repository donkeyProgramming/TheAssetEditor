# C4 model loading — Phase 2 implementation review

## Scope completed

Phase 2 adds an explicit, compatibility-preserving asset-resolution pipeline for direct RMV2/WsModel and VMD interpretation.

## Entry retrospective

The Phase 1 implementation was reviewed from `c4-model-loading-phase-1.md`, and the base C4 document was re-opened. The intended Phase 2 boundary was retained, with two constraints:

- Phase 2 will not split material interpretation, shader, texture, or GPU concerns (deferred to later phases).
- Existing `Resolve()` and `ResolveMaterials()` signatures and result shapes remain the compatibility surface.

The entry retrospective is recorded separately in `c4-model-loading-phase-2-retrospective.md`.

## Production changes

### Asset/type classification

Added in `ModelAssetResolutionPipeline.cs`:

- `ModelAssetType`: RMV2, WsModel, VMD, or unsupported.
- `IModelAssetTypeClassifier` and `ModelAssetTypeClassifier`.

VMD candidate interpretation now uses the shared classifier for RMV2/WsModel/VMD classification.

### Geometry stage

Added:

- `ResolvedGeometryAsset` — geometry-only resolution result with input, geometry file, optional WsModel data, RMV2 model, compatibility diagnostics, typed diagnostics, and resolution state.
- `IModelGeometryResolutionStage` and `ModelGeometryResolutionStage`.
- `ModelAssetResolver.ResolveGeometry(PackFile)`.

`ResolveGeometry()` owns RMV2/sibling-WsModel/explicit-WsModel lookup and RMV2 parsing. It does not create capability materials or GPU resources.

Unsupported RMV2 mesh/layout parts are now classified during geometry resolution as `UnsupportedRmv2Mesh` typed diagnostics. The existing scene-node loader retains the same skip behavior and warning text for compatibility.

### Lod/part material stage

Added:

- `ILodPartMaterialResolutionStage`.
- `LodPartMaterialResolutionStage`.

The stage exposes Lod/part effective material resolution independently of capability and GPU material construction and delegates to the existing `ResolveMaterials()` implementation. Effective RMV2/WsModel and `.material` interpretation remains unchanged.

### Pipeline

Added:

- `IModelAssetResolutionPipeline`.
- `ModelAssetResolutionPipeline`.

The pipeline performs:

```text
asset classification
  -> geometry resolution
  -> Lod/part material resolution
  -> compatible ResolvedModelAsset construction
```

The existing `ModelAssetResolver.Resolve(PackFile)` now composes the same geometry and material stages internally. Public resolver signatures and result constructors remain compatible.

### Dependency injection

The additive classifier, geometry stage, Lod/part material stage, and pipeline interfaces are registered in `DependencyInjectionContainer.cs`.

## C4 review

### Pipeline/runtime dependencies

The pipeline matches runtime ownership: pack lookup and format parsing occur in the geometry/material stages, while scene conversion remains in `Rmv2ModelNodeLoader` and `ComplexMeshLoader`. Capability, texture, and GPU concerns are still outside Phase 2 pipeline stages.

### Duplicate stage implementations

There is only one geometry/material implementation: `ModelAssetResolver.ResolveGeometry()` and `ResolveMaterials()` are the compatibility implementation and the stage adapters delegate to them. The pipeline and existing `Resolve()` compose these operations rather than maintaining separate lookup logic.

### GPU/file boundary

No Phase 2 stage constructs GPU objects or capability materials. `ResolvedModelMaterial` may still contain existing effective texture data and compatibility texture fallback behavior, which is intentionally deferred to later phases.

### VMD boundary

`VariantMeshCompositionResolver` remains the composition stage. It uses the shared asset classifier and `IModelAssetResolver`; it does not parse RMV2 geometry itself. Inline candidates remain before external references and nested cycles retain existing diagnostics.

## Tests

NUnit coverage in `GameWorld.CoreTest/Services/ModelAssetResolverTests.cs` includes:

- RMV2, WsModel, VMD, and unsupported asset classification.
- Pipeline composition of geometry and Lod/part material stages.
- Existing effective-material RMV2/WsModel behavior.
- Existing typed unsupported-mesh compatibility result.

Existing VMD tests continue to cover candidate selection, inline/nested behavior, and cycle diagnostics.

## Validation

- Focused resolver tests: 17 total, 17 passed.
- `GameWorld.Core.csproj`: build succeeded.
- `AssetEditor.csproj`: build succeeded with existing warnings only.

## Deferred phases

Phase 2 does not implement material-domain separation, centralized texture identity/fallback policy, cache redesign, or probability handling. Those remain in Phases 3-6.
