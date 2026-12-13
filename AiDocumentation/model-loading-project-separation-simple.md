# C4 proposal: a minimal two-library model-loading split

## Purpose

This is a simpler alternative to the more detailed staged model-loading plan. The goal is to reduce migration churn, not to redesign every internal model type.

The proposed split is:

- `AssetEditor.ModelLoading.Interface` — public contracts and shared data types.
- `AssetEditor.ModelLoading` — implementation library containing the existing RMV2, WsModel, and VariantMesh loading code.

`GameWorld.Core` keeps renderer-specific scene-node and capability-material code. It should consume the interface library, while the implementation library is registered once at application composition time.

## What does not move or change

To avoid drastic churn, most existing types remain conceptually unchanged:

- `RmvFile`, `RmvModel`, `RmvMesh`, Lod headers, and material headers.
- `WsModelFile` and `WsModelMaterialFile` parsing models.
- `VariantMeshDefinitionLoader` and the existing VMD classes.
- Existing binary layout readers and vertex creators.
- Existing save/resave code.
- Existing namespace names initially.
- Existing `Microsoft.Xna.Framework` vector types initially.
- Existing `Shared.Core.PackFiles` compatibility adapters can remain for the migration period.

Only ownership changes:

- format implementation moves to `AssetEditor.ModelLoading`;
- public interfaces and shared resolved types move to or are exposed by `AssetEditor.ModelLoading.Interface`;
- renderer/scene code remains in `GameWorld.Core`.

## Project structure

```text
Shared/
  ModelLoading/
    AssetEditor.ModelLoading.Interface/
      AssetEditor.ModelLoading.Interface.csproj

      RigidModel/
        IRigidModelLoader.cs
        RigidModelLoadResult.cs

      WsModel/
        IWsModelLoader.cs
        WsModelLoadResult.cs

      VariantMesh/
        IVariantMeshLoader.cs
        VariantMeshLoadResult.cs

      Resolution/
        IModelAssetResolver.cs
        ResolvedModelAsset.cs
        ModelLoadingDiagnostics.cs

    AssetEditor.ModelLoading/
      AssetEditor.ModelLoading.csproj

      RigidModel/
        RigidModel files and all existing subfolders

      WsModel/
        WsModel files and XML parsers

      VariantMesh/
        VMD loader and composition implementation

      Resolution/
        ModelAssetResolver.cs

      PackFiles/
        Existing pack lookup compatibility adapters

      DI/
        ModelLoadingRegistration.cs

  ModelLoading.Tests/
    AssetEditor.ModelLoading.Interface.Tests/
    AssetEditor.ModelLoading.Tests/
```

The implementation project can initially be a near-move of existing code:

```text
Shared/GameFiles/RigidModel    -> AssetEditor.ModelLoading/RigidModel
Shared/GameFiles/WsModel       -> AssetEditor.ModelLoading/WsModel
Shared/GameFiles/Vmd           -> AssetEditor.ModelLoading/VariantMesh
```

The interface project should contain no binary parser implementation, no XML parser implementation, no MonoGame scene node, no `Texture2D`, and no `IPackFileService` dependency if at all possible.

## C4 context

```mermaid
C4Context
    title Simplified model-loading two-library proposal

    Person(user, "Editor/plugin consumer", "Loads, previews or exports models")
    System(app, "AssetEditor", "Coordinates model loading and rendering")
    System_Ext(packs, "Pack files and system folders", "Store RMV2, WsModel, VMD and texture resources")
    System_Ext(renderer, "GameWorld renderer", "Creates mesh nodes and GPU resources")

    Rel(user, app, "Open or resolve model resource")
    Rel(app, packs, "Locate/read model resources")
    Rel(app, renderer, "Create scene/material resources")
```

## C4 containers

