# Kitbash UV Editor — Implementation Specification

**Status:** Proposed implementation specification  
**Audience:** Coding agent implementing the feature in The Asset Editor repository  
**Primary goal:** Deliver a standalone, modeless UV editing window for the existing Kitbash editor, with reliable bidirectional vertex selection, UV topology editing, texture/channel inspection and integration with Kitbash undo/redo.

---

## 0. Instructions to the coding agent

This document defines the target architecture, required behaviour, implementation sequence, constraints and verification criteria. Follow it as the implementation contract unless inspection of the current source proves that a detail is incompatible with the existing application. When that happens:

1. Do not silently work around the constraint or introduce a second architecture.
2. Record the existing implementation and the incompatibility.
3. Prefer the smallest adaptation that preserves the principles in this document.
4. Add or update tests that demonstrate the actual behaviour.
5. Update this document or the implementation notes if a material design decision changes.

**Do not start by building the UV window.** First inspect the host's mesh representation, vertex layouts, UV storage, texture/material model, selection model, undo/redo implementation and save pipeline. Complete Phase 0 and its verification gate before implementing UV mutation.

The code examples below define intended public shapes. They are specification examples, not a claim that every method name exactly matches an existing host API. Adapt naming to repository conventions while preserving the contracts and semantics.

### 0.1 Confirmed user requirements

- The UV tool is a separate project named `Kitbash.UvEditor`.
- Shared contracts go into a separate project named `KitbasherTool.Interface`.
- The UV editor operates on **one mesh at a time**.
- The UV editor is a free-standing/modeless window so the 3D model remains visible.
- Only one UV editor window/session can be active at a time.
- While it is open, other mesh editing is disabled. Vertex selection on the active mesh remains available in the 3D viewport.
- The 3D viewport must be in vertex-selection mode while the tool is active. No other mesh can be selected.
- UV points can be moved, split and merged independently of 3D geometry.
- UV split/merge must not require a change to the existing mesh vertex format/declaration.
- Selecting a 3D vertex selects all associated UV points; selecting UV points selects all associated 3D vertices.
- The texture dropdown lists applicable textures; the UV channel dropdown lists supported channels.
- RGBA channel controls allow the user to inspect selected texture channels. Display changes must not modify the source texture.
- UV edits participate in the existing Kitbash undo/redo and save mechanisms.
- The coding goal is ease of use; keep the initial tool focused and avoid turning it into a general-purpose modelling application.

### 0.2 Naming

Use the user's requested project names:

- `KitbasherTool.Interface`
- `Kitbash.UvEditor`

The existing host project is the current Kitbash editor project in the repository. Inspect its exact folder, assembly and namespace names; do not rename it as part of this work.

The current repository's plugin documentation describes built-in editor projects under `Editors/` and the Kitbash plugin as an existing editor. These new projects are components of that Kitbash implementation, not automatically new top-level AssetEditor plugins. Do not create another `IPlugin`/plugin registration unless the existing repository architecture requires it for a specific, demonstrated reason.

---

## 1. Architecture overview

### 1.1 Project responsibilities

| Project | Owns | Must not own |
|---|---|---|
| Existing Kitbash host project | Mesh storage, vertex/index arrays, format adapters, UV topology authority, actual mutation, selection integration, editing lock, history, save integration, session implementation and window launch | UV canvas rendering and UV-specific view state |
| `KitbasherTool.Interface` | Public contracts, identifiers, immutable data-transfer models, transaction lifecycle contracts and events | Concrete mesh types, concrete history commands, WPF, MonoGame, texture decoder implementations |
| `Kitbash.UvEditor` | WPF window, view models, UV canvas, texture display, RGBA visualisation, UV selection UI, UV operation coordination and UV-specific transaction wrapper | Direct access to Kitbash concrete classes or direct mutation of host vertex/index arrays |

### 1.2 Dependency direction

The intended project references are:

```text
Existing Kitbash host
    ├── references KitbasherTool.Interface
    └── references Kitbash.UvEditor
             └── references KitbasherTool.Interface

KitbasherTool.Interface
    └── references neither Kitbash nor Kitbash.UvEditor
```

The host references the UV project so that it can construct/show the window and pass it an already-created session. The UV project references only the interface project. The interface project is independent of both.

There must be no circular project references.

Suggested project configuration (adapt to repository-wide props and the exact host target):

- `KitbasherTool.Interface`: platform-neutral class library, preferably `net10.0`; no WPF/MonoGame packages.
- `Kitbash.UvEditor`: WPF class library targeting the host-compatible Windows framework (likely `net10.0-windows`, `UseWPF=true`); reference `KitbasherTool.Interface` only.
- Existing Kitbash host: reference both new projects.
- Do not assign a separate AssetEditor `PluginId`, plugin manifest or plugin registration to `Kitbash.UvEditor` unless source inspection demonstrates that it must be independently loaded as a plugin. It is initially a subtool component owned by Kitbash.
- Follow the existing repository's actual assembly naming and build-property conventions rather than overriding global settings locally.

There must be no circular project references.

### 1.3 Runtime relationship

```mermaid
flowchart TD
    User[User opens UV Editor]
    Host[Kitbash host]
    Coordinator[KitbasherSubToolCoordinator]
    SessionImpl[KitbashUvEditSession implementation]
    Lock[Exclusive mesh-editing lease]
    Window[Kitbash.UvEditor window]
    Interface[KitbasherTool.Interface contracts]
    Mesh[Host mesh / UV topology]
    History[Existing Kitbash undo-redo]
    Viewport[Existing 3D viewport]

    User --> Host
    Host --> Coordinator
    Coordinator --> Lock
    Coordinator --> SessionImpl
    SessionImpl -. implements .-> Interface
    Coordinator -->|passes interface instance| Window
    Window -->|contract calls| Interface
    SessionImpl --> Mesh
    SessionImpl --> History
    SessionImpl --> Viewport
```

### 1.4 Authority rule

**Kitbash remains the sole authority and owner of the actual mesh.**

`Kitbash.UvEditor` works with session-scoped snapshots and requests edits through `IKitbashUvEditSession`. It must never obtain a `MeshObject`, concrete vertex buffer, concrete index buffer or mutable reference to host-owned arrays.

The host validates and applies every mesh mutation, records it through the existing undo/redo implementation, updates render buffers and marks the mesh dirty.

---

## 2. Mandatory repository investigation — Phase 0

Before adding projects or changing data structures, inspect the current source. The coding agent must produce a short investigation note (for example `docs/KitbashUvEditor/RepositoryFindings.md`) containing file paths, relevant types and findings.

### 2.1 Inspect the existing project and build conventions

Find and record:

- Exact Kitbash host project path, assembly name, root namespace and target framework.
- How the existing solution groups Kitbash projects.
- How project references and `Directory.Build.props` are used.
- Whether the repository uses nullable reference types, implicit usings, analyzers and a specific C# language version.
- How WPF windows are created, owned, themed, localized and closed in Kitbash.
- Existing tests and fixture conventions.

**Verification:** the agent can explain where the two new projects belong and can build the untouched Kitbash project before making changes.

### 2.2 Inspect the actual mesh representation

Trace the full mesh lifecycle from import/load through in-memory editing, rendering and save.

Record:

- Concrete mesh class(es).
- Vertex array/list type and exact vertex declarations/strides.
- Index array/list type and index width (`byte`, `ushort`, `uint`, or other).
- Whether triangles are indexed and whether faces are always triangles.
- How physical vertex attributes are accessed and updated.
- Which UV attributes are present in each supported vertex layout.
- Whether tangents, colours, bone weights, bone indices or custom attributes exist.
- How GPU buffers are rebuilt or updated.
- How a mesh is marked dirty and saved.

Do not infer multi-channel UV support from the glTF import/export path alone. Inspect the direct game-format load/save path and every supported vertex layout.

**Hard constraint:** do not change the existing vertex format, vertex struct layout, declaration or stride to implement UV editing. If the current in-memory representation cannot expose a UV channel without changing its layout, stop and report the issue before coding around it.

### 2.3 UV-channel feasibility matrix

Create a table for every supported vertex layout:

