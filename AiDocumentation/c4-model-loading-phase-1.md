# C4 model loading — Phase 1 implementation review

## Scope completed

Phase 1 adds structured resolution foundations without changing existing RMV2/WsModel scene behavior or public resolver method signatures.

### Production changes

- Added shared typed resolution metadata in `ResolutionDiagnostics.cs`:
  - `ResolutionState`
  - `ResolutionDiagnosticSeverity`
  - `ResolutionDiagnosticCategory`
  - `ResolutionDiagnosticCode`
  - `ResolutionDiagnostic`
  - `ResolutionDiagnostics`
- Updated `ModelAssetResolver` results:
  - `ResolvedModelMaterials` exposes `ResolutionDiagnostics` and `ResolutionState`.
  - `ResolvedModelAsset` exposes `ResolutionDiagnostics` and `ResolutionState`.
  - Existing `Diagnostics` lists remain unchanged and are preserved as string compatibility output.
  - Existing result constructors remain available; typed overloads are additive.
  - `ModelAssetResolutionException` now carries an optional typed diagnostic while preserving existing constructors and messages.
- Updated `VariantMeshCompositionResolver` results:
  - `ResolvedVariantMeshComposition` exposes typed diagnostics and resolution state.
  - `ResolvedVariantMeshNode` and `ResolvedVariantMeshSlot` expose typed diagnostics and resolution state.
  - Existing composition constructors and string `Diagnostics` remain available.
  - Existing VMD messages are classified into typed codes through a compatibility adapter.

### Diagnostic classification

Typed codes now cover:

- geometry missing or unreadable;
- WsModel missing or unreadable;
- Lod/part `.material` mapping and read failures;
- Lod/part mapping duplicate or missing entries;
- unsupported RMV2 mesh/layout parts;
- unsupported model input;
- VMD parse failures and nested cycles;
- rejected VMD candidates and slots with no resolved candidate.

Texture-specific codes are included as typed enum values for future Phase 2-4 integration. Phase 1 does not change texture fallback policy or add a texture-resolution pipeline.

## C4 review

### Resolution boundaries

The structured types remain data-only and sit alongside the existing resolver result models. Composition is still separate from scene-node construction, and model resolution remains independent of MonoGame rendering types.

### Diagnostic/UI leakage

Typed codes and metadata are format/resolver concerns; existing human-readable text remains in `IReadOnlyList<string> Diagnostics` for UI and logging compatibility. VMD string compatibility diagnostics are classified into typed codes in the result adapter, without changing the resolver's current messages.

### Data and scene coupling

No scene-node or GPU behavior changed. The resolver results retain the RMV2/RmvModel data needed by existing loaders, so data interpretation and scene conversion are still separated as in the baseline architecture.

### Compatibility

- Public resolver method signatures were not changed.
- Existing string diagnostic properties and warning text were retained.
- Existing public result constructors remain valid.
- Typed overloads and properties are additive.

## Tests

NUnit coverage was added in `GameWorld.CoreTest` for:

- typed model result diagnostics and partial resolution state;
- VMD cycle typed code and failed state;
- VMD candidate rejection typed code and partial resolution state;
- existing successful RMV2/material and VMD composition behavior.

## Deferred phases

No pipeline refactor, material-domain split, texture policy/cache redesign, or additional VMD probability behavior was implemented. Those remain out of scope for this phase.
