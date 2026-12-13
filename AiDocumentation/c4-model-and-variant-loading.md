# C4 architecture: model, material, texture, WsModel, and VariantMesh loading

## Scope

This document maps the loading paths used to open:

- `.rigid_model_v2` RMV2 geometry
- `.wsmodel` geometry/material assembly XML
- `.variantmeshdefinition` recursive variant composition
- `.material` external material XML
- DDS and other texture resources
- renderer capability materials

Primary implementation areas:

- `Shared/GameFiles/RigidModel/`
- `Shared/GameFiles/WsModel/`
- `Shared/GameFiles/Vmd/`
- `GameWorld/GameWorldCore/GameWorld.Core/Services/`
- `GameWorld/GameWorldCore/GameWorld.Core/Rendering/Materials/`
- `Editors/Kitbashing/KitbasherEditor/`

## C4 — Context

```mermaid
C4Context
    title AssetEditor model loading context

    Person(user, "Editor user", "Opens rigid models, WsModels, variantmeshdefinitions and reference scenes")
    System(assetEditor, "AssetEditor", "Loads CA pack files, resolves model assets, and renders editable scene nodes")
    System_Ext(gamePacks, "Creative Assembly pack files", "Contain RMV2, WsModel, material, variantmeshdefinition and DDS assets")
    System_Ext(gameFolder, "Game folders and file systems", "Provide game data, previews and direct system-folder packs")

    Rel(user, assetEditor, "Open model file", "UI/editor")
    Rel(assetEditor, gamePacks, "Find and read packed assets", "PackFileService")
    Rel(assetEditor, gameFolder, "Load direct files/system folders", "PackFileContainer")
```

## C4 — Containers

```mermaid
C4Container
    title AssetEditor model-loading containers

    Person(user, "Editor user")

    Container_Boundary(app, "AssetEditor application") {
        Container(editorUi, "Editor UI", "WPF", "Kitbash, reference mesh and variantmesh editors")
        Container(assetEditorCore, "Shared Core", "C#", "Pack files, settings, events and file lookup")
        Container(gameFormats, "Shared Game Formats", "C#", "RMV2, WsModel, material XML and VariantMesh parsers")
        Container(gameWorld, "GameWorld Core", "C#", "Asset resolution, mesh building, materials and rendering")
    }

    Container_Ext(packs, "Game pack files", "PFH packs", "Binary/text assets")
    Container_Ext(disk, "Game data folders", "Files", "Direct/system-folder assets")
    Container_Ext(gpu, "Graphics device", "Direct3D", "Texture2D and GPU mesh buffers")

    Rel(user, editorUi, "Opens and previews models")
    Rel(editorUi, assetEditorCore, "Requests PackFiles")
    Rel(editorUi, gameWorld, "Creates scene nodes")
    Rel(gameWorld, gameFormats, "Parses and converts assets")
    Rel(assetEditorCore, packs, "Reads indexed pack data")
    Rel(assetEditorCore, disk, "Reads folder data")
    Rel(gameWorld, gpu, "Uploads meshes/textures")
```

## C4 — Components: direct RMV2/RMV2+WsModel flow

```mermaid
C4Component
    title Direct RMV2 and WsModel loading components

    Container_Boundary(ui, "Editor/UI") {
        Component(openModel, "Open model command", "Kitbash UI", "Accepts RMV2, WsModel and VariantMeshDefinition")
        Component(sceneCreator, "KitbashSceneCreator", "C#", "Creates Kitbash scene nodes and save warnings")
    }

    Container_Boundary(gameworld, "GameWorld/Core") {
        Component(assetResolver, "ModelAssetResolver", "C#", "Resolves RMV2/WsModel geometry and effective part materials")
        Component(rmvLoader, "Rmv2ModelNodeLoader", "C#", "Creates Lod/mesh scene nodes")
        Component(meshBuilder, "MeshBuilderService", "C#", "Converts CommonVertex data to MeshObject")
        Component(matFactory, "CapabilityMaterialFactory", "C#", "Chooses renderer capability material")
        Component(textureResolver, "MissingTextureResolver", "C#", "Maps missing WH2 texture names to WH3 equivalents")
        Component(resourceLibrary, "ScopedResourceLibrary", "C#", "Caches GPU textures and shader resources")
    }

    Container_Boundary(formats, "Shared/GameFormats") {
        Component(rmvFactory, "ModelFactory", "C#", "Loads RMV2 headers, Lod headers, meshes, vertices and indices")
        Component(wsModel, "WsModelFile", "XML parser", "Maps Lod/part indices to material paths")
        Component(wsMaterial, "WsModelMaterialFile", "XML parser", "Maps shader, parameters and texture paths")
        Component(rmvMaterials, "RMV2 MaterialFactory", "C#", "Loads weighted/short RMV2 material headers")
    }

    Container_Boundary(core, "Shared/Core") {
        Component(packService, "IPackFileService", "C#", "Finds sibling/model/material/texture PackFiles")
    }

    Rel(openModel, sceneCreator, "Open PackFile")
    Rel(sceneCreator, assetResolver, "Resolve(input)")
    Rel(assetResolver, packService, "Find RMV2, sibling WsModel and .material files")
    Rel(assetResolver, rmvFactory, "Load RMV2 bytes")
    Rel(assetResolver, wsModel, "Parse .wsmodel")
    Rel(assetResolver, wsMaterial, "Parse mapped .material files")
    Rel(rmvFactory, rmvMaterials, "Load embedded material by type/size")
    Rel(assetResolver, rmvLoader, "ResolvedModelAsset")
    Rel(rmvLoader, meshBuilder, "Build mesh from weighted decoded vertices")
    Rel(rmvLoader, matFactory, "Create capability material")
    Rel(matFactory, textureResolver, "Resolve missing WH3 texture names")
    Rel(matFactory, resourceLibrary, "Load texture inputs")
    Rel(resourceLibrary, packService, "Resolve texture PackFile bytes")
```

