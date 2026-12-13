# C4 proposal: separating model loading into two libraries

## Purpose

This document proposes moving the RMV2, `.wsmodel`, and `.variantmeshdefinition` loading/resolution stack out of `Shared.GameFormats` and `GameWorld.Core` into two libraries:

- a public **interface/abstraction** library;
- an internal **implementation** library.

The goal is to create a format-and-resolution boundary that can be used by editors, exporters, plugins, tests, and future tools without exposing binary parser internals or renderer types.

This is a design proposal only. It does not implement project extraction or namespace moves.

## Decision summary

Recommended project names:

```text
AssetEditor.ModelLoading.Abstractions
AssetEditor.ModelLoading
```

Alternative repository-style names:

```text
Shared.ModelLoading.Abstractions
Shared.ModelLoading
```

The first pair is clearer for plugin/API consumers. The second is more consistent with the existing `Shared.*` naming. This document uses `AssetEditor.ModelLoading.Abstractions` and `AssetEditor.ModelLoading` below.

Recommended dependency direction:

```mermaid
flowchart TB
    UI[Editors, plugins, exporters and tests]
    ABB[AssetEditor.ModelLoading.Abstractions]
    IMPL[AssetEditor.ModelLoading]
    CORE[Shared.Core Pack Files and settings]
    GW[GameWorld scene and GPU rendering]
    GAME[Shared/format compatibility assemblies]

    UI --> ABB
    UI --> GW
    GW --> ABB
    GW --> IMPL
    IMPL --> ABB
    IMPL --> CORE
    IMPL -. compatibility migration only .-> GAME
```

The implementation library does not depend on scene-node or GPU projects. `GameWorld.Core` adapts public resolved model DTOs into RMV2 mesh nodes, capability materials, and GPU textures.

## C4 context

```mermaid
C4Context
    title Model loading two-library proposal

    Person(user, "Editor or plugin user", "Opens, previews, edits or exports models")
    System(app, "AssetEditor", "Resolves models and renders them")
    System_Ext(packs, "Pack files", "RMV2, WsModel, VMD, material and texture resources")
    System_Ext(gameFiles, "System folders", "Direct model resources")
    System_Ext(renderer, "MonoGame/WPF renderer", "Mesh nodes, textures and capability shaders")

    Rel(user, app, "Provides a model file or resource identity")
    Rel(app, packs, "Locates geometry and companion resources")
    Rel(app, gameFiles, "Locates direct resource files")
    Rel(app, renderer, "Creates scene and GPU objects")
```

## C4 containers

```mermaid
C4Container
    title Model-loading two-library container proposal

    Person(user, "Editor/plugin consumer")

    Container_Boundary(assetEditor, "AssetEditor") {
        Container(editors, "Editors and exporters", "WPF/C#", "Kitbash, GLTF, BMD, VFX and animation consumers")
        Container(gameWorld, "GameWorld renderer adapters", "C#", "Scene nodes, capability materials and GPU resources")
        Container(abstractions, "AssetEditor.ModelLoading.Abstractions", "C# interface assembly", "Public contracts and format-neutral resolved DTOs")
        Container(implementation, "AssetEditor.ModelLoading", "C# implementation assembly", "RMV2, WsModel, VMD and resolution implementation")
        Container(core, "Shared Core", "C#", "PackFile, resource provider and settings abstractions")
    }

    Container_Ext(packs, "CA packs", "PFH", "Binary and XML model resources")
    Container_Ext(gpu, "GPU", "D3D/MonoGame", "Texture2D and mesh buffers")

    Rel(user, editors, "Open/export model")
    Rel(editors, abstractions, "Use public resolution/contracts")
    Rel(editors, gameWorld, "Create scene/render objects")
    Rel(gameWorld, abstractions, "Consume resolved model DTOs")
    Rel(gameWorld, implementation, "Use implementation facade during migration")
    Rel(implementation, abstractions, "Implement public interfaces")
    Rel(implementation, core, "Read PackFiles/resources")
    Rel(implementation, packs, "Read/decrypt/decompress resources")
    Rel(gameWorld, gpu, "Upload meshes/textures")
```

## C4 components in the abstractions library

