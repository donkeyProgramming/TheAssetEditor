# Model loading improvement implementation plan

## Purpose

This plan converts the findings in `c4-model-and-variant-loading.md` into staged repository changes.

This document is planning only. It does not authorize implementation. Start only after the user confirms the plan and the first phase to execute.

## Global rules

1. Do not change production code until the user confirms the phase.
2. Keep each phase independently buildable and testable.
3. Preserve existing behavior unless a phase explicitly changes it.
4. Prefer additive models and adapters before removing existing APIs.
5. Run focused tests before broad tests at each step.
6. Run a solution build or the smallest affected project build before completing a phase.
7. Add or update unit tests in the same phase as the production change.
8. No phase is complete until its C4 review document exists and has been checked against implementation.

## Retrospective checkpoint rule

Phase 1 has no previous-change review.

At the beginning of every later phase:

1. Review the completed work and test results from the preceding phase.
2. Re-open `c4-model-and-variant-loading.md`.
3. Re-open the preceding phase's C4 documentation, if it exists.
4. Compare intended boundaries with actual code and dependencies.
5. Identify changed constraints, missed risks, or unnecessary work.
6. Update this plan and the implementation details before making code changes.
7. Add the retrospective and replanning decisions to the phase C4 review document.

This prevents an implementation from continuing with an outdated architecture picture.

## Phase 1 — Structured resolution foundations

### Goal

Introduce typed resolution outcomes and diagnostics without changing existing scene behavior.

### Work

- Create result types for successful and failed model resolution stages.
- Add diagnostic categories for:
  - geometry missing or unreadable
  - WsModel missing or unreadable
  - `.material` missing or unreadable
  - texture missing or unreadable
  - unsupported RMV2 mesh/layout
  - VariantMeshDefinition parse failure or cycle
  - VMD candidate rejection
- Update `ModelAssetResolver` to expose structured diagnostics while retaining existing string diagnostics temporarily.
- Update `VariantMeshCompositionResolver` to attach structured candidate reasons.
- Add adapters so existing UI and scene code still receives the current public shape.
- Keep old warning text stable during this phase where possible.

### Unit tests

- RMV2 missing geometry.
- WsModel missing geometry reference.
- Missing mapped `.material` per Lod/part.
- Duplicate/missing Lod/part mapping.
- Unsupported RMV2 mesh classification.
- VMD parse failure and cycle diagnostics.
- Existing successful RMV2/WsModel resolution remains unchanged.

### Exit criteria

- Both resolvers return structured information for all known failure classes.
- Existing consumers compile without behavior changes.
- Focused resolver tests pass.

### C4 output

Create:

- `c4-model-loading-phase-1.md`

Review:

- Did resolution boundaries become clearer?
- Are diagnostics still leaking UI text into format/parsing code?
- Are data and scene responsibilities still accidentally coupled?

## Phase 2 — Asset resolution pipeline

### Entry retrospective

- Review Phase 1 implementation and tests.
- Re-open the base C4 document and `c4-model-loading-phase-1.md`.
- Replan pipeline boundaries if the structured results reveal incompatible stages.

### Goal

Create an explicit asset-resolution pipeline while retaining compatibility adapters.

### Pipeline

```text
Input PackFile
  -> asset type classification
  -> geometry resolution
  -> Lod/part material resolution
  -> texture path resolution
  -> GPU resource resolution
  -> scene-node conversion
```

### Work

- Introduce an asset-type classifier for RMV2, WsModel, and VariantMeshDefinition.
- Separate `ModelAssetResolver.Resolve()` stages into focused internal or public services.
- Make geometry resolution independent of capability-material construction.
- Make Lod/part material resolution independent of GPU resource loading.
- Keep `VariantMeshCompositionResolver` as the composition stage, not the geometry parser.
- Move mesh unsupported/skipped classification into a typed geometry-resolution result.
- Add compatibility entry points for existing callers during migration.

### Unit tests

- RMV2-only fallback.
- sibling WsModel resolution.
- explicit geometry in WsModel.
- missing geometry.
- complete/incomplete Lod/part mapping.
- VMD inline candidate before external reference.
- VMD nested cycle.
- unsupported mesh is reported and skipped consistently.