## C4 — Component: VariantMeshDefinition flow

```mermaid
C4Component
    title VariantMeshDefinition composition components

    Container_Boundary(vmd, "VariantMesh composition") {
        Component(vmdResolver, "VariantMeshCompositionResolver", "C#", "Parses and recursively resolves definitions")
        Component(vmdLoader, "VariantMeshDefinitionLoader", "C#", "XML-deserializes .variantmeshdefinition")
        Component(modelResolver, "IModelAssetResolver", "C#", "Resolves selected RMV2/WsModel candidates")
    }

    Container_Boundary(scene, "Scene construction") {
        Component(complexLoader, "ComplexMeshLoader", "C#", "Creates slot nodes and attaches selected model nodes")
        Component(rmvNodeLoader, "Rmv2ModelNodeLoader", "C#", "Creates Lod and mesh nodes")
    }

    Container_Boundary(core, "Shared/Core") {
        Component(packService, "IPackFileService", "C#", "Find files and resolve relative paths")
    }

    Rel(vmdResolver, vmdLoader, "Load XML")
    Rel(vmdResolver, packService, "Find model, nested definition and slot candidates")
    Rel(vmdResolver, modelResolver, "Resolve selected RMV2/WsModel candidates")
    Rel(vmdResolver, complexLoader, "ResolvedVariantMeshComposition")
    Rel(complexLoader, rmvNodeLoader, "Build selected model assets")
```

## Sequence — RMV2 opened directly

```mermaid
sequenceDiagram
    participant User
    participant Editor as KitbashSceneCreator
    participant Resolver as ModelAssetResolver
    participant PFS as PackFileService
    participant RMV as ModelFactory
    participant Mesh as Rmv2ModelNodeLoader
    participant Mat as CapabilityMaterialFactory
    participant Tex as ScopedResourceLibrary

    User->>Editor: Open .rigid_model_v2
    Editor->>Resolver: Resolve(PackFile)
    Resolver->>PFS: Find sibling .wsmodel
    Resolver->>RMV: Load(geometry bytes)
    RMV-->>Resolver: RmvFile + Lod/mesh/material/vertices
    opt sibling/mapped .wsmodel exists
        Resolver->>PFS: Find .wsmodel / .material files
        Resolver-->>Resolver: Parse WsModel and material XML
    end
    Resolver-->>Editor: ResolvedModelAsset
    Editor->>Mesh: Create Lod nodes
    loop each supported weighted mesh
        Mesh->>Mesh: Build MeshObject vertices/indices
        Mesh->>Mat: Create capability material
        Mat->>PFS: Resolve missing texture paths
        Mat->>Tex: Load texture inputs
        Tex-->>Mat: GPU Texture2D or null
    end
```

## Sequence — VariantMeshDefinition opened

```mermaid
sequenceDiagram
    participant User
    participant UI as VariantMesh UI
    participant VMD as VariantMeshCompositionResolver
    participant XML as VariantMeshDefinitionLoader
    participant PFS as PackFileService
    participant Resolver as ModelAssetResolver
    participant Scene as ComplexMeshLoader

    User->>UI: Open .variantmeshdefinition
    UI->>VMD: Resolve(PackFile)
    VMD->>XML: Deserialize root definition
    loop model and slot candidates
        VMD->>PFS: Find candidate files
        VMD->>Resolver: Resolve RMV2 or WsModel candidate
        Resolver-->>VMD: ResolvedModelAsset
    end
    VMD-->>UI: ResolvedVariantMeshComposition
    UI->>Scene: Build root/slot scene hierarchy
```

## Material and texture responsibility map

```mermaid
flowchart LR
    RMV[RMV2 embedded material] --> Resolver[ModelAssetResolver]
    WS[WsModel XML] --> Resolver
    WM[.material XML] --> Resolver
    Resolver --> Effective[Effective Lod/part material]

    Effective --> WSM[WsModel material override]
    Effective --> RMVFallback[RMV2 fallback material]

    WSM --> Factory[CapabilityMaterialFactory]
    RMVFallback --> Factory

    Factory --> Shader[Capability shader selection]
    Shader --> TextureInputs[TextureInput / TextureList mapping]
    TextureInputs --> Missing[MissingTextureResolver]
    Missing --> PFS[PackFileService]
    TextureInputs --> Cache[ScopedResourceLibrary]
    PFS --> Cache
    Cache --> GPU[GPU Texture2D]
```