```mermaid
C4Component
    title Public abstraction library components

    Container_Boundary(abstractions, "AssetEditor.ModelLoading.Abstractions") {
        Component(identity, "Asset identity and resource contracts", "C#", "ModelResourceIdentity, resource locator/read provider")
        Component(resolver, "Model resolution contracts", "C#", "IModelAssetResolver and IModelAssetPipeline")
        Component(rmv, "Rigid-model contracts", "C#", "RigidModelDescriptor, Lod/Mesh/Vertex/Material descriptors")
        Component(ws, "WsModel contracts", "C#", "WsModelDescriptor and material mapping DTOs")
        Component(vmd, "VariantMesh contracts", "C#", "Immutable composition, slots and candidate outcomes")
        Component(material, "Effective-material contracts", "C#", "EffectiveModelMaterial and shader policy")
        Component(texture, "Texture contracts", "C#", "Texture identity, source and resolution result")
        Component(diagnostic, "Typed diagnostics", "C#", "Resolution state, category, code and severity")
    }

    Rel(resolver, identity, "Accept resource identities")
    Rel(resolver, rmv, "Return resolved RMV2 descriptors")
    Rel(resolver, ws, "Return effective WsModel mappings")
    Rel(resolver, vmd, "Return resolved VMD composition")
    Rel(resolver, material, "Return effective Lod/part materials")
    Rel(resolver, diagnostic, "Return typed outcome")
    Rel(material, texture, "Reference resolved texture outcomes")
```

## C4 components in the implementation library

```mermaid
C4Component
    title Internal implementation library components

    Container_Boundary(implementation, "AssetEditor.ModelLoading") {
        Component(resource, "Pack/resource adapter", "C#", "Adapts Shared.Core PackFile services")
        Component(rmvParser, "RMV2 binary parser", "C#", "Header, Lod, mesh, material and vertex layouts")
        Component(wsParser, "WsModel XML parser", "C#", "Geometry and .material mappings")
        Component(vmdParser, "VMD XML parser", "C#", "Nested definitions and slot candidates")
        Component(resolver, "Asset resolution pipeline", "C#", "Classify, geometry, Lod/part materials")
        Component(vmdResolver, "VMD composition resolver", "C#", "Cycle-safe deterministic composition")
        Component(materialResolver, "Effective material resolver", "C#", "RMV/Ws/.material texture and shader interpretation")
        Component(textureResolver, "Texture path resolver", "C#", "Fallback and typed texture outcomes")
        Component(diagnostic, "Diagnostic adapter", "C#", "Typed diagnostics and compatibility messages")
    }

    Container_Boundary(core, "Shared Core") {
        Component(pfs, "IPackFileService", "C#", "Pack lookup and container identity")
    }

    Rel(resource, pfs, "Read and locate resources")
    Rel(rmvParser, resource, "Read bytes")
    Rel(wsParser, resource, "Read XML")
    Rel(vmdParser, resource, "Read XML")
    Rel(resolver, rmvParser, "Parse geometry")
    Rel(resolver, wsParser, "Parse assembly/material XML")
    Rel(resolver, vmdResolver, "Resolve composition candidates")
    Rel(resolver, materialResolver, "Resolve effective Lod/part materials")
    Rel(materialResolver, textureResolver, "Resolve texture paths")
    Rel(resolver, diagnostic, "Expose typed diagnostics")
```

## C4 code view — public abstractions

```mermaid
C4Component
    title Public abstraction package code view

    Container_Boundary(contracts, "AssetEditor.ModelLoading.Abstractions") {
        Component(resourceIdentity, "ModelResourceIdentity", "record", "Container-independent resource identity")
        Component(resourceProvider, "IModelResourceProvider", "interface", "Read text/binary resources")
        Component(assetResolver, "IModelAssetResolver", "interface", "Resolve one RMV2/WsModel/VMD asset")
        Component(vmdResolver, "IVariantMeshCompositionResolver", "interface", "Resolve one deterministic VMD composition")
        Component(resolvedAsset, "ResolvedModelAsset", "DTO", "Geometry, Lod/part materials and diagnostics")
        Component(resolvedVmd, "ResolvedVariantMeshComposition", "DTO", "Root, slots and candidate outcomes")
        Component(geometry, "RigidModelDocument", "DTO", "Version-neutral mesh/material model")
        Component(texture, "ITexturePathResolver", "interface", "Ordered texture resolution")
    }

    Rel(resourceProvider, resourceIdentity, "Read")
    Rel(assetResolver, resourceIdentity, "Input")
    Rel(assetResolver, resolvedAsset, "Output")
    Rel(vmdResolver, resolvedVmd, "Output")
    Rel(resolvedAsset, geometry, "Contains")
    Rel(resolvedAsset, texture, "References")
```