### Exit criteria

- Geometry, effective materials, and scene conversion can be tested independently.
- RMV2 and VMD paths use the same asset-resolution interpretation where intended.
- No existing editor is required to parse geometry XML directly.

### C4 output

Create:

- `c4-model-loading-phase-2.md`

Review:

- Does the pipeline match actual runtime dependencies?
- Are there two stage implementations doing the same lookup?
- Are GPU and file/data concerns still crossing boundaries?

## Phase 3 — Material domain separation

### Entry retrospective

- Review Phase 2 pipeline changes and test failures.
- Re-open `c4-model-loading-phase-2.md` and `c4-model-and-variant-loading.md`.
- Decide whether the material split is still the right boundary or whether the pipeline already isolates enough responsibility.

### Goal

Separate effective material interpretation from renderer capability initialization and texture path resolution.

### Work

- Split model material resolution from `CapabilityMaterialFactory`:
  - effective Lod/part material resolution
  - capability shader selection
  - texture path resolution
  - capability initialization
- Introduce an explicit effective-material type containing:
  - source RMV2 material
  - optional WsModel material
  - resolved texture paths
  - shader policy
  - resolution diagnostics
- Refactor `CapabilityMaterialFactory.Create()` into capability initialization only where practical.
- Move game-dependent shader selection into a dedicated selector.
- Keep public compatibility overloads temporarily.

### Unit tests

- RMV2-only weighted material.
- sibling WsModel override.
- emissive shader selection.
- specular/gloss and metal/rough defaults.
- decal/dirt/skin classification.
- missing `.material` fallback.
- WsModel texture override versus RMV2 texture fallback.
- capability serialization round trips.

### Exit criteria

- `CapabilityMaterialFactory` does not choose texture fallback paths or inspect missing-pack resources directly.
- Effective material resolution can run without constructing GPU objects.
- Capability shader selection is independently testable.

### C4 output

Create:

- `c4-model-loading-phase-3.md`

Review:

- Are material and texture responsibilities separated enough?
- Does the renderer depend on format-specific RMV2 types unnecessarily?
- Are compatibility overloads temporary and documented?

## Phase 4 — Texture identity and fallback policy

### Entry retrospective

- Review Phase 3 material boundaries and tests.
- Re-open `c4-model-loading-phase-3.md` and the texture sections of the base C4 document.
- Replan cache keys or fallback policy if the resolved-material model changed ownership.

### Goal

Create one ordered, typed texture-resolution policy and consistent resource-cache keys.

### Work

- Centralize normalized texture lookup keys.
- Include pack/container identity when two containers can expose the same relative path.
- Define ordered fallback policy:
  1. WsModel declared texture
  2. `.material` declared texture
  3. RMV2 embedded texture
  4. WH2-to-WH3 known fallback
  5. capability default
  6. missing/no-fallback result
- Return typed texture-resolution results.
- Avoid caching missing/null results indefinitely.
- Rework `ScopedResourceLibrary` cache APIs for explicit get/load/refresh semantics.
- Add cache invalidation when pack containers or source files change.

### Unit tests

- normalized case and slash keys
- same path from two containers does not collide
- explicit WsModel override wins
- `.material` texture wins over RMV2 fallback when mapped
- missing `.material` falls back per-part
- WH2 diffuse/specular/gloss to WH3 equivalents
- missing texture is not cached as success
- force-refresh reloads and replaces cache entry
- texture-array cache key collisions
- pack reload invalidates stale texture

### Exit criteria

- Texture fallback order is centralized and documented.
- Cache identity is deterministic and container-aware.
- Missing resources have explicit typed outcomes.
- No caller repeatedly performs ad-hoc `FindFile()` fallback logic.

### C4 output

Create:

- `c4-model-loading-phase-4.md`

Review:

- Is the texture system still independent of scene-node code?
- Are cache invalidation boundaries complete?
- Did phase 3 material models need adjustment for texture policy outcomes?

## Phase 5 — VariantMesh composition improvements

### Entry retrospective