```mermaid
C4Container
    title Simplified model-loading containers

    Person(user, "Consumer")

    Container_Boundary(app, "AssetEditor") {
        Container(editors, "Editors/exporters", "WPF/C#", "Existing model consumers")
        Container(interface, "AssetEditor.ModelLoading.Interface", "C# public contract assembly", "Interfaces and compatibility DTOs")
        Container(implementation, "AssetEditor.ModelLoading", "C# implementation assembly", "Existing RMV2/WsModel/VMD implementation")
        Container(gameWorld, "GameWorld.Core", "C#", "Existing scene, material and texture adapters")
        Container(sharedCore, "Shared.Core", "C#", "PackFile and resource infrastructure")
    }

    Container_Ext(packs, "Pack files", "PFH/data", "Model resources")
    Container_Ext(gpu, "GPU", "MonoGame/D3D", "Textures and mesh buffers")

    Rel(user, editors, "Open/export")
    Rel(editors, interface, "Call public loading/resolution contracts")
    Rel(editors, gameWorld, "Adapt resolved resources to scene nodes")
    Rel(gameWorld, interface, "Consume resolved model data")
    Rel(gameWorld, implementation, "Resolve implementation during migration")
    Rel(implementation, interface, "Implement contracts")
    Rel(implementation, sharedCore, "Locate/read pack resources")
    Rel(implementation, packs, "Read resources")
    Rel(gameWorld, gpu, "Upload/render")
```

## C4 components — interface assembly

```mermaid
C4Component
    title Public interface assembly

    Container_Boundary(interface, "AssetEditor.ModelLoading.Interface") {
        Component(rmv, "IRigidModelLoader", "C#", "RMV2 load/save/result contract")
        Component(ws, "IWsModelLoader", "C#", "WsModel and material parser contract")
        Component(vmd, "IVariantMeshLoader", "C#", "VMD parser/composition contract")
        Component(resolver, "IModelAssetResolver", "C#", "Resolve an RMV2/WsModel/VMD resource")
        Component(result, "Resolved model DTOs", "C#", "ResolvedAsset, Lod/part/material diagnostics")
    }

    Rel(rmv, result, "Produces resolved geometry")
    Rel(ws, result, "Produces assembly/material data")
    Rel(vmd, result, "Produces composition")
    Rel(resolver, result, "Returns resolution result")
```

## C4 components — implementation assembly

```mermaid
C4Component
    title Implementation assembly

    Container_Boundary(implementation, "AssetEditor.ModelLoading") {
        Component(packProvider, "Pack/resource adapter", "C#", "Adapts IPackFileService")
        Component(rmv, "RMV2 implementation", "C#", "Existing RmvFile/ModelFactory/vertex code")
        Component(ws, "WsModel implementation", "C#", "Existing XML parsers")
        Component(vmd, "VMD implementation", "C#", "Existing loader/composition resolver")
        Component(resolver, "ModelAssetResolver", "C#", "Same resolver behavior behind interface")
        Component(di, "Registration", "C#", "Registers public interface implementations")
    }

    Container_Boundary(core, "Shared Core") {
        Component(pfs, "IPackFileService", "C#", "Pack/resource lookup")
    }

    Rel(packProvider, pfs, "Use")
    Rel(rmv, packProvider, "Resolve companion resources")
    Rel(ws, packProvider, "Resolve geometry/material paths")
    Rel(vmd, packProvider, "Resolve nested candidates")
    Rel(resolver, rmv, "Load")
    Rel(resolver, ws, "Load")
    Rel(resolver, vmd, "Resolve")
```

## Sequence — direct RMV2 load

```mermaid
sequenceDiagram
    participant Editor
    participant API as IModelAssetResolver
    participant Impl as AssetEditor.ModelLoading
    participant Rmv as Existing RMV2 implementation

    Editor->>API: Resolve(resourcePath)
    API->>Impl: Dispatch
    Impl->>Impl: Locate resource through Shared.Core pack infrastructure
    Impl->>Rmv: Load(bytes)
    Rmv-->>Impl: RmvFile
    Impl-->>API: ResolvedModelAsset compatibility result
    API-->>Editor: Result
```

## Sequence — WsModel or VMD load

```mermaid
sequenceDiagram
    participant Editor
    participant API as IModelAssetResolver
    participant Impl as ModelLoading implementation

    Editor->>API: Resolve(resourcePath)
    API->>Impl: Dispatch
    Impl->>Impl: Locate XML and geometry through Shared.Core
    Impl->>Impl: Parse existing WsModel/VMD implementation
    Impl->>Impl: Resolve existing RMV2 file
    Impl-->>API: ResolvedModelAsset or composition
    API-->>Editor: Result
```

## Public interface proposal

The public API is limited to format loaders and one asset resolver. Resource lookup remains inside the implementation.

```csharp
public interface IRigidModelLoader
{
    RmvLoadResult Load(string resourcePath);
}

public interface IWsModelLoader
{
    WsModelLoadResult Load(string resourcePath);
}

public interface IVariantMeshLoader
{
    VariantMeshLoadResult Load(string resourcePath);
}

public interface IModelAssetResolver
{
    ResolvedModelAsset Resolve(string resourcePath);
}
```