## Proposed project structure

```text
Shared/
  ModelLoading/
    AssetEditor.ModelLoading.Abstractions/
      AssetEditor.ModelLoading.Abstractions.csproj

      AssetIdentity/
        ModelResourceIdentity.cs
        IModelResourceProvider.cs
        ModelResourceReadResult.cs

      Resolution/
        ResolutionState.cs
        ResolutionDiagnostics.cs
        IModelAssetResolver.cs
        IModelAssetResolutionPipeline.cs
        IVariantMeshCompositionResolver.cs
        ResolvedModelAsset.cs
        ResolvedGeometryAsset.cs

      RigidModel/
        RigidModelDocument.cs
        RigidModelHeader.cs
        RigidModelLod.cs
        RigidModelMesh.cs
        RigidModelMaterial.cs
        RigidModelVertexFormat.cs
        RigidModelAttachmentPoint.cs
        RigidModelBoundingVolume.cs

      WsModel/
        WsModelDocument.cs
        WsModelMaterialMapping.cs
        WsModelMaterialDocument.cs
        WsModelTexture.cs

      VariantMesh/
        ResolvedVariantMeshComposition.cs
        ResolvedVariantMeshNode.cs
        ResolvedVariantMeshSlot.cs
        VariantMeshCandidateOutcome.cs
        VariantMeshCandidateKind.cs
        VariantMeshCandidateSelectionReason.cs

      Materials/
        EffectiveModelMaterial.cs
        IEffectiveModelMaterialResolver.cs
        ICapabilityShaderSelector.cs

      Textures/
        TextureType.cs
        TextureResourceKey.cs
        TextureResolutionResult.cs
        ITexturePathResolver.cs

    AssetEditor.ModelLoading/
      AssetEditor.ModelLoading.csproj

      Internals/
        Assembly.cs

      RigidModel/
        Binary/
          RmvBinaryReader.cs
          RmvBinaryWriter.cs
        Headers/
        Lod/
        Materials/
        Vertex/
        RmvModelFactory.cs

      WsModel/
        Xml/
          WsModelDocumentParser.cs
          WsModelMaterialParser.cs

      VariantMesh/
        Xml/
          VariantMeshDefinitionParser.cs
        Composition/
          VariantMeshCompositionResolver.cs

      Resolution/
        ModelAssetTypeClassifier.cs
        ModelAssetResolutionPipeline.cs
        ModelGeometryResolutionStage.cs
        LodPartMaterialResolutionStage.cs
        ModelAssetResolver.cs

      Materials/
        EffectiveModelMaterialResolver.cs
        CapabilityShaderSelector.cs
        ModelTexturePathResolver.cs

      PackFiles/
        PackFileModelResourceProvider.cs
        PackFileModelResourceLocator.cs

      DI/
        ModelLoadingServiceRegistration.cs

  ModelLoading.Tests/
    AssetEditor.ModelLoading.Abstractions.Tests/
    AssetEditor.ModelLoading.Tests/
```

Project reference direction:

```text
AssetEditor.ModelLoading
  -> AssetEditor.ModelLoading.Abstractions
  -> Shared.Core
  -> Shared.ByteParsing
  -> Microsoft.Xna.Framework for format-neutral vector compatibility or adapters

AssetEditor.ModelLoading.Abstractions
  -> no Shared.GameFormats reference
  -> no Shared.Core PackFile reference
  -> no GameWorld/MonoGame/WPF reference

GameWorld.Core
  -> AssetEditor.ModelLoading.Abstractions
  -> AssetEditor.ModelLoading

Editors
  -> AssetEditor.ModelLoading.Abstractions
  -> GameWorld.Core for scene adapters
```

## Public interfaces

The following interfaces should be the public API of `AssetEditor.ModelLoading.Abstractions`.