- Review Phase 4 texture results and cache invalidation.
- Re-open `c4-model-loading-phase-4.md` and the VMD sections of the base C4 document.
- Check whether texture fixes affect VMD candidate feasibility or diagnostics.

### Goal

Make VMD resolution deterministic, structured, and reusable across viewers and exporters.

### Work

- Preserve a typed selection reason for every VMD slot candidate.
- Centralize candidate extension classification.
- Preserve inline-before-external-reference selection unless a clearer policy supersedes it.
- Make cycle diagnostics structured and stable.
- Add an immutable resolved composition output for consumers.
- Reuse one resolved composition in viewport and export paths where practical.
- Separate probability selection from file resolution.

### Unit tests

- nested VMD cycle
- missing root model
- inline mesh before external reference
- external reference before fallback
- invalid candidate extension
- missing nested candidate
- duplicate/ambiguous slot names
- deterministic probability selection with an injected seed or deterministic chooser
- resolved composition reuse by viewport/export consumers

### Exit criteria

- VMD has one authoritative composition resolver.
- Candidate outcomes explain why a slot selected or rejected an asset.
- Viewport and export paths consume the same resolved model/material interpretation.

### C4 output

Create:

- `c4-model-loading-phase-5.md`

Review:

- Has VMD selection diverged from RMV2/WsModel resolution?
- Are probability and resolution responsibilities cleanly separated?
- Are exporters and viewport consumers now structurally equivalent?

## Phase 6 — Integration, compatibility, and final verification

### Entry retrospective

- Review all preceding phase C4 documents.
- Re-open `c4-model-and-variant-loading.md` and compare it to the final implementation.
- Remove or replan obsolete boundaries before final cleanup.

### Goal

Remove obsolete temporary APIs and complete repository-wide validation.

### Work

- Remove compatibility adapters only when no callers remain.
- Update editor diagnostics and save warnings to use structured results.
- Update all direct RMV2, WsModel, VMD, and reference-model loading entry points.
- Add integration tests spanning pack lookup through scene-node creation.
- Run broad tests for Kitbash, GLTF, skeleton, and variant mesh flows.
- Update final documentation and examples.

### Unit and integration tests

- whole RMV2-only open/save flow
- sibling WsModel open/save flow
- explicit WsModel geometry open flow
- VMD nested composition open flow
- missing texture open and fallback flow
- unsupported mesh warning flow
- ION RMV2 and ION ANIM regressions
- WH3 VANILLA model/material/texture compatibility
- direct system-folder loading
- pack reload and cache invalidation

### Exit criteria

- All affected projects build.
- Focused and integration tests pass.
- No temporary compatibility APIs are left without a removal plan.
- Diagnostic strings are backed by structured categories.
- C4 documentation reflects the final code rather than planned code.

### C4 output

Create:

- `c4-model-loading-final.md`

Final review:

- Are context/container/component diagrams accurate?
- Are sequence diagrams accurate for RMV2, WsModel, and VMD paths?
- Are material/texture responsibility boundaries visible and stable?
- What risks remain outside this plan?

## Overall testing strategy

For every phase:

- Run focused unit tests for changed classes.
- Run affected project builds.
- Run one integration test crossing the resolver/scene boundary.
- Run broad relevant test suites before phase completion.
- Add regression tests before changing existing fallback behavior.

For each C4 phase document:

- Link the changed components and exact source areas.
- State which old components remain and why.
- State known technical debt left after the phase.
- Record any replanning decisions made at the beginning of the phase.

## Deliverables

- `c4-model-and-variant-loading.md`: baseline architecture.
- `c4-model-loading-phase-1.md`: structured results review.
- `c4-model-loading-phase-2.md`: pipeline review.
- `c4-model-loading-phase-3.md`: material separation review.
- `c4-model-loading-phase-4.md`: texture identity/fallback review.
- `c4-model-loading-phase-5.md`: VMD composition review.
- `c4-model-loading-final.md`: final architecture review.

## Confirmation required

Implementation should not begin until the user confirms:

1. the phase order;
2. the boundaries proposed for each phase;
3. whether any phase should be split or merged; and
4. which phase to start with.
