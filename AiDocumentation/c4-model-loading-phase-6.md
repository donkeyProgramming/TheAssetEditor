# C4 model loading — Phase 6 integration and verification review

## Entry retrospective

Phase 1–5 were reviewed together with `c4-model-and-variant-loading.md`.

The implementation matches the staged plan:

- Phases 1–2 provide typed diagnostics and a compatible geometry/material/pipeline boundary.
- Phase 3 separates effective materials, shader policy, texture interpretation, and capability initialization.
- Phase 4 adds normalized container-aware texture keys and explicit cache refresh/invalidation behavior.
- Phase 5 makes VMD candidate outcomes typed and deterministic.

No obsolete boundary required a phase plan change. Compatibility APIs remain because callers still use their existing public shapes. The remaining work is integration and typed consumption, not API removal.

## Integration changes

### Scene-node diagnostics

`Rmv2ModelNodeLoader` now consumes `ResolutionDiagnostics` first. Existing string `Diagnostics` remains the fallback for compatibility callers and result producers that do not have typed entries.

### Kitbash and export consumers

The Kitbash scene creator and GLTF RMV/Ws/VMD exporters now prefer typed diagnostics and retain compatibility string fallback. VMD exports use composition diagnostics and candidate outcomes remain available for UI/export diagnostics.

### Authoritative VMD scene loading

`ComplexMeshLoader` now accepts `IVariantMeshCompositionResolver` (with a compatibility fallback) for `.variantmeshdefinition` entry. It resolves composition through the shared resolver and builds scene nodes from resolved model assets, instead of being the independent source of VMD composition interpretation.

The existing direct RMV2/WsModel `Rmv2ModelNodeLoader` path remains the scene-construction stage for resolved assets.

## Integration test

Added `TrackedShieldCompositionCreatesRmv2SceneNodes` in `VariantMeshCompositionResolverTests`.

The test crosses:

1. tracked Rome pack lookup;
2. VMD composition resolution;
3. selected RMV2 asset resolution;
4. RMV2 LOD scene-node creation.

It uses the repository test geometry context and mocked resource/dependency seams, without external or temporary files.

## Compatibility policy

No compatibility API was removed. Retained APIs include:

- existing `Resolve(PackFile)`, `ResolveMaterials(...)`, and `Rmv2ModelNodeLoader` overloads;
- string `Diagnostics` properties;
- keyed and unkeyed texture resource APIs;
- existing RMV2/VMD result constructors.

Removal is not yet safe because these APIs remain referenced across Kitbash, GLTF, BMD, and test projects. They are explicitly documented as migration adapters, not parallel resolution implementations.

## Validation status

Run targeted GameWorld tests and builds, then broader affected-project validation. Detailed command and result records should be kept in the final review.

## Validation performed

- `GameWorld.Core.csproj` build: succeeded.
- Focused resolver/cache/VMD tests: 36 passed, 0 failed.
- `AssetEditor.csproj` build: succeeded with existing warnings and 0 errors.
- Kitbash and GLTF affected projects: both built successfully.
- Kitbash `KitbashTransactionTests`: 37 passed after removing pipeline constructor ambiguity.
- Broad Kitbash suite: 167 passed, 3 failed from tracked animation/skeleton fixture parsing ("Not enough space in stream").
- Broad GLTF suite: 144 passed, 8 failed, concentrated in tracked Karl/animation fixture parsing and missing skeleton data.

## Replan / cleanup decision

Integration verification found that `ModelAssetResolutionPipeline` had two constructors, making Microsoft DI validation ambiguous. The workspace has no callers of the public pack-service convenience constructor, so it was removed as unused and safe. The staged interface constructor remains and is used by DI and unit tests.

## Deferred work

- Probability selection is still deterministic and no randomized chooser was introduced.
- GPU integration tests require an available graphics/test host and remain separate from pure pack-format tests.
- Some real VANILLA/ION fixture coverage depends on packs present in the repository or local environment.