### Resource access

```csharp
public interface IModelResourceProvider
{
    ModelResourceIdentity Identity { }

    bool ResourceExists(ModelResourceIdentity identity);

    byte[] ReadBytes(ModelResourceIdentity identity);

    string ReadText(ModelResourceIdentity identity);

    ModelResourceReadResult TryReadBytes(ModelResourceIdentity identity);

    ModelResourceReadResult TryReadText(ModelResourceIdentity identity);
}

public interface IModelResourceLocator
{
    ModelResourceIdentity? FindSibling(
        ModelResourceIdentity source,
        string newExtension);

    ModelResourceIdentity? FindRelative(
        ModelResourceIdentity source,
        string relativePath);

    IReadOnlyList<ModelResourceIdentity> FindCandidates(
        ModelResourceIdentity source,
        IReadOnlyList<string> candidates);
}

public sealed record ModelResourceIdentity
(
    string ContainerIdentity,
    string NormalizedPath
);

public sealed record ModelResourceReadResult
(
    bool Found,
    byte[]? Bytes,
    string? Text,
    Exception? Error
);
```

The implementation adapts these interfaces to `IPackFileService`, `IPackFileContainer`, and `PackFile`.

### Asset classification and resolution

```csharp
public enum ModelAssetType
{
    RigidModel,
    WsModel,
    VariantMeshDefinition,
    Unsupported,
}

public interface IModelAssetTypeClassifier
{
    ModelAssetType Classify(ModelResourceIdentity resource);

    ModelAssetType ClassifyExtension(string path);
}

public interface IModelAssetResolver
{
    ResolvedModelAsset Resolve(ModelResourceIdentity resource);

    Task<ResolvedModelAsset> ResolveAsync(
        ModelResourceIdentity resource,
        CancellationToken cancellationToken = default);
}

public interface IVariantMeshCompositionResolver
{
    ResolvedVariantMeshComposition Resolve(
        ModelResourceIdentity resource);

    Task<ResolvedVariantMeshComposition> ResolveAsync(
        ModelResourceIdentity resource,
        CancellationToken cancellationToken = default);
}

public interface IModelAssetResolutionPipeline
{
    ResolvedModelAsset Resolve(ModelResourceIdentity resource);
}
```

### Rigid-model contracts

```csharp
public enum RigidModelVersion
{
    V5,
    V6,
    V7,
    V8,
    V9,
}

public interface IRigidModelDocument
{
    RigidModelHeader Header { get; }

    IReadOnlyList<RigidModelLod> LodHeaders { get; }

    IReadOnlyList<IReadOnlyList<RigidModelMesh>> Meshes { get; }
}

public sealed record RigidModelHeader
(
    RigidModelVersion Version,
    uint LodCount,
    string SkeletonName
);

public sealed record RigidModelLod
(
    uint MeshCount,
    uint TotalVertexByteSize,
    uint TotalIndexByteSize,
    uint FirstMeshOffset,
    float CameraDistance,
    uint LodIndex,
    byte QualityLevel
);

public sealed record RigidModelMesh
(
    RigidModelCommonHeader Header,
    RigidModelMaterialDescriptor Material,
    IReadOnlyList<RigidModelVertex> Vertices,
    IReadOnlyList<ushort> Indices,
    byte[]? RawVertexData,
    byte[] SectionTail,
    bool IndicesFirst,
    RigidModelVertexLayoutKind? Layout
);

public enum RigidModelVertexLayoutKind
{
    Static,
    Weighted2,
    Weighted4,
    Position16,
    Collision,
    CustomTerrain,
    Sway,
    Vegetation,
    BowWave,
    Rome2Tree,
    Other,
}

public sealed record RigidModelVertex
(
    float PositionX,
    float PositionY,
    float PositionZ,
    float PositionW,
    IReadOnlyList<byte> BoneIndices,
    IReadOnlyList<float> BoneWeights,
    float NormalX,
    float NormalY,
    float NormalZ,
    float UvX,
    float UvY,
    float Uv1X,
    float Uv1Y,
    float R,
    float G,
    float B,
    float A,
    IReadOnlyList<float> Extra
);
```

The first public rigid-model API should be a stable descriptor model, not `RmvMesh`, `RmvCommonHeader`, or `ModelFactory` implementation types.

