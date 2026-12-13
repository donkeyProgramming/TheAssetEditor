# C4 model loading — Phase 5 implementation review

## Entry retrospective

Phase 4 and `c4-model-loading-phase-4.md` were reviewed together with the VariantMesh sections of `c4-model-and-variant-loading.md`. Texture cache and fallback changes remain below VMD composition: candidate feasibility still depends on asset/model resolution, while cache identity and texture loading do not belong in `VariantMeshCompositionResolver`.

No Phase 4 replan was required. Phase 5 stays additive around the existing resolver result types and public `Resolve(PackFile)` signatures.

## Scope completed

### Typed candidate selection

`VariantMeshCompositionResolver` now records typed candidate outcomes for inline meshes, external references, and model references.

Added additive types:

- `VariantMeshCandidateKind`;
- `VariantMeshCandidateSelectionReason`;
- `VariantMeshCandidateOutcome`;
- composition-level read-only `CandidateOutcomes` snapshot;
- per-slot read-only `CandidateOutcomes` collection.

Reasons cover selection, empty references, missing candidates, unsupported extensions, model-resolution failures, VMD parse/cycle failures, and candidates with no renderable content.

### Deterministic selection

Existing candidate order is preserved:

1. inline `VARIANT_MESH` candidates, in source order;
2. external `VARIANT_MESH_REFERENCE` candidates, in source order;
3. the first candidate that produces a renderable model or nested composition.

Root-relative lookup and nested cycle behavior are unchanged. Slot probability strings remain outside file resolution and are not used to alter existing behavior; this avoids introducing random or nondeterministic selection while preserving current API compatibility.

### Shared extension classification

`IModelAssetTypeClassifier` and `ModelAssetTypeClassifier` now provide `ClassifyExtension(string)`. The VMD resolver uses it before lookup and uses `Classify(PackFile)` for resolved files. RMV2, WsModel, and VariantMeshDefinition classifications are therefore shared by candidate validation and model resolution.

### Structured VMD diagnostics

Cycles and XML parse failures now add direct typed `ResolutionDiagnostic` entries instead of relying only on string compatibility classification. Unsupported extensions, missing files, load failures, and no-content candidates also have typed candidate diagnostics.

Existing `Diagnostics` strings and warning text remain available.

### Immutable composition boundary

`ResolvedVariantMeshComposition` continues to expose the existing mutable root/node compatibility graph, but composition properties and diagnostics are fixed after construction. It now also exposes a read-only composition-wide candidate outcome snapshot. Per-slot candidate outcomes are exposed as read-only collections. The existing mutable `Slots` and selected-child properties remain for caller compatibility.

## C4 review

### VMD and RMV2/WsModel boundaries

The composition resolver remains the owner of VMD recursion, candidate order, cycles, and slot selection. Actual RMV2/WsModel interpretation remains delegated to `IModelAssetResolver`; it does not duplicate geometry or material parsing.

### Probability and resolution

Probability metadata remains format data only. Candidate lookup, extension validation, model resolution, and nested VMD resolution are deterministic and independent of randomized selection. A future probability chooser can consume the candidate outcome model without changing resolver/geometry responsibilities.

### Viewport/export reuse

The resolver remains the single composition source for existing consumers. The resolved composition now carries enough typed metadata for viewers and exporters to explain or verify selection without re-running format-specific candidate rules.

## Tests

Focused `VariantMeshCompositionResolverTests` coverage includes:

- first successfully resolved external candidate;
- nested case-insensitive cycle and typed cycle diagnostic;
- nested VMD model reference;
- root-relative candidate lookup;
- tracked real shield VMD;
- inline mesh before external reference;
- invalid candidate extension with typed unsupported-model outcome.

## Validation

- `GameWorld.Core.csproj` build succeeded.
- `AssetEditor.csproj` build succeeded.
- Focused VMD test command completed successfully with exit code 0.
- Existing repository warnings remain; no new build failures were introduced.

## Deferred work

No Phase 6 compatibility cleanup or API removal was performed. No randomized probability policy was added. No scene render loop or `RenderEngineComponent` changes were made.