| Vertex layout / source format | UV0 readable | UV1 readable | Other channels | UV channel mutable | Save round-trip | Notes |
|---|---:|---:|---:|---:|---:|---|
| Fill from source inspection | | | | | | |

For each supported layout, prove whether the channel data is:

1. present in the source format;
2. represented in memory;
3. consumed by the renderer/material;
4. editable without changing the declaration;
5. written back by the save pipeline.

A channel may be displayed in the UI only if the host can correctly read, edit and save it. Do not display unsupported channels as editable.

### 2.4 Index-width and capacity investigation

Determine the actual index type and its maximum addressable index. Do not assume a `ushort[]` until verified.

If the host uses 16-bit indices, the maximum index value is 65,535 and the largest addressable vertex count is 65,536. Splitting must be rejected before it would exceed the limit. If the host uses another representation, implement the corresponding capacity rule.

**Verification:** add a unit test for the actual index type's maximum boundary before implementing split.

### 2.5 Inspect current 3D selection

Record:

- How vertex mode is represented.
- Whether selection identifies physical vertex indices, mesh references or another selection object.
- How selectable meshes are enumerated.
- How selection changes are published.
- How selection can be replaced without invoking geometry mutation.
- How selection mode is changed and restored.
- Whether viewport interaction providers can be used to support 3D selection during the lock.

The UV feature must preserve the existing viewport selection workflow. Do not create a parallel 3D selection system.

### 2.6 Inspect editing commands and history

Identify:

- The existing history manager and command/transaction abstractions.
- Existing preview transaction patterns.
- How commands capture before/after state.
- How cancellation restores a preview.
- How undo/redo refreshes rendering and dirty state.
- How keyboard shortcuts/menu commands route to the existing history.

Use the existing history mechanism. Do not add a second UV-only undo stack.

### 2.7 Inspect material and texture data

Record:

- Material slots and per-face material assignments.
- Texture slot identity and names.
- Texture path/reference model.
- Whether a texture slot declares which UV channel it uses.
- Whether material UV offset/scale/rotation transforms are supported.
- How texture assets are decoded and previewed in the existing application.
- Whether alpha is available and how channel formats are represented.

Do not assume every texture uses UV0 or that a filename uniquely identifies a binding.

### 2.8 Phase 0 exit gate

Do not proceed to UV topology implementation until all of the following are true:

- The host's vertex layouts and UV channel support are documented.
- There is a proven way to update the active UV channel without changing vertex layout/declaration/stride.
- There is a proven save/reopen path for supported UV edits.
- The index capacity rule is known and tested.
- The existing selection and history APIs are understood.
- An explicit strategy exists for logical vertex identity during a session and its behaviour after save/reopen is documented.

If any item cannot be proven, report the blocker and the smallest viable alternative. Do not pretend the feature is fully supported.

---

## 3. Core data model and UV topology

### 3.1 Four different concepts

The implementation must distinguish these concepts:

1. **Physical mesh vertex:** one element in the host's actual vertex array. Kitbash owns its index and all vertex attributes.
2. **Logical 3D vertex:** the identity used to relate physical vertex records that represent the same selected 3D vertex for UV purposes. A UV split may create another physical record while retaining the same logical identity.
3. **UV vertex:** one independently editable point in a particular UV channel.
4. **Face corner:** the use of a mesh vertex by a particular face/triangle. UV topology is attached to face corners, not inferred solely from equal coordinates.

A single logical 3D vertex can map to multiple UV vertices at a seam. A merged UV vertex can map to multiple logical 3D vertices. These are many-to-many relationships.

### 3.2 Topology is per channel

The UV topology is channel-specific. UV0 and UV1 must be independently editable. An operation on UV0 must not modify UV1 or any other channel.

The host's physical vertex record may contain several UV attributes. When duplicating a record to split one channel:

- copy the complete original physical vertex record;
- preserve position, normal, tangent, colour, weights, indices and every other attribute;
- change only the active UV-channel field;
- redirect only the requested face-corner index references;
- do not change the vertex declaration or stride.

Where different supported vertex layouts store channels differently, use host-side layout-specific accessors/adapters. Do not leak those types into the Interface project.

### 3.3 UV split semantics

A split creates an independent UV point for a specified subset of face corners. It does not split, move or duplicate 3D geometry in the user's conceptual model.

The host may need to duplicate a complete physical vertex record and redirect triangle indices to represent this split in the existing indexed mesh format. The duplicated record preserves the same logical 3D vertex identity for the active session.

The request must explicitly identify the corners to detach. Never infer the detached side from coordinate equality alone.

### 3.4 UV merge semantics

A merge combines multiple UV vertices into one independently editable UV point. It must not merge physical mesh vertices or move 3D geometry.

Default merge position: arithmetic average of the selected UV coordinates. Also support an optional merge-at-active-vertex mode if straightforward.

After merging, the new UV vertex must reference all affected face corners and the union of associated logical 3D vertex identities.

Reject invalid merges (fewer than two distinct valid UV vertices, cross-channel inputs, missing IDs, or incompatible topology) without partially modifying the mesh.

### 3.5 Logical identity and save/reopen

Logical vertex identity is required for predictable selection synchronisation. A runtime ID can be generated per session and retained through split operations.

However, a runtime ID does not automatically persist through serialization. The agent must investigate and document one of these strategies:

- The existing mesh/save model preserves enough provenance to reconstruct split groups exactly.
- The host stores compatible sidecar/editor metadata without changing the game's vertex format.
- The host has another deterministic provenance mechanism that is tested against ambiguous meshes.

Do not use position-only proximity matching. It can incorrectly join disconnected or intentionally coincident vertices. If reconstruction is ambiguous, prefer preserving distinct logical identities rather than accidentally grouping unrelated geometry.

Save/reopen verification must explicitly test selection mapping after UV splitting. If exact reconstruction cannot be supported, document the limitation and do not claim that cross-reopen logical selection is guaranteed.

---

## 4. Public API in `KitbasherTool.Interface`

### 4.1 General rules

- Target the same .NET major version as the current host. Prefer a platform-neutral `net10.0` class library if all public types can remain platform-neutral; verify the actual repository target before setting it.
- No WPF reference.
- No MonoGame/XNA reference.
- No reference to the Kitbash implementation or `Kitbash.UvEditor`.
- Use `System.Numerics.Vector2` in public UV contracts, not `Microsoft.Xna.Framework.Vector2`.
- Use nullable reference types consistently with the repository.
- Keep public DTOs immutable. Use `readonly record struct` for small identifiers and immutable record/class DTOs for snapshots.
- Do not expose concrete host vertex/index arrays, `MeshObject`, history command implementations, WPF image types or GPU texture objects.
- Prefer the smallest API that satisfies this UV editor. Do not add general mesh-editing operations without a second demonstrated consumer.

### 4.2 `Identifiers/Identifiers.cs`

This file contains only strongly typed identifiers. It must not contain DTOs, event args, enums or behaviour.

Proposed initial contents:

```csharp
namespace KitbasherTool.Interface.Identifiers;

public readonly record struct MeshId(Guid Value);
public readonly record struct LogicalVertexId(int Value);
public readonly record struct UvVertexId(int Value);
public readonly record struct UvCornerId(int Value);
public readonly record struct FaceId(int Value);
public readonly record struct UvChannelId(int Value);
public readonly record struct MaterialId(int Value);
public readonly record struct TextureBindingId(int Value);
public readonly record struct KitbasherSubToolId(string Value);
```

Rules:

- `MeshId` identifies a mesh instance within the active host scene/session. It is not automatically a persistent game-file ID.
- `LogicalVertexId` identifies a logical 3D vertex for selection mapping. It survives UV splits during the session; persistence/reconstruction is a separate, verified concern.
- `UvVertexId` identifies an independently editable UV point in the current session/channel topology.
- `UvCornerId` identifies a specific triangle corner, independently of the physical index-buffer location.
- `FaceId` identifies a face/triangle in the current mesh snapshot.
- `UvChannelId` identifies a channel reported by the host. Do not assume all integer values are supported.
- `MaterialId` identifies a material in the active mesh/session.
- `TextureBindingId` identifies a texture bound to a particular material slot, not just an image filename.
- `KitbasherSubToolId` identifies a registered subtool.