### WsModel contracts

```csharp
public sealed record WsModelDocument
(
    string GeometryResource,
    IReadOnlyList<WsModelMaterialMapping> MaterialMappings
);

public sealed record WsModelMaterialMapping
(
    int LodIndex,
    int PartIndex,
    string MaterialResource
);

public sealed record WsModelMaterialDocument
(
    string Name,
    string ShaderResource,
    IReadOnlyDictionary<string, string> TextureResources,
    IReadOnlyDictionary<string, string[]> TextureLists,
    IReadOnlyList<WsModelParameter> Parameters
);

public interface IWsModelParser
{
    WsModelDocument ParseText(string xml);

    WsModelMaterialDocument ParseMaterialText(string xml);
}
```

### VariantMesh contracts

```csharp
public sealed record ResolvedVariantMeshComposition
(
    ModelResourceIdentity Source,
    ResolvedVariantMeshNode? Root,
    IReadOnlyList<VariantMeshCandidateOutcome> CandidateOutcomes,
    ResolutionDiagnostics Diagnostics
)
{
    public bool HasRenderableContent { get; init; }
}

public sealed record ResolvedVariantMeshNode
(
    string Key,
    ModelResourceIdentity Source,
    string? ModelReference,
    ResolvedModelAsset? ModelAsset,
    IReadOnlyList<ResolvedVariantMeshSlot> Slots,
    IReadOnlyList<VariantMeshCandidateOutcome> CandidateOutcomes
);

public sealed record ResolvedVariantMeshSlot
(
    string Name,
    string AttachmentPoint,
    ResolvedVariantMeshNode? SelectedChild,
    IReadOnlyList<VariantMeshCandidateOutcome> CandidateOutcomes
);

public enum VariantMeshCandidateKind
{
    ModelReference,
    InlineMesh,
    ExternalReference,
}

public enum VariantMeshCandidateSelectionReason
{
    Selected,
    EmptyReference,
    CandidateNotFound,
    UnsupportedExtension,
    VariantMeshParseFailure,
    VariantMeshCycle,
    ModelResolutionFailed,
    NoRenderableContent,
}

public sealed record VariantMeshCandidateOutcome
(
    VariantMeshCandidateKind Kind,
    string Reference,
    VariantMeshCandidateSelectionReason Reason,
    bool Selected,
    string? Message
);
```

### Effective material and texture contracts

```csharp
public enum TextureResolutionStatus
{
    Resolved,
    Missing,
    LoadFailed,
}

public enum TextureResolutionSource
{
    WsModelDeclared,
    MaterialDeclared,
    Rmv2Embedded,
    Wh2ToWh3Fallback,
    CapabilityDefault,
    MissingNoFallback,
}

public sealed record TextureResolutionResult
(
    string TextureType,
    TextureResolutionStatus Status,
    TextureResolutionSource Source,
    string? ResourcePath,
    string? FallbackReason
);

public interface ITexturePathResolver
{
    IReadOnlyDictionary<string, TextureResolutionResult> ResolveTextures
    (
        RigidModelMaterialDescriptor sourceMaterial,
        WsModelMaterialDocument? wsModelMaterial
    );
}

public interface IEffectiveModelMaterialResolver
{
    EffectiveModelMaterial Resolve
    (
        RigidModelMaterialDescriptor sourceMaterial,
        WsModelMaterialDocument? wsModelMaterial,
        string? wsModelMaterialPath
    );
}

public sealed record EffectiveModelMaterial
(
    RigidModelMaterialDescriptor SourceMaterial,
    WsModelMaterialDocument? WsModelMaterial,
    string? WsModelMaterialPath,
    IReadOnlyDictionary<string, TextureResolutionResult> Textures,
    ShaderPolicy ShaderPolicy,
    bool HasExplicitAlpha,
    bool Alpha
);
```

The abstraction API should not expose `Texture2D`, capability classes, or `Microsoft.Xna.Framework` types.

### Diagnostics