## Improvement findings

### 1. Asset resolution is split across several overlapping services

`ModelAssetResolver`, `VariantMeshCompositionResolver`, `ComplexMeshLoader`, and `Rmv2ModelNodeLoader` all participate in asset interpretation. The boundaries are improving, but RMV2/WsModel resolution is still partly coupled to scene construction.

Risk:

- Model resolution semantics can differ from VMD composition semantics.
- Diagnostics are string lists rather than structured errors.
- The same asset can be discovered or resolved more than once.

### 2. WsModel completeness validation happens before each part material loads

`ModelAssetResolver` determines whether WsModel mappings are complete, then resolves material files separately.

Risks:

- Missing one `.material` file falls back per-part but is mixed with mapping diagnostics.
- WsModel/XML and pack lookup errors are not typed consistently.
- No stable `ResolvedMaterial` status distinguishes mapped, fallback, missing, and parse-failed states.

### 3. Material selection mixes data interpretation and rendering policy

`CapabilityMaterialFactory`:

- selects a capability shader by game and WsModel shader
- initializes the shader
- fills missing textures
- queries the pack service

This is useful but not a pure factory. Texture fallback policy, shader policy, and asset lookup are combined.

Recommended separation:

- Material identity/resolution
- Capability shader selection
- Texture path resolution
- GPU resource creation

### 4. Texture resolution has multiple fallback mechanisms

Texture paths can come from:

- RMV2 embedded textures
- `.material` XML textures
- WsModel material parameters
- `MissingTextureResolver`
- defaults inside capability materials

There is no single ordered, inspectable texture-resolution policy.

Risks:

- A fallback may silently replace a declared texture.
- Missing textures are cached as `null` and can hide transient load failures.
- Filename normalization is repeated across different layers.

### 5. Texture caching is scoped but key identity is weak

`ScopedResourceLibrary` caches by a supplied fileName or joined texture-array key. It can avoid GPU duplication, but:

- case normalization is not centrally guaranteed
- missing/null results can remain cached
- force-refresh behavior is intertwined with cache lookup
- texture arrays use separator-based string keys

### 6. RMV2 loading and material loading are not strictly separated

`ModelFactory.Load()` loads geometry and material headers together. Mesh skipping is in `Rmv2ModelNodeLoader`, while unsupported-mesh warnings are in `KitbashSceneCreator`.

Risks:

- Geometry success can be coupled to material parser quirks.
- Unsupported meshes are classified in multiple places.
- Same `MeshList` indexing logic may be repeated for Lod/part mapping.

### 7. VariantMesh composition is stronger than older scene-only logic

`VariantMeshCompositionResolver` already separates composition from scene-node construction and has cycle diagnostics. This is a good pattern for other loaders.

Remaining opportunities:

- Expose structured candidate-selection reasons
- Centralize candidate extension classification
- Add probability selection if future gameplay variants need deterministic randomization
- Reuse the resolved composition for viewport and exporters

## Improvement plan

No changes are requested yet. Recommended staged plan:

### Phase 1 — Structured resolution results

Create typed diagnostics/result states for:

- geometry missing/parse failure
- WsModel missing/parse failure
- material missing/parse failure
- texture missing/load failure
- RMV2 mesh skipped
- VMD candidate rejected

Avoid broad string-only warnings.

### Phase 2 — Introduce asset resolution pipeline

A pipeline-style abstraction:

```text
Input PackFile
  -> Asset type classifier
  -> Geometry resolver
  -> Part/material resolver
  -> Texture path resolver
  -> GPU resource loader
  -> Scene-node converter
```

Keep each stage independently testable.

### Phase 3 — Separate material domains

Split `CapabilityMaterialFactory` into:

- `ModelMaterialResolver`: RMV2/WsModel effective data
- `CapabilityMaterialSelector`: game plus shader policy
- `TexturePathResolver`: RMV2/WsModel/fallback resolution
- `CapabilityMaterialFactory`: only capability initialization

### Phase 4 — Centralize texture identity

Use a normalized texture-resource key:

```text
(game? + pack/container identity + normalized path)
```

Return a typed result:

```text
Found + loaded
Found + decode/load failure
Missing + fallback used
Missing + no fallback
```

Do not cache missing/null results indefinitely.

### Phase 5 — Improve VMD resolution

- Preserve candidate-selection reason per slot
- Share cycle and parse diagnostics with UI
- Allow viewer/exporter to consume one immutable resolved composition
- Separate inline VMD probability selection from external reference lookup

### Phase 6 — Tests

Add focused repository tests for:

- RMV2-only fallback
- sibling WsModel
- explicit geometry WsModel
- missing `.material` per-part fallback
- duplicate or missing Lod/part mappings
- WH2-to-WH3 texture fallback
- missing texture cache behavior
- VMD nested cycle
- VMD inline-before-reference selection
- RMV2 unsupported mesh classification

## Confirmation

The diagrams and review are documentation only. No improvement implementation was performed. Confirm before I proceed with any code changes.