## Resource lookup boundary

The implementation library keeps direct integration with `Shared.Core.PackFiles`. Resource lookup, sibling `.wsmodel` discovery, VMD candidate lookup, container identity, and texture lookup remain implementation concerns rather than public contracts.

The public operation boundary is:

- `IRigidModelLoader` for RMV2 loading;
- `IWsModelLoader` for `.wsmodel` and `.material` parsing;
- `IVariantMeshLoader` for VMD parsing and composition;
- `IModelAssetResolver` for resolving a complete RMV2/WsModel/VMD asset.

Callers pass resource paths directly. They do not coordinate pack lookup or construct resource identities themselves. The resolver is useful because consumers should not coordinate sibling WsModel lookup, geometry lookup, Lod/part material mappings, VMD recursion, fallback behavior, and typed diagnostics themselves.

## Recommended implementation library behavior

The implementation library should:

1. Host the existing parser code unchanged first.
2. Depend on `Shared.Core.PackFiles` directly for pack lookup and file reads.
3. Register implementations of `IRigidModelLoader`, `IWsModelLoader`, `IVariantMeshLoader`, and `IModelAssetResolver` through dependency injection.
4. Add typed diagnostic adapters while preserving existing string warnings.
5. Add byte/text overloads for test and plugin use.
6. Keep save/reload behavior exactly as-is during extraction.
7. Add compatibility type forwarding or namespace shims if necessary.

## Namespace strategy

Minimize namespace changes.

Keep implementation namespaces such as:

```text
Shared.GameFormats.RigidModel
Shared.GameFormats.WsModel
Shared.GameFormats.Vmd
```

The public interface assembly can reference or expose compatibility records under:

```text
AssetEditor.ModelLoading
```

For the smallest migration, public result types can retain existing format namespaces and expose only the services in `AssetEditor.ModelLoading.Interface`.

## Benefits

- Very little parser or type rewrite.
- Existing `RmvFile`, WsModel, and VMD code can move with few namespace/type changes.
- Editors and plugins get a small public interface instead of direct parser class dependencies.
- `Shared.GameFormats` becomes a compatibility implementation path rather than the public API boundary.
- Tests can target the implementation library directly and use the interface assembly as a consumer contract.
- DI can register and replace the implementation later.
- Byte/text overloads make extraction tests independent of pack infrastructure.

## Costs

- The interface assembly is not fully format-neutral; it may expose `RmvFile`, `WsModelFile`, and `VariantMesh` for compatibility.
- Internal parser churn can remain high if namespace and project references are moved incorrectly.
- `GameWorld.Core` still needs adapters for MonoGame scene nodes and capability materials.
- Compatibility namespaces can temporarily duplicate implementation types unless project refs are migrated carefully.

## Migration recommendation

### Phase 1 — create public interface assembly

- Create `AssetEditor.ModelLoading.Interface`.
- Move or expose only service contracts and resolved result types.
- Do not move parser code yet.

### Phase 2 — move implementation with namespaces intact

- Move RMV2, WsModel, and VMD source folders into `AssetEditor.ModelLoading`.
- Keep existing namespaces and types.
- Keep implementation-level `IPackFileService`/PackFile adaptation internal.

### Phase 3 — register public resolver and loaders

- Register `IRigidModelLoader`, `IWsModelLoader`, `IVariantMeshLoader`, and `IModelAssetResolver`.
- Update composition root and test setup.

### Phase 4 — migrate consumers

- Start with Kitbash and GLTF.
- Then VMD, BMD, VFX, and animation consumers.
- Keep compatibility constructors and namespace aliases.

### Phase 5 — remove compatibility only after inventory

- Search every project for direct `Shared.GameFormats.RigidModel`, `WsModel`, and `Vmd` usage.
- Replace direct usage with interface contracts.
- Remove compatibility namespaces only after plugins/tests are migrated.

## Final recommendation

Use one public interface assembly plus one implementation assembly, but do not introduce a large format-neutral DTO rewrite.

The best minimal split is:

- Interface assembly: `IRigidModelLoader`, `IWsModelLoader`, `IVariantMeshLoader`, `IModelAssetResolver`, and compatibility result types.
- Implementation assembly: existing RMV2/WsModel/VMD code, moved mostly intact, with internal pack/resource lookup.
- GameWorld: existing scene/material adapters only.

This preserves most parser code and public format behavior while adding a clean external API boundary.