```csharp
public enum ResolutionState
{
    Resolved,
    PartiallyResolved,
    Failed,
    Rejected,
}

public enum ResolutionDiagnosticSeverity
{
    Warning,
    Error,
}

public enum ResolutionDiagnosticCategory
{
    Geometry,
    WsModel,
    Material,
    Texture,
    UnsupportedMesh,
    VariantMeshDefinition,
    Candidate,
}

public enum ResolutionDiagnosticCode
{
    GeometryMissing,
    GeometryUnreadable,
    WsModelMissing,
    WsModelUnreadable,
    WsModelMappingMissing,
    WsModelMappingDuplicate,
    MaterialMissing,
    MaterialUnreadable,
    TextureMissing,
    TextureUnreadable,
    UnsupportedRmv2Mesh,
    UnsupportedModelInput,
    VariantMeshDefinitionParseFailure,
    VariantMeshDefinitionCycle,
    VariantMeshCandidateRejected,
}

public sealed record ResolutionDiagnostic
(
    ResolutionDiagnosticCode Code,
    ResolutionDiagnosticSeverity Severity,
    string Message,
    string? ResourcePath,
    int? LodIndex,
    int? PartIndex
);

public sealed class ResolutionDiagnostics : IReadOnlyList<ResolutionDiagnostic>
{
    public bool HasErrors { get; }

    public ResolutionDiagnostic this[int index] { get; }

    public int Count { get; }

    public IEnumerator<ResolutionDiagnostic> GetEnumerator();
}

public sealed record ResolvedModelAsset
(
    ModelResourceIdentity InputResource,
    ModelResourceIdentity GeometryResource,
    IRigidModelDocument Model,
    IReadOnlyList<IReadOnlyList<ResolvedRigidModelPart>> Parts,
    ResolutionState ResolutionState,
    ResolutionDiagnostics Diagnostics
);
```

## Internal implementation API

The implementation assembly can expose a small DI entry point and compatibility façade:

```csharp
public interface IModelLoadingServiceRegistration
{
    IServiceCollection AddAssetEditorModelLoading(
        IServiceCollection services,
        Action<ModelLoadingServiceOptions>? configure = null);
}

public sealed class ModelLoadingServiceOptions
{
    public bool EnableRmvLegacyCompatibility { get; init; } = true;

    public bool EnableWsModelLegacyCompatibility { get; init; } = true;

    public bool EnableVmdLegacyCompatibility { get; init; } = true;
}
```

Internally visible public classes should remain implementation details:

- `RmvBinaryReader`
- `RmvBinaryWriter`
- `RmvModelFactory`
- `WsModelDocumentParser`
- `WsModelMaterialDocumentParser`
- `VariantMeshDefinitionParser`
- `VariantMeshCompositionResolver`
- `ModelAssetResolver`
- `ModelAssetResolutionPipeline`
- `PackFileModelResourceProvider`
- `EffectiveModelMaterialResolver`
- `ModelTexturePathResolver`

The implementation assembly should mark implementation types `internal` where possible and expose only the DI registrar and migration shims.

## Sequence: public resolver use

```mermaid
sequenceDiagram
    participant Consumer as Editor/exporter/plugin
    participant Abstraction as Abstraction interfaces
    participant Impl as Implementation library
    participant Resource as Resource provider
    participant Parser as Format parsers

    Consumer->>Abstraction: IModelAssetResolver.Resolve(identity)
    Abstraction->>Impl: Dispatch implementation
    Impl->>Resource: Read RMV2/WsModel/VMD/material
    Impl->>Parser: Parse format bytes/XML
    Parser-->>Impl: Format-neutral resolved data
    Impl-->>Consumer: ResolvedModelAsset + diagnostics
```

## Migration impact

### Existing consumers

These areas will need migration or adapters:

- `Rmv2ModelNodeLoader`
- `ComplexMeshLoader`
- `KitbashSceneCreator`
- GLTF RMV/VMD/WsModel exporters
- BMD/RMV2 reference loading
- VFX `.wsmodel` loading
- animation/skeleton scene setup
- tests that construct `RmvFile`, `WsModelFile`, or `RmvModel` directly

### Recommended migration pattern

Use an adapter in `GameWorld.Core`:

```csharp
public interface IRigidModelSceneAdapter
{
    Rmv2LodNode CreateLods(ResolvedModelAsset asset);
}
```

This keeps `AssetEditor.ModelLoading.Abstractions` independent of MonoGame scene types while allowing existing scene code to migrate incrementally.