Use session-scoped integer IDs for high-volume topology entities unless repository conventions require another representation. Avoid a `Guid` allocation per UV vertex/corner in large meshes. IDs must not be reused within the lifetime of a snapshot/session in a way that makes stale references point to a different entity.

Do not put `MeshVertexId` in the public API unless investigation proves a second project needs physical indices. Physical vertex array indices should remain host-internal.

### 4.3 Generic subtool lifecycle

`IKitbasherSubTool` is a small lifecycle contract shared by tools hosted inside Kitbash. It is not a window interface and does not create a generic tool framework by itself.

```csharp
using KitbasherTool.Interface.Identifiers;

namespace KitbasherTool.Interface.SubTools;

public interface IKitbasherSubTool : IDisposable
{
    KitbasherSubToolId Id { get; }
    bool IsActive { get; }

    event EventHandler<SubToolClosedEventArgs>? Closed;
}

public enum SubToolCloseReason
{
    UserClosed,
    HostClosed,
    TargetRemoved,
    SessionInvalidated,
    Error
}

public sealed class SubToolClosedEventArgs : EventArgs
{
    public SubToolClosedEventArgs(SubToolCloseReason reason) => Reason = reason;
    public SubToolCloseReason Reason { get; }
}
```

`SubToolClosedEventArgs` carries a reason such as user close, host close, target mesh removed, session invalidated or fatal error. Keep it immutable. Use a normal class deriving from `EventArgs`; C# record classes cannot inherit from the non-record `EventArgs` base class.

The interface deliberately does not prescribe editing permissions. The host coordinator owns the policy and lock. Different future subtools may have different read/write requirements.

Do not create a generic `IKitbasherSubToolFactory` or registration system in this phase unless the actual host architecture requires it. Keep the coordinator concrete/internal until a second real subtool proves a generic factory is useful.

### 4.4 Transaction contracts

The Interface project should define the generic lifecycle and mesh-target contract. The UV-specific transaction coordinator belongs in `Kitbash.UvEditor`.

```csharp
namespace KitbasherTool.Interface.Editing;

public enum TransactionStatus
{
    Active,
    Committed,
    Cancelled
}

public interface IStateTransaction : IDisposable
{
    TransactionStatus Status { get; }
    void Commit();
    void Cancel();
}

public interface IMeshTransaction : IStateTransaction
{
    MeshReference TargetMesh { get; }
}
```

`MeshReference` is defined in the model namespace below.

Contract rules:

- `Commit()` is valid only while active.
- `Cancel()` is idempotent or has a clearly documented no-op behaviour after completion.
- `Dispose()` cancels an active transaction; it must never silently commit.
- A transaction cannot be used after commit/cancel.
- A transaction is bound to one host session and one mesh. The host rejects a transaction from another session even if the mesh ID is equal.
- The host validates transaction ownership before every mutation.
- The transaction wrapper must be single-thread-affine unless the host explicitly supports otherwise. Default expectation: all mutation methods run on Kitbash's UI thread.

`IStateTransaction` is intentionally minimal. It expresses the common lifecycle, not a universal command framework. `IMeshTransaction` adds the target mesh. Do not add generic methods like `SetState`, `ApplyPatch` or `Execute(Action)`.

### 4.5 Selection bridge

```csharp
using KitbasherTool.Interface.Identifiers;

namespace KitbasherTool.Interface.Selection;

public enum SelectionChangeOrigin
{
    Viewport,
    UvEditor,
    Host
}

public interface IKitbashVertexSelectionBridge
{
    IReadOnlyCollection<LogicalVertexId> SelectedVertices { get; }

    void ReplaceSelection(
        IEnumerable<LogicalVertexId> vertices,
        SelectionChangeOrigin origin);

    event EventHandler<VertexSelectionChangedEventArgs>? SelectionChanged;
}

public sealed class VertexSelectionChangedEventArgs : EventArgs
{
    public VertexSelectionChangedEventArgs(
        IReadOnlyCollection<LogicalVertexId> selectedVertices,
        SelectionChangeOrigin origin)
    {
        SelectedVertices = selectedVertices;
        Origin = origin;
    }

    public IReadOnlyCollection<LogicalVertexId> SelectedVertices { get; }
    public SelectionChangeOrigin Origin { get; }
}
```

`VertexSelectionChangedEventArgs` contains the immutable selected logical IDs and origin. Use a normal class deriving from `EventArgs` so it can be used with `EventHandler<TEventArgs>`.

Rules:

- `SelectedVertices` is a snapshot, not a mutable collection owned by the host.
- UV-originated changes update Kitbash selection. The resulting event must retain the UV origin so the UV editor does not publish the identical selection back again.
- Viewport-originated selection updates the UV editor but does not trigger a second selection write.
- Selection must be mapped by logical identity, never by approximate UV position.
- The bridge updates selection only; it must not move or mutate geometry.
- If the current viewport uses a different native selection identity, the host adapter maps it to/from `LogicalVertexId`.
- The host must explicitly document how native viewport selection (often a physical vertex index) maps to a logical vertex when the loaded mesh already contains duplicated records at UV seams. Do not assume that coincident positions always represent the same selectable vertex.

### 4.6 History bridge

Reuse the existing Kitbash history. The interface must not introduce a new history stack.

If the UV window needs its own Undo/Redo toolbar state or keyboard actions, expose a small adapter:

```csharp
namespace KitbasherTool.Interface.UndoRedo;

public interface IKitbashUndoRedoHistory
{
    bool CanUndo { get; }
    bool CanRedo { get; }
    string? UndoDescription { get; }
    string? RedoDescription { get; }

    bool TryUndo();
    bool TryRedo();

    event EventHandler? StateChanged;
}
```

The implementation delegates to the existing host history. It must not maintain its own command list. Undo/redo triggered in the UV window must operate on the same stack as the rest of Kitbash.

If repository inspection finds a clean existing host command route that can be invoked from the window and publishes state changes, prefer adapting that route rather than duplicating it with another abstraction. Keep one mechanism only.

### 4.7 UV-specific session contract

The concrete implementation is in the **existing Kitbash host project**. The interface declaration is in `KitbasherTool.Interface`. `Kitbash.UvEditor` receives an already-created instance and must not instantiate the concrete session.

```csharp
using System.Numerics;
using KitbasherTool.Interface.Editing;
using KitbasherTool.Interface.Identifiers;
using KitbasherTool.Interface.Models;
using KitbasherTool.Interface.Selection;
using KitbasherTool.Interface.SubTools;
using KitbasherTool.Interface.UndoRedo;
using KitbasherTool.Interface.Uv.Events;
using KitbasherTool.Interface.Uv.Operations;

namespace KitbasherTool.Interface.Uv;

public interface IKitbashUvEditSession : IKitbasherSubTool
{
    MeshReference Mesh { get; }

    IReadOnlyList<UvChannelInfo> UvChannels { get; }
    IReadOnlyList<UvTextureBindingInfo> TextureBindings { get; }

    IKitbashVertexSelectionBridge Selection { get; }
    IKitbashUndoRedoHistory History { get; }

    long Revision { get; }

    UvMeshSnapshot GetSnapshot(UvChannelId channel);

    ValueTask<TexturePixelBuffer?> GetTexturePreviewAsync(
        TextureBindingId texture,
        CancellationToken cancellationToken = default);

    IMeshTransaction BeginMeshTransaction(string description);

    void SetUvPositions(
        IMeshTransaction transaction,
        UvChannelId channel,
        IReadOnlyDictionary<UvVertexId, Vector2> positions);

    UvSplitResult SplitUv(
        IMeshTransaction transaction,
        UvChannelId channel,
        UvSplitRequest request);

    UvMergeResult MergeUv(
        IMeshTransaction transaction,
        UvChannelId channel,
        UvMergeRequest request);

    event EventHandler<UvMeshChangedEventArgs>? MeshChanged;
}
```

Notes:

- If repository inspection establishes that `History` should not be exposed, remove it and route undo/redo through the existing host command layer. Do not create two routes.
- `GetSnapshot` returns a detached immutable snapshot. It must not expose mutable host buffers.
- `SetUvPositions`, `SplitUv` and `MergeUv` validate that the transaction belongs to this session, is active and targets this mesh.
- For a drag, repeated `SetUvPositions` calls update the same preview transaction. They do not create separate history entries.
- `Revision` increments for committed mesh changes. Preview notifications may identify preview state separately.
- All unsupported channels must be rejected by the host, not silently redirected to UV0.

### 4.8 UV models

Keep the public models small and immutable. Prefer flat arrays/value types over one heap object per triangle/corner if profiling shows snapshot allocation is material. Start with clarity and optimise only with evidence.

#### MeshReference

```csharp
namespace KitbasherTool.Interface.Models;

public sealed record MeshReference(MeshId Id, string Name);
```

Identifies the target mesh. It is not a mesh object and does not give access to the host implementation.

#### UvMeshSnapshot

```csharp
public sealed record UvMeshSnapshot(
    MeshReference Mesh,
    UvChannelId Channel,
    long Revision,
    IReadOnlyList<UvVertexSnapshot> Vertices,
    IReadOnlyList<UvFaceSnapshot> Faces);
```

Represents the UV topology for one channel at one revision. It is the data source for the canvas and selection model.

#### UvVertexSnapshot

```csharp
public sealed record UvVertexSnapshot(
    UvVertexId Id,
    Vector2 Position,
    IReadOnlyList<UvCornerId> Corners,
    IReadOnlyList<LogicalVertexId> LogicalVertices);
```

Represents one independently editable UV point. `Corners` identifies the face corners using it; `LogicalVertices` identifies its related 3D logical vertices.

#### UvFaceSnapshot

```csharp
public sealed record UvFaceSnapshot(
    FaceId Id,
    MaterialId? MaterialId,
    UvCornerSnapshot A,
    UvCornerSnapshot B,
    UvCornerSnapshot C);
```

Represents one triangle in the UV layout, with the associated material assignment. If the host supports non-triangle polygons at this level, adapt the snapshot to a flat corner range rather than dropping face data.

#### UvCornerSnapshot

```csharp
public sealed record UvCornerSnapshot(
    UvCornerId Id,
    LogicalVertexId LogicalVertex,
    UvVertexId UvVertex);
```

Connects a specific triangle corner to one logical 3D vertex and one UV vertex. Deliberately excludes the host's physical vertex array index.

#### UvChannelInfo

```csharp
public sealed record UvChannelInfo(
    UvChannelId Id,
    string DisplayName,
    bool IsPrimary,
    bool IsEditable);
```

Only expose a channel as editable when load, in-memory access, render/material mapping and save support have been verified.

#### UvTextureBindingInfo

```csharp
public sealed record UvTextureBindingInfo(
    TextureBindingId Id,
    MaterialId MaterialId,
    string MaterialName,
    string SlotName,
    string TextureName,
    string? SourcePath,
    UvChannelId? UvChannel);
```

Represents a texture bound to a specific material slot. Do not key the UI by filename alone. Extend with material UV transform data only if the existing material model supports it and the first version needs it.

#### TexturePixelBuffer

```csharp
public enum TextureColorSpace
{
    Linear,
    Srgb
}

public sealed record TexturePixelBuffer(
    int Width,
    int Height,
    int Stride,
    ReadOnlyMemory<byte> Rgba8Pixels,
    TextureColorSpace ColorSpace);
```

This is decoded preview data for the UV canvas, not the source asset or a GPU texture. `Rgba8Pixels` has a documented byte order and stride. The host owns decoding/caching if that is where existing texture infrastructure lives. The buffer must remain valid for the documented lifetime and must not be mutated by the UV project.

If returning decoded pixel copies causes excessive memory pressure, introduce a disposable read-only preview resource behind an interface in a later measured change. Do not expose WPF `BitmapSource` or MonoGame `Texture2D` in this initial API.

### 4.9 UV operations and result models

```csharp
namespace KitbasherTool.Interface.Uv.Operations;

public sealed record UvSplitRequest(
    UvVertexId SourceVertex,
    IReadOnlyList<UvCornerId> CornersToDetach);

public sealed record UvSplitResult(
    UvVertexId OriginalVertex,
    UvVertexId NewVertex,
    IReadOnlyList<UvCornerId> DetachedCorners);

public enum UvMergePositionMode
{
    Average,
    ActiveVertex
}

public sealed record UvMergeRequest(
    IReadOnlyList<UvVertexId> Vertices,
    UvMergePositionMode PositionMode,
    UvVertexId? ActiveVertex = null);

public sealed record UvMergeResult(
    UvVertexId ResultVertex,
    IReadOnlyList<UvVertexId> RemovedVertices,
    Vector2 ResultPosition,
    IReadOnlyList<LogicalVertexId> AssociatedLogicalVertices);
```

A split request identifies exactly which corners detach from the source UV vertex. A merge result identifies the surviving/new UV vertex and the identities that were merged.

### 4.10 Events

At minimum:

```csharp
public sealed class UvMeshChangedEventArgs : EventArgs
{
    public UvMeshChangedEventArgs(
        long revision,
        IReadOnlyCollection<UvChannelId> changedChannels,
        bool isPreview)
    {
        Revision = revision;
        ChangedChannels = changedChannels;
        IsPreview = isPreview;
    }

    public long Revision { get; }
    public IReadOnlyCollection<UvChannelId> ChangedChannels { get; }
    public bool IsPreview { get; }
}
```

`SubToolCloseReason` and `SubToolClosedEventArgs` are defined in Section 4.3. Events must be raised on the host's documented UI thread or marshalled to it. Document thread affinity. Do not fire UI-bound events from arbitrary worker threads.

---

## 5. Concrete implementations and ownership

### 5.1 Existing Kitbash host project

Implement at least:

- `KitbasherSubToolCoordinator`
- `KitbashUvEditSession : IKitbashUvEditSession`
- Concrete host-side mesh transaction implementing `IMeshTransaction`
- Adapter to existing Kitbash selection
- Adapter to existing undo/redo
- UV topology builder/cache
- Layout-specific UV attribute accessors
- Texture preview adapter if existing texture preview services can provide it
- Editing lock/command guard integration

Suggested folder arrangement (adapt to the actual existing host structure):

```text
Existing Kitbash project/
  SubTools/
    KitbasherSubToolCoordinator.cs
    UvEditor/
      KitbashUvEditSession.cs
      KitbashUvTopology.cs
      KitbashUvMeshTransaction.cs
      KitbashUvVertexLayoutAdapter.cs
      KitbashUvSelectionBridge.cs
      KitbashUvTexturePreviewProvider.cs
  Editing/
    ... existing transaction/history implementation ...
```

### 5.2 `Kitbash.UvEditor`

Recommended structure:

```text
Kitbash.UvEditor/
  Views/
    UvEditorWindow.xaml
    UvEditorWindow.xaml.cs
  ViewModels/
    UvEditorViewModel.cs
    UvCanvasViewModel.cs
  Transactions/
    KitbashUvEditTransaction.cs
  Operations/
    UvMoveOperation.cs
    UvSplitOperation.cs
    UvMergeOperation.cs
  Rendering/
    UvCanvasRenderer.cs
    TextureRenderer.cs
    TextureChannelProcessor.cs
  Selection/
    UvSelectionManager.cs
  Input/
    UvCanvasInputController.cs
  Resources/
    ...
```

`KitbashUvEditTransaction` is UV-specific orchestration in this project. It wraps an `IMeshTransaction` from the host and coordinates UV operations through `IKitbashUvEditSession`. It does not mutate host arrays or implement a second undo stack.

Example shape:

```csharp
public sealed class KitbashUvEditTransaction : IDisposable
{
    private readonly IKitbashUvEditSession _session;
    private readonly IMeshTransaction _meshTransaction;
    private bool _finished;

    public KitbashUvEditTransaction(
        IKitbashUvEditSession session,
        string description)
    {
        _session = session;
        _meshTransaction = session.BeginMeshTransaction(description);
    }

    public void SetPositions(
        UvChannelId channel,
        IReadOnlyDictionary<UvVertexId, Vector2> positions)
    {
        ThrowIfFinished();
        _session.SetUvPositions(_meshTransaction, channel, positions);
    }

    public UvSplitResult Split(
        UvChannelId channel,
        UvSplitRequest request)
    {
        ThrowIfFinished();
        return _session.SplitUv(_meshTransaction, channel, request);
    }

    public UvMergeResult Merge(
        UvChannelId channel,
        UvMergeRequest request)
    {
        ThrowIfFinished();
        return _session.MergeUv(_meshTransaction, channel, request);
    }

    public void Commit()
    {
        ThrowIfFinished();
        _meshTransaction.Commit();
        _finished = true;
    }

    public void Cancel()
    {
        if (_finished) return;
        _meshTransaction.Cancel();
        _finished = true;
    }

    public void Dispose()
    {
        if (!_finished)
            Cancel();
        _meshTransaction.Dispose();
    }

    private void ThrowIfFinished()
    {
        if (_finished)
            throw new InvalidOperationException("The UV transaction has completed.");
    }
}
```

Adapt for the project's coding conventions and transaction state semantics. Do not duplicate completion state unnecessarily if `IMeshTransaction.Status` provides a reliable source of truth.

### 5.3 Host-to-window creation

The host/coordinator creates the concrete session and passes it to a UV window/view-model factory in `Kitbash.UvEditor`.

The UV project must not instantiate `KitbashUvEditSession` or resolve internal Kitbash services. The session must be supplied by the host as `IKitbashUvEditSession`.

The window should be modeless and owned by the main application window. It should remain movable/resizable and remember its last sensible size/position. The 3D viewport remains visible and interactive for allowed selection and camera navigation.

---

## 6. Subtool session lifecycle and editing lock

### 6.1 Single active UV session

The host's coordinator enforces one active UV editor/session. The coordinator is internal to Kitbash in the first implementation.

Opening behaviour:

1. If a UV session/window is already active, bring its window to the foreground and return the existing session status. Do not create another window or session.
2. If no mesh is selected, show a useful user-facing message and do not create a session.
3. If the selected mesh cannot support at least one editable UV channel, explain why and do not create a session.
4. Otherwise capture the current viewport selection mode, acquire the exclusive mesh-editing lock, constrain selection to the active mesh, set vertex selection mode, create the session, and open the window.
5. If any construction step fails, unwind in reverse order and release every acquired resource.

### 6.2 While the session is active

Allowed:

- Select vertices on the active mesh in the 3D viewport.
- Pan, orbit, zoom and otherwise navigate the viewport camera.
- Interact with the UV window.
- Use allowed global application actions that do not mutate the mesh.

Blocked:

- Select another mesh or change the active mesh.
- Move/rotate/scale the mesh.
- Move 3D vertices.
- Mesh merge, split, duplicate, delete, create or other topology edits.
- Material or other mesh edits that would invalidate the UV session unless explicitly proven safe.
- Keyboard shortcuts, context-menu commands, toolbar commands and automation paths that mutate the locked mesh.

Disabling buttons is insufficient. Every host command/operation entry point that can mutate or replace the active mesh must enforce the lock.

### 6.3 Close behaviour

On normal close:

1. Cancel any active, uncommitted UV transaction.
2. Stop accepting new UV operations.
3. Unsubscribe event handlers.
4. Dispose texture preview resources owned by the window/session.
5. Dispose the session and release the mesh-editing lock.
6. Restore the previous viewport selection mode and previous allowed selection state as appropriate.
7. Re-enable normal mesh editing.

On host shutdown or target mesh invalidation, force the same cleanup path. Do not leave the host locked if the window throws during closing.

Losing focus, minimising or moving the window must not release the lock.

### 6.4 Editing lock tests

- Open UV editor for one selected mesh.
- Attempt to select another mesh using mouse, keyboard and any selection command.
- Attempt mesh transform and vertex transform.
- Attempt every mesh-changing toolbar/menu/context-menu command.
- Attempt mesh-changing keyboard shortcuts.
- Confirm every mutation path is blocked while vertex selection and camera navigation continue to work.
- Close the window through its close button, host shutdown and target invalidation.
- Confirm the lock is always released and selection mode is restored.

---

## 7. UV operation behaviour

### 7.1 Move

- Move one or more selected UV vertices in UV space.
- Drag updates preview state inside one `KitbashUvEditTransaction`.
- One mouse drag equals one undo entry.
- Escape/cancel restores the pre-drag state.
- Moving UVs must not alter any non-UV attribute or another UV channel.
- Numeric coordinate editing may be added in the first release if it fits the existing interaction model; do not delay core move/split/merge for advanced precision features.

### 7.2 Split

The first UI should make the detached face corners explicit. Selecting an edge and invoking Split should detach the appropriate side/face corners. A split operation must not guess which side to detach when the selection is ambiguous; show a clear instruction or require selecting the intended face/side.

Host algorithm (conceptual):

1. Validate transaction, channel, source UV ID and corner IDs.
2. Verify all requested corners currently reference the source UV vertex in the requested channel.
3. Check index capacity before mutating anything.
4. Allocate a new physical vertex record for each required distinct physical source vertex where necessary, copying the complete record.
5. Update only the active UV-channel field in the duplicated record.
6. Redirect only the selected face-corner triangle indices.
7. Update host UV topology and logical vertex associations.
8. Update GPU buffers/dirty state as required.
9. Publish a preview or committed change event.

If the selected corners already form a detached UV group, do not create redundant duplicate records.

### 7.3 Merge

1. Validate that at least two distinct UV vertices are selected.
2. Validate that all inputs belong to the requested channel and current mesh/session.
3. Calculate the merge coordinate (average by default, active point optionally).
4. Reassign all associated face corners to the surviving UV vertex.
5. Update the UV topology association sets.
6. Do not merge physical 3D vertices or alter positions/normals/weights.
7. Remove unused UV topology entries/physical duplicates only when safe and supported by the host representation. Do not compact the vertex buffer unless the host's established mutation path safely handles every index/reference.
8. Publish one undoable transaction.

### 7.4 UV coordinate range

UV coordinates outside 0..1 are valid. Do not clamp them automatically. The canvas should display them outside the primary tile and allow pan/zoom to inspect them. Snapping to 0/1 boundaries is an optional user action, not an implicit behaviour.

### 7.5 UV channel switching

- Switching channel changes the displayed snapshot, not the underlying coordinates.
- Keep 3D vertex selection intact.
- Recompute UV selection from the selected logical 3D vertices for the new channel.
- Do not reuse UV IDs across channels unless the host explicitly guarantees their identity is channel-independent.
- An operation must always carry an explicit `UvChannelId`.

---

## 8. Texture selection and RGBA display

### 8.1 Texture dropdown

List bindings for the active mesh, grouped by material and slot where useful. The selected binding determines the background texture and can filter visible UV faces to the faces/material using that binding.

Provide a simple way to show the full mesh UV layout regardless of selected texture, because some workflows require inspecting all material regions together.

A missing texture must not prevent UV editing. Show the UV layout over a neutral checkerboard/background and report the missing texture clearly.

### 8.2 UV channel dropdown

List only supported, editable channels supplied by `IKitbashUvEditSession.UvChannels`. Choose a sensible primary/default channel from host metadata if available; otherwise choose the first supported channel.

### 8.3 RGBA channel controls

Provide four independently selectable controls: R, G, B and A. The source texture is never modified.

Required display semantics:

- The user can select any non-empty subset of RGBA.
- Unselected channels do not contribute to the displayed result.
- A single selected RGB channel should have a useful channel-inspection display (prefer grayscale visualisation of that channel, with a clearly documented convention).
- Multiple selected RGB channels should preserve their respective components; unselected components are zeroed.
- Alpha selection controls alpha visualisation/compositing. Use a checkerboard to distinguish transparent pixels from black.
- If alpha is not present in the source, disable A or explain that it is unavailable.
- Prevent the empty selection state, or give it an explicit empty preview state rather than silently showing the original RGBA texture.

Do not conflate a texture's sRGB colour values with linear data channels. Respect the color-space information available from the existing texture pipeline. For non-colour data/mask textures, avoid applying sRGB correction if the source is linear.

### 8.4 Material UV transforms

