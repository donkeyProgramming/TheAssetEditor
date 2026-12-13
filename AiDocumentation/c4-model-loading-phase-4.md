# C4 model loading — Phase 4 implementation review

## Entry retrospective

Phase 3 and `c4-model-loading-phase-3.md` were reviewed together with the texture sections of `c4-model-and-variant-loading.md`.

The Phase 3 effective-material boundary remains valid:

- effective material resolution owns texture and shader interpretation;
- capability initialization owns GPU capability objects;
- `ScopedResourceLibrary` owns GPU texture caching;
- pack/container lookup remains below both effective material and cache identities.

No material-domain replan was required. The cache work was implemented as additive APIs around the existing `IScopedResourceLibrary` and `LoadTexture(...)` methods.

## Scope completed

### Texture resource identity

Added `TextureResourceKey` in `GameWorld.Core.Rendering`.

It provides:

- slash/case normalization through `PathNormalization.NormalizeFileName`;
- container identity from container type, name, and system path;
- deterministic cache keys;
- exact-key construction from a path and container or resolved `PackFile`;
- collision-safe length-prefixed texture-array cache keys.

A texture found in two containers now has distinct identities even if the relative path is identical.

### Typed texture resolution

Added typed enums and `TextureResolutionResult`:

- status: resolved, missing, or load-failed;
- source: WsModel declared, mapped `.material`, RMV2 embedded, WH2-to-WH3 fallback, capability default, or missing/no-fallback.

`ITexturePathResolver.ResolveTextures(...)` is additive and `EffectiveModelMaterial.ResolvedTextures` exposes outcomes while `ResolvedTexturePaths` remains available for compatibility.

The central fallback order is:

1. WsModel-declared texture;
2. mapped `.material` texture;
3. RMV2 embedded texture;
4. WH2 diffuse/specular/gloss to WH3 base-colour/material-map fallback;
5. capability default;
6. missing/no-fallback.

Capability defaults remain represented by capability initialization when no declared or fallback path is available; the resolver emits missing/no-fallback where no path was resolved.

### Cache semantics

`ScopedResourceLibrary` now:

- caches only successfully loaded `Texture2D` instances;
- does not cache missing/null load results;
- exposes `GetTexture`, keyed `LoadTexture`, and `RefreshTexture` operations;
- preserves existing string `LoadTexture(...)` and `LoadTextureArray(...)` APIs;
- uses container-aware keys for keyed loads;
- uses collision-safe array cache keys;
- disposes and replaces entries on force refresh;
- evicts changed, added, removed, moved, renamed, and reloaded pack resources.

Keyed loading resolves the exact owning container when the key was created from a container or `PackFile`, avoiding same-relative-path collisions.

### Compatibility

No existing public `ScopedResourceLibrary` string overloads or existing `EffectiveModelMaterial.ResolvedTexturePaths` properties were removed. New typed/keyed overloads are additive.

## C4 review

### Texture identity boundary

Texture lookup now has one normalized key model. The cache no longer builds identity from unstructured joined strings or caches null results.

### Container ownership

Container identity is included when resolution can identify the owning container. Unowned or from-file paths use an explicit unowned identity rather than pretending to belong to a pack.

### Pack invalidation

File, folder, rename, move, and whole-pack events evict cache entries. Successful entries are disposed and removed; missing entries are naturally absent and rechecked after relevant pack changes.

### Effective material responsibility

The effective material remains format-policy ownership and does not construct GPU resources. `ScopedResourceLibrary` remains the GPU/resource owner. `CapabilityMaterialFactory` continues to consume resolved path strings through the compatibility surface.

## Tests

Added/updated focused coverage in:

- `GameWorld.CoreTest/Services/TextureCacheTests.cs`
  - normalized case/slash keys;
  - same path in separate containers;
  - force refresh replacement;
  - missing textures not cached;
  - array key collision safety;
  - existing file/folder/pack invalidation behavior.
- `GameWorld.CoreTest/Services/ModelAssetResolverTests.cs`
  - WsModel, `.material`, RMV2, and missing typed outcomes.

Existing missing/WH2 texture fallback tests remain in `MissingTextureResolverTests.cs`.

## Validation

- `GameWorld.Core.csproj` build succeeded with 293 existing warnings and no compiler errors.
- Focused `TextureCacheTests`: 13 passed, 0 failed.
- Focused `ModelAssetResolverTests`: 15 passed, 0 failed.
- A combined focused run also passed 30 tests; six vanilla `MissingTextureResolverTests` parameter cases could not run in the available test environment because their pack fixtures were unavailable.

## Deferred phases

Phase 4 does not implement VMD probability/candidate work or later phases. It also does not remove compatibility overloads.