### Compatibility namespace strategy

During migration:

- retain old `Shared.GameFormats.RigidModel.*` classes as wrappers or delegates;
- mark them obsolete only after all repository callers are migrated;
- expose conversion helpers for `RmvFile` ↔ `RigidModelDocument`;
- keep `Diagnostics` compatibility properties alongside typed diagnostics;
- keep existing `PackFile` constructors until resource providers replace direct package coupling.

## Benefits

### Architectural

- Removes parser implementation knowledge from consumers.
- Makes format-neutral resolved models available to exporters and plugins.
- Separates binary format parsing from scene and GPU concerns.
- Enables one resolver implementation for Kitbash, GLTF, BMD, VFX, and future tools.
- Makes RMV2/WsModel/VMD testable without a graphics host.

### Technical

- Gives pack-independent unit tests a stable boundary.
- Supports implementation replacement without rewriting editor code.
- Centralizes typed diagnostics and resource fallback policies.
- Makes future RMV2 version support an implementation concern rather than an editor-wide change.
- Enables independent versioning of the public abstraction and implementation packages.

### Organizational

- Public API changes can be reviewed separately from parser changes.
- Implementation details can be internalized gradually.
- Plugins can be compiled against stable abstraction types.
- Format extraction becomes possible in smaller pull requests.

## Costs and risks

### Migration cost

- Existing public types are used throughout `Shared.GameFormats`, `GameWorld.Core`, editors, tests, and plugins.
- Rigid model types include MonoGame vectors and matrices, so format-neutral DTO conversion is substantial.
- Compatibility shims can preserve old behavior but add maintenance temporarily.

### API risk

- Too many public interfaces create a leaky abstraction.
- Too few public interfaces expose implementation types and defeat the goal.
- Public descriptor types need to be complete enough for export, editing, and future versions.

### Dependency risk

- `Shared.Core.PackFiles` must remain below the implementation project, not in abstractions.
- Shared vector types need careful handling; if `Microsoft.Xna.Framework` remains in abstraction types, the public library is no longer renderer-independent.
- Internal implementation types may need `InternalsVisibleTo` for test assemblies without exposing them as public API.

### Rendering risk

- Separating resolved materials from capability shaders can reduce coupling, but capability initialization still needs renderer knowledge.
- Scene-node conversion should remain in `GameWorld.Core`, not move into the format implementation library.

## Testing strategy

### Abstractions tests

- interface/DTO immutability;
- diagnostic aggregation;
- typed candidate outcomes;
- resource identity and normalized paths;
- result state mapping.

### Implementation tests

- RMV2 versions 5–9 load and round-trip;
- unknown layouts preserve raw vertex data;
- V8/V9 static and weighted layouts;
- ION legacy and standard ANIM interactions;
- WsModel missing/duplicate/incomplete mappings;
- VMD nested/cycle/inline/reference selection;
- texture fallback order;
- pack/container lookup and cache identity.

### Adapter tests

- `RmvFile` compatibility conversion;
- old `WsModelFile` constructors;
- old `VariantMeshCompositionResolver` result shape;
- old `CapabilityMaterialFactory` overloads;
- GLTF/export scene-node conversion;
- Kitbash load/save transaction behavior.

## Recommended first implementation step

Create the abstractions library and resource/diagnostic contracts first. Do not move RMV2 parser code initially.

Then add compatibility adapters in `GameWorld.Core` and migrate VMD composition plus WsModel material resolution onto abstraction types. Extract the RMV2 binary implementation last because it is the highest-coupling and highest-regression-risk component.

## Final recommendation

Proceed with two projects only if the abstractions library remains format-neutral and implementation classes stay out of it.

Recommended public boundary:

- resource identity;
- asset/type classifier;
- model and VMD resolvers;
- resolved geometry/material/composition DTOs;
- typed diagnostics;
- texture resolution contracts.

Keep binary parser types, XML parser classes, pack adapters, MonoGame scenes, shaders, and GPU cache implementation in `AssetEditor.ModelLoading` or `GameWorld.Core`.

The two-library split would reduce cross-editor coupling, improve testability, and make future format versions safer. The main implementation cost is a staged migration of public DTO usage and compatibility shims, not simply moving source folders.