If the existing material binding supports UV scale/offset/rotation, investigate whether the displayed overlay should offer raw UV coordinates and a material-transformed preview. Do not silently transform the editable UV coordinates. Any transformed preview must be clearly distinguished from the raw UV layout.

---

## 9. UV editor window and interaction design

### 9.1 General layout

The window should contain:

- Header/target mesh name.
- UV channel dropdown.
- Texture/material-slot dropdown.
- RGBA channel controls.
- Main texture/UV canvas.
- Move, Split and Merge commands.
- Selection information and UV coordinate display.
- Fit, zoom and pan controls.

Keep the window focused on core operations. Do not add automatic unwrap, island packing, texel density, multi-mesh editing or a broad modelling toolbar in this phase.

### 9.2 Window behaviour

- Modeless standalone WPF window.
- Owned by the main application window.
- Remains movable/resizable; 3D viewport stays visible.
- Remembers size/position, with sensible bounds checking when the monitor layout changes.
- Opening a second time focuses the existing window.
- Closing the window ends the session and releases the editing lock.

### 9.3 Canvas interactions

Minimum:

- Left click selects UV vertex/edge according to current UV selection mode.
- Shift/additive selection follows common Kitbash selection conventions where practical.
- Drag moves selected UV vertices.
- Middle mouse drag pans.
- Wheel zooms around pointer position.
- Fit frames the texture and UV layout.
- Grid and 0–1 tile are visible at useful zoom levels.
- Selected vertices/edges are visibly distinct.
- UVs outside 0..1 remain visible.

Support UV vertex selection and edge selection in the UV window. Edge selection provides the context needed to split UV seams. Face selection is optional for the first version unless the implementation requires it to make split unambiguous.

### 9.4 Usability rules

- Opening should require one action from the selected mesh.
- Automatically choose a valid texture and UV channel when possible.
- Fit the UV layout on first open.
- Preserve canvas zoom/pan when switching texture/channel unless the new content is completely outside the view.
- Use previews and undo rather than confirmation dialogs for routine edits.
- Invalid operations explain why they are unavailable.
- Avoid modal dialogs for normal split/merge interactions.

---

## 10. Undo/redo and rendering refresh

### 10.1 One authoritative history

Every committed UV change is represented by the existing Kitbash history. Do not create a UV-only history stack.

`KitbashUvEditTransaction` wraps one `IMeshTransaction` and delegates the edits to the session. It coordinates operation lifetime only.

### 10.2 Transaction boundaries

| User action | History result |
|---|---|
| Drag multiple selected UV vertices | One entry for the complete drag |
| Split one selected UV boundary | One entry |
| Merge selected UV vertices | One entry |
| Numeric coordinate edit | One entry per committed edit |
| Change texture dropdown | No history entry |
| Change UV channel view | No history entry |
| Change RGBA display | No history entry |
| Pan/zoom canvas | No history entry |

### 10.3 Preview/commit/cancel

- Begin the host transaction at the start of the gesture/operation.
- Capture the baseline once.
- Apply preview updates within the same transaction.
- Commit once on successful completion.
- Cancel on Escape, lost capture, session close, exception or host invalidation.
- `Dispose()` of an unfinished transaction cancels.

### 10.4 Undo/redo from either window

Undo/redo invoked from the UV window must route to the existing Kitbash history. Undo/redo from Kitbash while the UV window is open must update the UV canvas and selection state.

After undo/redo, refresh:

- vertex/index state as required;
- UV topology mappings;
- relevant GPU buffers;
- mesh dirty state;
- snapshot revision;
- selection mapping and UV canvas.

Do not leave stale UV IDs active after topology-changing undo/redo. The UV editor must refresh from a new snapshot or apply a reliable change event.

---

## 11. Implementation phases and verification gates

Each phase must be implemented and verified before proceeding. Keep commits small and independently buildable.

### Phase 0 — Repository investigation and feasibility

**Tasks**

1. Inspect project structure and build conventions.
2. Trace vertex layout and UV channels through load, render, edit and save.
3. Inspect material/texture bindings.
4. Inspect 3D selection and viewport interaction.
5. Inspect editing/history transactions.
6. Prove UV record duplication and index redirection on a test mesh without changing the vertex declaration.
7. Prove save/reopen for each claimed supported channel.
8. Investigate logical vertex identity persistence/reconstruction.

**Verification**

- Build current solution/project without changes.
- Produce repository findings and UV support matrix.
- Unit test index capacity boundary.
- Create a test mesh with two triangles sharing a vertex; split one side and prove only chosen indices change.
- Compare every non-UV vertex attribute before/after.
- Save/reopen and compare all channels.

**Exit criteria:** all Phase 0 gate items in Section 2.8 pass.

### Phase 1 — Create `KitbasherTool.Interface`

**Tasks**

1. Create project using the repository's naming/layout conventions.
2. Set target framework compatible with host; prefer `net10.0` if platform-neutral types suffice.
3. Add identifiers, subtool, transaction, selection, history, session, model, operation and event contracts.
4. Ensure public types use `System.Numerics.Vector2` and framework types only.
5. Add the project to the solution and host project references as needed.
6. Add API dependency tests or a build-time check proving no reference to Kitbash implementation, WPF or MonoGame.

**Verification**

- Interface project builds independently.
- Interface project has no reference to Kitbash host or `Kitbash.UvEditor`.
- Public API contains no concrete host implementation classes.
- No WPF/MonoGame types occur in its public API.
- All identifiers are distinct strongly typed values.
- Nullable annotations/build analyzers pass.
- A fake implementation can compile against the public contracts.

### Phase 2 — Host subtool lifecycle and lock

**Tasks**

1. Implement internal `KitbasherSubToolCoordinator`.
2. Enforce one active UV session/window.
3. Implement `KitbashUvEditSession : IKitbashUvEditSession`.
4. Acquire and retain the editing lock for the session lifetime.
5. Capture and restore the prior viewport selection mode.
6. Force vertex mode and active-mesh-only selection.
7. Block all other mesh mutations at command/service entry points.
8. Add robust exception-safe cleanup.

**Verification**

- Reopening focuses the same window/session.
- No second UV session is created.
- Another mesh cannot be selected.
- Vertex selection on the active mesh works.
- Camera navigation works.
- Every mesh-changing UI and non-UI command path is blocked.
- Window close, host close, target removal and exceptions release the lock.
- Previous selection mode is restored.

### Phase 3 — UV topology representation and adapters

**Tasks**

1. Build per-channel topology from host mesh indices and UV data.
2. Represent face corners explicitly.
3. Assign session-scoped `LogicalVertexId`, `UvVertexId`, `UvCornerId` and `FaceId` values.
4. Maintain mapping between logical vertices and physical host records internally.
5. Implement vertex-layout-specific UV accessors without changing vertex declarations.
6. Build immutable snapshots for the interface.
7. Cache topology by mesh revision/channel and invalidate it on committed topology changes.

**Verification**

- Snapshot round-trips the original UV positions and triangle connectivity.
- Two adjacent triangles sharing a physical vertex share a UV topology point when the source channel says they do.
- Existing UV seams are represented as distinct UV vertices.
- Two UV points can map to the same logical 3D vertex.
- One merged UV vertex can map to multiple logical 3D vertices.
- Degenerate triangles, unused vertices and repeated indices do not crash topology construction.
- Large test meshes do not create unacceptable allocation or load times; record measurements.

### Phase 4 — Host-side mesh transaction and UV mutations

**Tasks**

1. Implement `IMeshTransaction` adapter over existing Kitbash history/preview transaction pattern.
2. Validate session ownership, mesh target, channel, revision and transaction state.
3. Implement `SetUvPositions`.
4. Implement UV split using full vertex record copy and face-corner index redirection.
5. Implement UV merge without physical 3D vertex merge.
6. Update topology mappings, render buffers, revision and dirty state.
7. Support cancellation and undo/redo restoration.
8. Handle index capacity before any partial mutation.

**Verification**

- Moving UV positions changes only selected channel fields.
- Split duplicates full vertex records; every non-active-UV attribute is identical.
- Only requested face-corner indices are redirected.
- Merge does not alter 3D positions or weld mesh geometry.
- Other UV channels remain byte-for-byte/value-for-value unchanged.
- One transaction with multiple previews generates one history entry.
- Cancel restores complete before-state.
- Undo and redo restore arrays, topology IDs/mappings, GPU state and dirty state.
- Index capacity rejection leaves the entire mesh unchanged.
- Invalid/stale IDs and cross-session transactions fail safely.

