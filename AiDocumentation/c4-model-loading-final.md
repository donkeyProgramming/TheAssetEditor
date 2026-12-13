# C4 model loading — final architecture review

## Scope

This document reflects the implemented Phase 1–6 model loading system for RMV2, WsModel, `.variantmeshdefinition`, `.material`, textures, renderer capabilities, scene nodes, Kitbash, and GLTF export.

## C4 context

```mermaid
C4Context
    title AssetEditor model-loading context — final

    Person(user, "Editor user", "Opens and edits RMV2, WsModel and VariantMeshDefinition assets")
    System(app, "AssetEditor", "Resolves packed models, creates scene nodes and exports models")
    System_Ext(packs, "CA pack containers", "RMV2, WsModel, VMD, material and texture resources")
    System_Ext(disk, "System folders", "Direct and folder-backed model resources")

    Rel(user, app, "Open, preview, edit or export")
    Rel(app, packs, "Pack lookup and reload events")
    Rel(app, disk, "Direct system-folder lookup")
```

## C4 containers

```mermaid
C4Container
    title Final model-loading containers

    Container_Boundary(app, "AssetEditor") {
        Container(editor, "Editors", "WPF/C#", "Kitbash and GLTF/UI consumers")
        Container(world, "GameWorld Core", "C#", "Resolution pipeline, scene conversion and resource cache")
        Container(formats, "Shared Game Formats", "C#", "RMV2/WsModel/VMD/material parsers")
        Container(core, "Shared Core", "C#", "Pack lookup, containers and events")
    }

    Container_Ext(gpu, "Graphics resources", "MonoGame/D3D", "Textures and mesh buffers")

    Rel(editor, world, "Resolve and create scene/export parts")
    Rel(world, formats, "Parse geometry and format XML")
    Rel(world, core, "Find and invalidate resources")
    Rel(world, gpu, "Load/cache GPU resources")
```

## C4 components

```mermaid
C4Component
    title Final direct and composition model-loading components

    Container_Boundary(world, "GameWorld Core") {
        Component(classifier, "ModelAssetTypeClassifier", "C#", "RMV2/WsModel/VMD classification")
        Component(pipeline, "ModelAssetResolutionPipeline", "C#", "Classification -> geometry -> materials")
        Component(geometry, "ModelGeometryResolutionStage", "C#", "Geometry and optional sibling/explicit WsModel")
        Component(materials, "LodPartMaterialResolutionStage", "C#", "Effective Lod/part interpretation")
        Component(vmd, "VariantMeshCompositionResolver", "C#", "Deterministic typed VMD composition")
        Component(effective, "EffectiveModelMaterialResolver", "C#", "Format texture/shader policy")
        Component(shader, "CapabilityShaderSelector", "C#", "Independent shader policy")
        Component(texture, "ModelTexturePathResolver", "C#", "Ordered typed texture fallback")
        Component(resource, "ScopedResourceLibrary", "C#", "Container-aware texture cache")
        Component(nodes, "Rmv2ModelNodeLoader / ComplexMeshLoader", "C#", "Scene-node conversion")
    }

    Container_Boundary(formats, "Shared Game Formats") {
        Component(rmv, "RMV2 parsers", "C#", "Geometry and embedded materials")
        Component(ws, "WsModel/material parsers", "XML/C#", "Mappings, shaders and textures")
        Component(vmdFormat, "VMD parser", "XML/C#", "Slots and candidate declarations")
    }

    Rel(pipeline, classifier, "Classify")
    Rel(pipeline, geometry, "Resolve geometry")
    Rel(pipeline, materials, "Resolve Lod/part materials")
    Rel(geometry, rmv, "Parse RMV2")
    Rel(geometry, ws, "Parse WsModel")
    Rel(materials, effective, "Resolve effective material")
    Rel(effective, shader, "Choose shader")
    Rel(effective, texture, "Resolve texture paths")
    Rel(texture, resource, "Key and load textures")
    Rel(vmd, pipeline, "Resolve model candidates")
    Rel(vmd, nodes, "Resolved composition")
```

## Sequence — direct RMV2/WsModel