### Phase 5 — Implement `Kitbash.UvEditor` shell and canvas

**Tasks**

1. Create WPF class library with reference to `KitbasherTool.Interface` only.
2. Create window, view model and canvas renderer.
3. Accept `IKitbashUvEditSession` through constructor/factory injection.
4. Render texture and UV triangles/edges/vertices.
5. Implement texture and UV channel dropdowns.
6. Implement RGBA channel controls and texture-channel processing.
7. Implement pan, pointer-centred zoom, fit, grid and 0–1 tile.
8. Add texture loading/error/empty states.

**Verification**

- UV project builds without a reference to Kitbash host.
- The window can be tested with a fake session.
- Texture and UV layout align under zoom/pan.
- Correct channel is selected and shown.
- RGBA selection follows Section 8.3.
- Missing/unavailable texture does not block UV editing.
- Unsupported channel cannot be selected.
- Canvas remains responsive on representative large meshes.

### Phase 6 — UV selection, operations and transaction coordinator

**Tasks**

1. Implement UV vertex selection and edge selection.
2. Implement selection synchronisation through `IKitbashVertexSelectionBridge`.
3. Implement `KitbashUvEditTransaction` wrapper in `Kitbash.UvEditor`.
4. Implement drag movement with preview/commit/cancel.
5. Implement split UI with explicit corner/face side selection.
6. Implement merge with average and active-vertex modes.
7. Implement UV coordinate display/numeric edit if it fits the first release.
8. Handle snapshot revision changes and selection invalidation.

**Verification**

- 3D vertex selection selects all UV representations across seams.
- UV selection selects the union of associated logical 3D vertices.
- Event origin prevents selection feedback loops.
- Splitting a UV vertex preserves its logical 3D selection association.
- Merging UV vertices selects all associated logical 3D vertices.
- One drag produces one history entry.
- Escape/capture loss/window close cancels a drag.
- Split/merge errors do not partially mutate the mesh.
- Switching channel keeps 3D selection and resolves UV selection correctly.

### Phase 7 — Host integration and window lifecycle

**Tasks**

1. Connect the Kitbash command/menu action to the coordinator.
2. Create session in Kitbash and pass it to the UV window.
3. Set window owner and modeless behaviour.
4. Enforce single-window rule and focus existing window.
5. Route undo/redo to existing history.
6. Restore mode/unlock on all close paths.
7. Ensure host shutdown disposes session/window safely.
8. Add logging and developer diagnostics.

**Verification**

- Open UV editor from selected mesh in the real application.
- Confirm model remains visible and interactive for camera/vertex selection.
- Confirm only one window can exist.
- Confirm lock rules for all edit commands.
- Confirm Ctrl+Z/Ctrl+Y or the application's actual shortcuts use Kitbash history.
- Confirm closing UV editor returns Kitbash to its prior usable state.

### Phase 8 — Save/reopen, robustness, performance and release

**Tasks**

1. Test save/reopen on all supported vertex layouts.
2. Verify logical vertex identity restoration/reconstruction.
3. Test multiple materials/textures and all available UV channels.
4. Test memory/resource release after repeated open/close.
5. Test high-DPI and multi-monitor window positioning.
6. Profile topology building, snapshot generation, hit testing and canvas updates.
7. Add documentation for unsupported vertex layouts and channel constraints.
8. Run full repository build and relevant test suites.

**Verification**

- Save/reopen produces the same UV positions and face-corner associations.
- No unintended vertex attribute changes.
- Selection mapping after reopen meets the documented identity guarantee.
- No leaked window/session/texture resources after repeated use.
- Large meshes remain responsive; performance results are recorded.
- Existing Kitbash workflows and tests remain unchanged/passing.

---

## 12. Required test matrix

### 12.1 Topology and data integrity

| ID | Scenario | Expected result |
|---|---|---|
| UVT-001 | Build UV snapshot for simple triangle | Correct three UV points and face corners |
| UVT-002 | Two triangles share a vertex and UV | Shared UV point represented once |
| UVT-003 | Existing seam has different UVs at shared 3D vertex | Distinct UV points map to same logical vertex |
| UVT-004 | One UV point merged across different 3D vertices | UV point maps to all logical vertices |
| UVT-005 | Degenerate triangle | Snapshot construction does not crash; topology is deterministic |
| UVT-006 | Unused physical vertex | Does not create a visible face corner; host policy documented |
| UVT-007 | UV outside 0..1 | Value preserved and renderable |
| UVT-008 | Multiple UV channels | Independent snapshot per channel |

### 12.2 Move/split/merge

| ID | Scenario | Expected result |
|---|---|---|
| UVT-020 | Move one UV point | Only its active-channel coordinate changes |
| UVT-021 | Move multiple UV points in one drag | One undo entry |
| UVT-022 | Cancel drag | Exact original state restored |
| UVT-023 | Split one side of shared UV vertex | Only requested corners use the new UV point |
| UVT-024 | Split copies physical record | All non-active-UV attributes unchanged |
| UVT-025 | Split UV0 on multi-channel layout | UV1 and other channels unchanged |
| UVT-026 | Merge two UV points | Corners use one merged UV point |
| UVT-027 | Merge points at different 3D positions | No 3D geometry merge or move |
| UVT-028 | Merge using average | Position equals arithmetic average |
| UVT-029 | Merge using active point | Position equals active point's coordinate |
| UVT-030 | Invalid split corner | Rejected without partial mutation |
| UVT-031 | Invalid merge (one point) | Rejected without mutation |
| UVT-032 | Stale UV ID | Rejected or refreshed safely; never edits another point |

### 12.3 Capacity and layout

| ID | Scenario | Expected result |
|---|---|---|
| UVT-040 | Split just below index capacity | Succeeds if host layout permits |
| UVT-041 | Split at capacity | Rejected before mutation |
| UVT-042 | Unsupported channel | Not advertised as editable and rejects direct API call |
| UVT-043 | Every supported vertex layout | All supported UV channels survive save/reopen |
| UVT-044 | Non-UV attributes | No unintended change after split/merge |

### 12.4 Selection

| ID | Scenario | Expected result |
|---|---|---|
| UVT-060 | Select 3D logical vertex | All associated UV points selected |
| UVT-061 | Select UV point | All associated 3D logical vertices selected |
| UVT-062 | Select multiple UV points | Viewport selection is union of logical vertices |
| UVT-063 | Split selected UV point | New and original UV points map to same logical 3D vertex |
| UVT-064 | Merge UV points from distinct logical vertices | Selecting result selects all associated logical vertices |
| UVT-065 | Selection event originates in UV editor | No event feedback loop |
| UVT-066 | Change channel | 3D selection preserved and UV selection recomputed |
| UVT-067 | Undo/redo topology edit | Selection references refresh; no stale IDs |

### 12.5 Window, lock and lifecycle

| ID | Scenario | Expected result |
|---|---|---|
| UVT-080 | Open with no mesh selected | Helpful message; no window/session/lock |
| UVT-081 | Open with supported mesh | One modeless window appears |
| UVT-082 | Open a second time | Existing window focused |
| UVT-083 | Select another mesh | Blocked while session active |
| UVT-084 | Run mesh mutation command | Blocked while session active |
| UVT-085 | Select active mesh vertex | Allowed |
| UVT-086 | Navigate camera | Allowed |
| UVT-087 | Close window normally | Session disposed and lock released |
| UVT-088 | Close host | UV window/session disposed safely |
| UVT-089 | Delete/unload target mesh | Session invalidated and closed safely |
| UVT-090 | Exception during opening | Partial resources/lock unwound |
| UVT-091 | Exception during closing | Lock still released |
| UVT-092 | Repeated open/close | No duplicate windows or resource leaks |

### 12.6 Texture and display

| ID | Scenario | Expected result |
|---|---|---|
| UVT-100 | Select texture binding | Correct texture displayed |
| UVT-101 | Different materials use different textures | Correct faces filtered/highlighted |
| UVT-102 | Missing texture | UV remains editable over fallback background |
| UVT-103 | R-only | Red channel inspection display |
| UVT-104 | G-only | Green channel inspection display |
| UVT-105 | B-only | Blue channel inspection display |
| UVT-106 | A-only | Alpha inspection over checkerboard |
| UVT-107 | Multiple RGB channels | Only selected components displayed |
| UVT-108 | No alpha in source | Alpha control disabled or unavailable message |
| UVT-109 | Linear data texture | No incorrect sRGB display transform |
| UVT-110 | Zoom/pan | Texture and UV overlay remain aligned |

### 12.7 History and save/reopen

| ID | Scenario | Expected result |
|---|---|---|
| UVT-120 | Undo move | Original UV positions restored |
| UVT-121 | Redo move | Moved positions restored |
| UVT-122 | Undo split | Original indices and topology restored |
| UVT-123 | Redo split | Same split topology restored |
| UVT-124 | Undo merge | Original UV points/corners restored |
| UVT-125 | Undo invoked from host | UV canvas refreshes |
| UVT-126 | Undo invoked from UV window | Same host history used |
| UVT-127 | Save after move/split/merge | Correct persisted mesh |
| UVT-128 | Reopen after split | Correct UVs and documented logical selection mapping |
| UVT-129 | Save after changing display channel only | No unintended mesh changes |

---

## 13. Debugging and diagnostics

Implement development diagnostics behind a debug setting or existing logging category. Do not clutter the normal UI.

### 13.1 UV topology overlay

Optional labels for:

- `UvVertexId`
- `LogicalVertexId`
- `FaceId`
- UV coordinate
- number of corners attached

This helps diagnose selection and seam errors.

### 13.2 Split/merge trace

Log:

- operation and channel;
- source UV ID;
- detached face-corner IDs;
- physical vertex records copied (host-side only);
- triangle index offsets changed;
- old/new UV values;
- vertex count/index capacity before and after;
- resulting logical-vertex associations.

### 13.3 Selection trace

Log selection origin, selected UV IDs, mapped logical vertex IDs and result of the host viewport selection update. Use this to detect feedback loops and missing mappings.

### 13.4 Lock trace

Log when the UV session acquires/releases the lock and when host commands are rejected because of it. Include the lock owner/subtool ID.

### 13.5 Texture trace

Log texture binding ID, material/slot, decoded dimensions, source format, color space and selected channel mask. Do not log unnecessary full file paths if existing logging policy avoids them.

---

## 14. Architecture and code constraints — mandatory

1. **No vertex format change.** Do not modify existing vertex structs, declarations, stride or binary layout to make UV editing easier.
2. **Host owns the mesh.** UV editor never stores mutable references to host vertex/index arrays.
3. **No concrete host references from UV project.** `Kitbash.UvEditor` references `KitbasherTool.Interface` only.
4. **Interface is implementation-free.** No Kitbash concrete types, WPF, MonoGame, game-format classes or internal history commands in its public API.
5. **One history.** Every UV mesh edit uses the existing Kitbash undo/redo.
6. **Transactions are atomic.** Failed operations must not leave partially changed mesh arrays or topology.
7. **Dispose cancels.** Disposing an active transaction cancels it; never implicitly commits.
8. **Lock is enforced in the host.** Hiding/disabling UI is not sufficient.
9. **One active UV window.** Enforced by host coordinator, not by a static field in the UV window.
10. **One target mesh.** No multi-mesh UV editing in this version.
11. **Explicit channel.** Every UV mutation specifies the channel. No implicit UV0 fallback.
12. **Preserve other attributes/channels.** Split copies full vertex record and edits only the selected channel. Move edits only requested UV values.
13. **Face-corner-aware topology.** Split/merge operate on corner associations, not coordinate equality alone.
14. **No position-only identity matching.** Logical mapping must be deterministic or the ambiguous case must remain distinct.
15. **No silent clamping.** UV coordinates outside 0..1 are valid.
16. **No hidden source texture modifications.** RGBA controls affect preview only.
17. **Thread affinity is explicit.** Mesh mutation and UI-bound events use the host UI thread unless the implementation proves safe dispatching.
18. **Robust cleanup.** Every opening, closing, cancellation and error path releases resources and editing locks.
19. **Tests before polish.** Topology, transactions, lock and save/reopen are proven before advanced UI features.
20. **Avoid speculative generic frameworks.** Keep `IKitbasherSubTool` and transaction contracts small. Do not add a generic tool registry/factory framework until another real tool requires it.

---

## 15. Non-goals for the first release

Do not implement unless required by an existing dependency or explicitly approved:

- Automatic UV unwrapping.
- UV island packing.
- Automatic seam detection.
- Multi-mesh UV editing.
- Changing 3D mesh geometry from the UV window.
- Independent UV undo/redo history.
- A generic plugin framework for subtools.
- Persistent IDs added to game vertex formats.
- Texture painting or editing.
- Material editing beyond selecting/previewing texture bindings.
- UV distortion/texel-density analysis.

---

## 16. Definition of done

The feature is complete only when all of the following hold:

- [ ] `KitbasherTool.Interface` exists and builds independently.
- [ ] `Kitbash.UvEditor` exists and references only the Interface project.
- [ ] Host implements `IKitbashUvEditSession` and creates the window/session.
- [ ] Project dependencies have no cycle.
- [ ] UV editor opens as a standalone modeless window for one selected mesh.
- [ ] Only one UV editor can be active.
- [ ] Mesh edit lock is enforced in every host mutation route.
- [ ] Viewport vertex selection and camera navigation remain available.
- [ ] UV and 3D selection synchronise in both directions, including split/merge cases.
- [ ] Texture and UV channel dropdowns list only valid options.
- [ ] RGBA controls display only selected channels and do not modify source texture.
- [ ] Move, split and merge work without changing the existing vertex format.
- [ ] Split preserves every non-active-UV attribute and redirects only intended corners.
- [ ] Merge never merges physical 3D geometry.
- [ ] Transactions commit/cancel correctly and use the existing history.
- [ ] Undo/redo works from both the host and UV window.
- [ ] Save/reopen preserves every supported UV channel and split topology.
- [ ] Logical vertex identity persistence/reconstruction behaviour is verified and documented.
- [ ] All required automated tests pass.
- [ ] Full solution build succeeds.
- [ ] Manual acceptance test has been completed on representative real meshes and vertex layouts.

---

## 17. Manual acceptance workflow

Run this workflow on a real model with at least one UV seam and, where available, multiple UV channels and multiple material/texture slots.

1. Open a mesh in Kitbash and select a vertex.
2. Open the UV editor. Verify that the current mesh and selected vertex are reflected.
3. Move the UV window so that the 3D model remains visible.
4. Select another vertex in the 3D viewport. Verify all corresponding UV points become selected.
5. Select a UV point. Verify the associated 3D vertex/vertices become selected.
6. Select a UV edge and split one side. Verify the 3D geometry is unchanged.
7. Move the new UV point. Verify only that UV representation moves.
8. Undo and redo. Verify the topology and UV coordinates return exactly.
9. Select two UV points and merge. Verify the 3D vertices are not welded or moved.
10. Switch UV channel and verify the other channel's values are unchanged.
11. Switch texture and inspect R, G, B and A independently.
12. Try to select another mesh and invoke a mesh-edit command. Verify both are blocked.
13. Save the mesh, close Kitbash, reopen the mesh and verify UV layout and documented selection mapping.
14. Close the UV window and verify normal mesh editing and the prior selection mode are restored.
15. Open the UV editor repeatedly and verify there is never more than one window or session.

---

## 18. Repository references

Use the current repository source as the final authority. Useful starting references:

- [The Asset Editor repository](https://github.com/donkeyProgramming/TheAssetEditor)
- [Plugin Developer Guide](https://donkeyprogramming.github.io/TheAssetEditor/Documentation/PluginDeveloperGuide.html)

The developer guide describes current plugin/project conventions, Kitbash interaction providers, selection and preview transactions, build/test workflow, WPF window expectations, and the rule for sharing interfaces between editor projects. Re-check it against the exact source branch/submodule version being built.