```mermaid
sequenceDiagram
    participant UI as Editor/Kitbash
    participant Pipeline as Resolution Pipeline
    participant Core as PackFileService
    participant Format as RMV2/WsModel parsers
    participant Effective as Effective Material
    participant Nodes as Rmv2ModelNodeLoader

    UI->>Pipeline: Resolve(input)
    Pipeline->>Core: Find sibling/explicit resources
    Pipeline->>Format: Parse geometry and materials
    Format-->>Pipeline: Geometry and source data
    Pipeline->>Effective: Resolve Lod/part materials
    Effective-->>Pipeline: Shader and texture policy
    Pipeline-->>UI: ResolvedModelAsset + typed diagnostics
    UI->>Nodes: Create scene nodes from asset
    Nodes-->>UI: Lod/Mesh nodes
```

## Sequence — VMD composition

```mermaid
sequenceDiagram
    participant UI as Kitbash/GLTF
    participant VMD as VariantMeshCompositionResolver
    participant Core as PackFileService
    participant Pipeline as ModelAssetResolver/Pipeline
    participant Scene as ComplexMeshLoader

    UI->>VMD: Resolve(VMD)
    VMD->>Core: Find root-relative candidates
    loop candidates
        VMD->>Pipeline: Resolve RMV2/WsModel or nested VMD
        Pipeline-->>VMD: Typed model result
    end
    VMD-->>UI: Immutable composition + candidate outcomes
    UI->>Scene: Load composition
    Scene->>Scene: Build resolved model/slot scene hierarchy
```

## Final responsibility boundaries

- Format parsers own RMV2/WsModel/VMD/XML interpretation.
- `ModelAssetResolutionPipeline` owns stage composition and compatibility shape adaptation.
- `EffectiveModelMaterialResolver` owns format-derived effective material data and shader policy.
- `CapabilityShaderSelector` owns independent shader selection.
- `ModelTexturePathResolver` owns ordered texture path policy.
- `ScopedResourceLibrary` owns GPU textures and container-aware cache identity.
- `VariantMeshCompositionResolver` owns VMD recursion and deterministic candidate selection.
- `Rmv2ModelNodeLoader` and `ComplexMeshLoader` own scene conversion and no longer form the authoritative VMD interpretation boundary.

## Typed diagnostics

Typed resolution data exists at model, composition, candidate, geometry, material, texture, and unsupported-mesh levels. Compatibility string diagnostics remain as adapters for callers. Direct scene and export entry points prefer typed diagnostics and fall back to strings only when no typed entries exist.

## Cache and compatibility

Texture keys normalize slash/case and include container identity. Missing resources are not cached as success. Pack/container changes evict changed entries. The keyed cache API is additive; legacy string APIs remain for active callers.

No compatibility API was removed unless it was unused and unsafe. One Phase 2 pipeline convenience constructor was removed because workspace callers no longer use it and it created ambiguous DI activation. All remaining compatibility overloads and string surfaces are still referenced or preserve public behavior.

## Validation

- `GameWorld.Core.csproj`: build succeeded, 0 warnings/errors in the final build summary.
- Focused resolver/cache/VMD suite: 36 passed, 0 failed.
- `AssetEditor.csproj`: build succeeded, 0 errors (existing warnings remain).
- Kitbash editor project: build succeeded, 0 warnings/errors.
- GLTF import/export project: build succeeded, 0 warnings/errors.
- Kitbash `KitbashTransactionTests`: 37 passed after DI ambiguity cleanup.
- Broad Kitbash suite: 167 passed, 3 failed. Remaining failures parse a tracked `humanoid01.anim` fixture with "Not enough space in stream"/missing skeleton output.
- Broad GLTF suite: 144 passed, 8 failed. Failures include tracked asset/skeleton and Karl pack import parsing limitations.

## Remaining risks

- VANILLA/ION and some tracked fixture coverage depends on fixture completeness and binary animation parsing.
- GPU/graphics-host coverage is limited in test mode.
- Random probability selection is intentionally deferred; VMD remains deterministic.
- Remaining compatibility APIs should be revisited after external plugin/API callers and future exporter migrations are inventoried.
