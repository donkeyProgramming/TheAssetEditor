# Kitbash UV Editor — Implementation Plan v2

**Status:** Proposed. Supersedes `Kitbash_UV_Editor_Implementation_Specification.md` (v1, untouched).
**Audience:** The developer and the coding agent implementing the feature.
**Goal:** Build a modeless UV editing window for the Kitbash editor as the first *standalone Kitbash subtool project*, and extract only the Kitbash parts the UV editor needs into a new interface project. Later subtools (MeshFitter, PinTool, ReRigging, VertexDebugger, PhotoStudio) will follow the same pattern.

---

## 1. What changed compared to v1

| v1 assumption | Finding in the repo | v2 decision |
|---|---|---|
| The interface project hides the mesh behind DTOs (`MeshId`, `FaceId`, `MaterialId`, `UvVertexId`, ...) and must not use MonoGame. | `MeshObject`, `Rmv2MeshNode`, `VertexPositionNormalTextureCustom`, `SelectionManager`, `ISelectionState`, `CommandManager` and `IEventHub` already live in **GameWorld.Core / Shared.Core**, not in `Editors.KitbasherEditor`. `VertexDebugger` already uses them directly. | The interface project and UvEditor may reference GameWorld.Core and Shared.Core. No DTO mirror of the mesh. |
| Needs `IStateTransaction`, `IMeshTransaction`, `IKitbasherSubTool`, `KitbasherSubToolId`, a coordinator and a history mirror. | The repo has `CommandManager` + `IRedoableCommand` + `TryRegisterApplied(command, hasChanges)`, and the Interactions namespace already has the preview / commit / cancel session pattern (`IKitbashTransformSession`, `IKitbashSelectionSession`). Existing subtools open themselves with a scoped command + `IAbstractFormFactory<TWindow>` (`OpenVertexDebuggerCommand`). | One generic preview-session interface (reuses the existing shape), one mesh-edit service, one lock service. No coordinator, no subtool framework, no history mirror. |
| A mesh-edit session can reuse the existing transform machinery. | `KitbashTransformSession` stores per-field vertex deltas and requires an **unchanged vertex count** on undo/redo (`TargetChange.Matches`). A UV split appends vertices. | A new, generic whole-mesh edit command is needed. Only small helpers are shared with the transform session. |
| The UV project is a plugin-like component. | It is **not** a plugin. | Plain class library referenced by the Kitbash host with `Private="true"` so the DLL is copied to `Plugins\kitbash\`. |
| Lock enforcement is assumed. | It does not exist. `IsEditable`/`IsSelectable` on scene nodes are user-facing lock toggles, so they are the wrong tool. | New `IKitbashToolLock` with explicit enforcement points (Phase 5). |
| Logical vertex provenance "may exist". | It does not. Seams are already duplicate physical vertices. | Logical vertex = group of physical vertices with bit-identical position (decision D1). |

---

## 2. Target architecture

### 2.1 Projects

Names follow the repo convention `Editors.KitbasherEditor.*`. Folders are proposed under `Editors/Kitbashing/`.

| Project | Folder | Type | References |
|---|---|---|---|
| `Editors.KitbasherEditor.Interface` | `Editors/Kitbashing/KitbasherEditor.Interface` | Class library, `net10.0-windows`, `UseWPF` only for `System.Windows.Input.Key` in `Hotkey` (no XAML) | GameWorld.Core, Shared.Core |
| `Editors.KitbasherEditor.UvEditor` | `Editors/Kitbashing/UvEditor` | WPF class library, `net10.0-windows` | `Interface`, GameWorld.Core, Shared.Core, Shared.Ui |
| `Test.UvEditor` | `Editors/Kitbashing/Test.UvEditor` | Test project (same framework as `Test.KitbashEditor`) | `UvEditor`, `Interface` |
| `Editors.KitbasherEditor` (existing host) | unchanged | built-in plugin | adds `Interface` and `UvEditor` with `Private="true"` |

```mermaid
flowchart TD
    Host[Editors.KitbasherEditor\nhost + plugin]
    Uv[Editors.KitbasherEditor.UvEditor]
    If[Editors.KitbasherEditor.Interface]
    GW[GameWorld.Core]
    SC[Shared.Core / Shared.Ui]
    Host --> Uv
    Host --> If
    Uv --> If
    Uv --> GW
    Uv --> SC
    If --> GW
    If --> SC
    GW --> SC
```

Rules:

- `Interface` never references `Editors.KitbasherEditor` or any subtool.
- A subtool references `Interface` and never the host.
- The host implements the services declared in `Interface` and registers them in DI.
- `Plugin.props` sets `ProjectReference` to `Private=false` by default. The host's references to `Interface` and `UvEditor` need `Private="true"`, otherwise the DLLs are not copied to `Plugins\kitbash\` and the plugin fails at runtime (this must be verified from a clean build output in Phase 1 and 2).
- Move types with the **namespace unchanged** (a namespace may span assemblies). This was the strategy for the PackFiles extraction and gives zero churn in consumers. Moved types keep `Editors.KitbasherEditor.Core.MenuSystem` / `Editors.KitbasherEditor.Interactions`.

### 2.2 What goes in `Interface` in iteration 1 (and only this)

| # | Type(s) | Origin | Why the UV editor needs it |
|---|---|---|---|
| I1 | `IKitbasherUiCommand`, `ITransientKitbasherUiCommand`, `IScopedKitbasherUiCommand`, `ActionEnabledRule`, `Hotkey` | Move from `Core/MenuSystem` (pure move, namespace unchanged) | UvEditor owns its own `OpenUvEditorCommand` instead of the host knowing the window type. |
| I2 | `IKitbashPreviewSession<TDraft>` (`TryReplacePreview(in TDraft)`, `TryCommit()`, `Cancel()`, `IDisposable`) | New; `IKitbashTransformSession` and `IKitbashSelectionSession` are changed to derive from it. Signatures are identical, so the change is source compatible. | One shared preview / commit / cancel contract for all sessions. |
| I3 | `IKitbashMeshEditService`, `KitbashMeshEdit`, `IKitbashMeshEditSession` (= `IKitbashPreviewSession<KitbashMeshEdit>`) | New | Lets UvEditor replace vertex and index arrays of one mesh as one undoable operation, without owning history, GPU refresh or scene-attachment checks. |
| I4 | `IKitbashToolLock`, `IKitbashToolLease` | New | Exclusive modal tool state (section 5). |

Everything else stays in the host in iteration 1.

Deferred on purpose (convert to interfaces later, when a second consumer needs them):

| Candidate in `Interactions` | Why not now |
|---|---|
| `KitbashInteractionContext` → `IKitbashInteractionContext` | UvEditor is a window, not an interaction provider. It reads selection from `SelectionManager` like `VertexDebugger` does. |
| `IKitbashInteraction`, `IKitbashInteractionProvider`, `KitbashOverlayBuilder`, `KitbashSelectionQuery`, `KitbashSelectionDraft` | Depend on overlay and picking types. Large surface, no UV need. |
| `IKitbashTransformSession`, `IKitbashSelectionSession` | Only their base interface (I2) moves now. |
| `ButtonVisibilityRule`, `ToolbarItem`, `MenuAction`, `MenuBarViewModel` | Menu registration stays one hard-coded line in the host (`RegisterUiCommand<OpenUvEditorCommand>()`). Subtool auto-discovery is a later step. |

### 2.3 What the UvEditor project owns

- Window, view models, canvas, texture and RGBA display, `OpenUvEditorCommand`, `AddUvEditor()` DI extension.
- UV topology: logical vertices, UV points per channel, corners.
- UV operations as **pure functions** from arrays to arrays: move, split, merge. They have no MonoGame device, no host and no scene, so they are fully unit-testable.
- It reads the mesh through a snapshot (copy of `VertexArray` / `IndexArray`). It writes only through `IKitbashMeshEditSession`.

### 2.4 What the host keeps

- Applying a `KitbashMeshEdit`: validation, CPU array swap, GPU buffer rebuild, selection clean-up, history entry, undo/redo validation.
- The lock enforcement points.
- Menu registration, DI registration, packaging.

### 2.5 Authority rule (relaxed from v1)

Convention instead of type hiding: **UvEditor never assigns to `MeshObject.VertexArray`, `IndexArray` or calls `Rebuild*` directly.** All writes go through `IKitbashMeshEditSession`. Enforce it with a code-review checklist item and a test that greps the UvEditor assembly for these members (cheap reflection / IL scan, optional).

---

## 3. Key technical facts

- Vertex struct `VertexPositionNormalTextureCustom` has fixed `Position` (Vector4), `TextureCoordinate` (UV0), `TextureCoordinate1` (UV1), blend weights and indices. UV0 and UV1 always exist; the format is not changed.
- `MeshObject.IndexArray` is `ushort[]`. Hard limit is 65,536 vertices per mesh. A split that would exceed it must be rejected before any change.
- One `Rmv2MeshNode` = one mesh = one material. "One mesh at a time" matches the model.
- Viewport vertex selection (`VertexSelectionState.SelectedVertices`) uses physical vertex indices. A seam is already two or more physical vertices.
- `CommandManager.TryRegisterApplied(IRedoableCommand, bool hasChanges)` registers an already-applied preview. `CommandHistoryMismatchException` removes an entry that no longer matches.
- `SceneNode.IsEditable` / `IsSelectable` drive the scene explorer lock icons and `KitbashSceneCreator`. Do not reuse them as the tool lock.
- Build and test with `-p:NuGetAudit=false` (known NU1903 advisory unrelated to this work).

---

## 4. UV model

### 4.1 Concepts

1. **Physical vertex**: one element of `VertexArray`.
2. **Logical vertex** (session only): all physical vertices with bit-identical `Position` (x, y, z) at session open.
3. **UV point** (per channel): an editable point in channel *c*. Initially: physical vertices of the same logical vertex with bit-identical UV*c*. It is assigned an explicit session id and kept across edits.
4. **Corner**: an index buffer slot (`triangle * 3 + k`). UV topology is defined by which corner references which physical vertex, never by coordinates alone.

### 4.2 Operations (pure functions on `(vertices, indices)`)

- **Move**: write the new UV*c* to every physical vertex of the selected UV points. No other attribute changes. The other channel is untouched.
- **Split**: the user selects UV points and a set of corners. For each affected UV point, append a copy of the full physical vertex (all attributes, including the other UV channel), redirect only the selected corners to the copy. Reject if the new vertex count would exceed 65,536 (`ushort` index limit) or no corner is selected.
- **Merge**: choose a target position (default average of the selected UV points, optional active point). Set UV*c* on all involved physical vertices. It does not merge physical vertices and does not move 3D geometry. Reject when fewer than two distinct UV points or on mixed channels.
- Each operation is atomic: it returns a new `(vertices, indices)` or a failure, and never mutates its input.

### 4.3 Selection mapping

- 3D → UV: physical indices → logical vertices → all UV points of the active channel in those logical vertices.
- UV → 3D: UV points → logical vertices → **all** physical indices of those logical vertices (otherwise a seam can tear when the user later moves the 3D selection).
- Only logical identities are compared, never UV or 3D proximity.
- An origin guard prevents echo (UV writes selection, the selection event is ignored by the UV editor).

### 4.4 Save and reopen

Split-but-unmoved UV points are indistinguishable from merged points in the file, so after reopening they merge in the session model. This is visually and functionally identical and is documented as a known limitation. Moved splits persist because the data is in the vertices.

**As implemented.** The session keeps a per-physical-vertex tag (`UvEditorViewModel._pointTags`, passed to `UvTopology.Build`) so that a split point stays separate from its source while the window is open, and a merge gives its points one shared tag. The tags are session-only and are not part of the undo history: after Undo of a split the vertices go back, and after Redo the split vertices are separate again only because the tags of the session are still there. Closing the window drops them. A merge whose result changes no vertex data only updates the tags and adds no undo step.

**Other behaviours worth knowing.**
- Split works on faces whose three UV points are all selected. For each touched point whose corners are not all selected, a physical vertex whose corners are all selected is reused, otherwise a full copy is appended. Nothing to copy is refused (`NothingToSplit`). More than 65,536 vertices is refused (`VertexLimitExceeded`) with no array built.
- Merge moves the points to their average. The pure operation also accepts a target, but the UI has no active point yet.
- After a split the detached side stays selected so a move can follow.
- Measured on 65,535 vertices (`UvLargeMeshCostTests`): topology build about 0.2 s, one preview about 7 ms and about 12 MiB allocated, because the host takes ownership of new arrays for each preview.

---

## 5. Lock (modal tool state)

Required behaviour while the UV editor is open:

- Only one lease at a time; a second request is refused with a user message.
- Selection mode is forced to Vertex and cannot be changed.
- Only the target mesh can be selected; vertex selection in the viewport stays available; camera navigation stays available.
- Native gizmo is suppressed (the host already has `SetNativeGizmoSuppressed` in the interaction host; reuse that mechanism instead of a new one).
- All other mutating Kitbash UI commands and hotkeys are disabled (menu `ActionEnabledRule`, `ActionHotkeyHandler`, scene explorer context menu, drag and drop).
- Undo / redo stays allowed. When history changes the mesh, the UV editor refreshes.
- The lease ends when the window closes, the mesh is removed (`SceneObjectRemovedEvent`) or the scene/editor closes. The lease is `IDisposable`.

Contract sketch:

```csharp
public interface IKitbashToolLock
{
    IKitbashToolLease? TryAcquire(Rmv2MeshNode target, string toolName);
    bool IsLocked { get; }
    string? OwnerName { get; }
    event Action? Changed;
}

public interface IKitbashToolLease : IDisposable
{
    Rmv2MeshNode Target { get; }
    event Action<LeaseEndReason>? Ended;   // UserClosed, TargetRemoved, SceneClosed
}
```

The exact enforcement points are verified in the Phase 0 spike (S5) and implemented in Phase 5.

---

## 6. Contract sketch for the mesh edit service

```csharp
public sealed record KitbashMeshEdit(VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices);

public interface IKitbashMeshEditSession : IKitbashPreviewSession<KitbashMeshEdit> { }

public interface IKitbashMeshEditService
{
    IKitbashMeshEditSession? TryBegin(Rmv2MeshNode mesh, string hintText);
}
```

Behaviour (host implementation `KitbashMeshEditService`):

- `TryBegin` fails for meshes that are not editable, not attached to the scene or have no geometry context.
- `TryReplacePreview` validates (finite values, index range, vertex count ≤ 65,536), swaps the arrays, rebuilds the vertex buffer and, if indices differ, the index buffer. The host takes ownership of the arrays, and the caller must not mutate them afterwards (avoids a clone per mouse move; the caller allocates new arrays per preview).
- `TryCommit` registers one `IRedoableCommand` with `TryRegisterApplied(command, hasChanges)`. The command stores before and after snapshots first (simple and correct). Measure memory in Phase 4 and switch to a delta only if needed.
- `Cancel` / `Dispose` restore the baseline (same approach as `KitbashTransformSession.Cancel`).
- Undo/redo verify that the current mesh equals the expected state (identity of `Geometry` + vertex/index content or topology signature) and throw `CommandHistoryMismatchException` otherwise.
- When the vertex count changes (commit, undo, redo, cancel): remove selected indices ≥ the new vertex count from the current `VertexSelectionState` and clear face/edge selections.
- Shared helpers with `KitbashTransformSession` (`SameVertices`, buffer refresh and recovery) move to an internal static class. **No other refactoring of `KitbashTransformSession`.**

---

## 7. Phases

Every phase ends in a green build (`dotnet build AssetEditor.sln -p:NuGetAudit=false`), green tests for the touched projects, and the user checklist. The next phase does not start until the checklist is accepted.

### Phase 0 — Baseline and spikes (no production code)

Work:

- Record baseline: solution build, `Test.KitbashEditor` pass/skip counts.
- Spike S1: does the RMV2 writer persist `TextureCoordinate1`? Which vertex formats? (UV1 editing is pointless if not saved.)
- Spike S2: which texture slots / shader inputs use UV0 vs UV1 (drives the texture dropdown filter).
- Spike S3: how to get RGBA pixels for a texture: `IScopedResourceLibrary.LoadTexture` returns a MonoGame `Texture2D` (GPU). Test `GetData` on the UI/render thread, or decode the DDS from the pack file instead.
- Spike S4: what happens in the existing code at 65,536 vertices (merge meshes, split).
- Spike S5: read `SelectionManager`, `GizmoComponent`, `ActionHotkeyHandler`, `MenuItemVisabilityRuleEngine`, `SceneExplorerContextMenuHandler` and list every place that must honour the lock.
- Spike S6: how language strings and themes reach a project outside the host (`Language_En.json` in the host, `xmlns:loc="clr-namespace:Shared.Ui.Common;assembly=Shared.Ui"` for external XAML; see `AiDocumentation/plugin-theme-keys.md`).
- Append the findings to this document as section 9.

**User verifies:** findings read and decisions D1–D4 (section 8) confirmed or changed. Baseline numbers noted.

### Phase 1 — `Interface` project and pure moves

Work:

- Create `Editors.KitbasherEditor.Interface`, add to `AssetEditor.sln`, reference from the host with `Private="true"`.
- Move I1 (command contracts and `Hotkey`, `ActionEnabledRule`) with the namespace unchanged.
- Add I2 `IKitbashPreviewSession<TDraft>`; make `IKitbashTransformSession` and `IKitbashSelectionSession` derive from it.
- No behaviour change.

**User verifies:**

1. Solution builds; `Test.KitbashEditor` has the same pass/skip counts as the baseline.
2. `AssetEditor\bin\<cfg>\<tfm>\Plugins\kitbash\` contains `Editors.KitbasherEditor.Interface.dll`.
3. Start the app, open a model in Kitbash. Menus, toolbar, hotkeys and the Vertex Debugger window still work.
4. `git diff` for the host shows only moved files and the base interface change.

### Phase 2 — `UvEditor` shell, command and lock-less window

Work:

- Create `Editors.KitbasherEditor.UvEditor` and `Test.UvEditor`, add to the solution, reference from the host with `Private="true"`.
- `OpenUvEditorCommand : IScopedKitbasherUiCommand` (pattern from `OpenVertexDebuggerCommand`), enabled rule `OneObjectSelected`, single window instance.
- `services.AddUvEditor()` called from `KitbasherPlugin`; one `RegisterUiCommand<OpenUvEditorCommand>()` line in `MenuBarViewModel`.
- Empty modeless window, themed and localized, showing the target mesh name and a read-only counter (physical vertex count, index count).

**User verifies:**

1. The menu entry appears and is disabled unless exactly one mesh is selected.
2. A modeless window opens, the 3D view stays interactive, a second click focuses the existing window.
3. Theme and language switching apply to the window text.
4. A clean build output (delete `bin`/`obj` of the host) still contains the UvEditor DLL under `Plugins\kitbash\`.

### Phase 3 — UV topology and logical vertices (pure, unit tests)

Work (UvEditor only, no host change):

- `UvMeshSnapshot` (copy of the arrays), logical vertex builder (exact position), UV point builder per channel, corner map, selection mapping (section 4.3).
- Window shows the counts: physical, logical, UV0 points, UV1 points, seam count.
- Test matrix: quad, cube (24 physical, 8 logical), cube with a UV seam, mesh with disconnected coincident vertices, degenerate triangles, UV0 ≠ UV1 topology, empty mesh, 65,535 and 65,536 vertices.

**User verifies:** the test list is reviewed and green; open the window on a known cube and a character mesh and check the counts against expectation.

### Phase 4 — Mesh edit service (host)

Work: `IKitbashMeshEditService` (I3), implementation and DI registration in the host, shared internal helpers extracted from `KitbashTransformSession`, tests in `Test.KitbashEditor` (modelled on `KitbashTransactionTests`):

- preview then cancel restores; commit then undo then redo; vertex count increase and decrease; selection clean-up; mismatch after an unrelated edit throws `CommandHistoryMismatchException`; ownership and detached mesh; cap at 65,536.
- All existing `KitbashTransactionTests` still pass.

**User verifies:** the new and old Kitbash tests are green. Gizmo move/rotate/scale with undo/redo behaves exactly as before. (No UV UI yet.)

### Phase 5 — Lock (host)

Work: `IKitbashToolLock` (I4), enforcement points from spike S5, UvEditor acquires the lease on open and releases it on close.

**User verifies (manual matrix):** with the UV window open:

- Disabled: object/face/edge mode, selecting other meshes, gizmo, mesh-mutating menu items and hotkeys, scene explorer drag and delete, a second UV window.
- Still working: vertex selection on the target mesh, camera, undo/redo, window close.
- After close (and after the model is closed with the window open), everything is enabled again and no stale lock remains.

### Phase 6 — Canvas (read-only) and selection sync

Work: UV canvas (pan, zoom, points, edges, seams), box and click selection, channel dropdown (UV0, UV1), two-way selection sync (4.3) with origin guard.

**User verifies:** select vertices in 3D and see the matching UV points. Select UV points and see all matching vertices in 3D (including both sides of a seam). No selection echo or flicker. Switching channel keeps the selection.

### Phase 7 — Texture, channel and RGBA display

Work: texture dropdown from the mesh material (filtered by spike S2), RGBA toggles applied for display only, background grid. The source texture is never modified.

**User verifies:** the dropdown lists the expected textures for a known mesh, each RGBA toggle changes only the display, and the pack file is not marked dirty.

### Phase 8 — Move

Work: drag and numeric entry for selected UV points, live preview via `IKitbashMeshEditSession`, commit on mouse up, Esc cancels, undo/redo through the Kitbash stack.

**User verifies:** the dragged UV is visible on the 3D model while dragging; Esc restores; one drag = one undo step; undo/redo from the UV window and from the main window agree; UV1 is untouched when editing UV0 and vice versa.

### Phase 9 — Split and merge

Work: split by selected corners, merge to the average (and active point), rejection messages, capacity check.

**User verifies:** a split followed by a move detaches the island and leaves 3D geometry unchanged; the other UV channel is unchanged; merge yields one point; undo/redo of both; split at the vertex limit is refused with no change.

### Phase 10 — Integration and acceptance

Work: save and reopen, external undo while the window is open, mesh deleted while open, big mesh performance (per-preview allocation measurement), documentation of the known limitation (4.4), update `AiDocumentation`.

**User verifies (acceptance workflow):** open a real unit model, edit UV0 (move, split, merge), save the pack, reopen it in Kitbash and in the game viewer, confirm the result, confirm undo/redo history before saving, and run the full test suites.

---

## 8. Decisions

| Id | Decision | Default in this plan | Needs your confirmation |
|---|---|---|---|
| D1 | Logical vertex = bit-identical position | Yes | Yes (disjoint shells that touch exactly would be grouped) |
| D2 | UvEditor may read `MeshObject` snapshots but writes only through the edit service | Yes | Yes |
| D3 | Project names `Editors.KitbasherEditor.Interface` / `.UvEditor` and folders | As in 2.1 | Yes (your earlier wording was `KitbashEditor.Interface`) |
| D4 | Edit command stores full before and after snapshots first | Yes | Optional |
| D5 | Subtool menu registration stays hard-coded in the host for now | Yes | No |

---

## 9. Spike findings

- **Edit service.** The session's preview arrays are the live mesh arrays, so in-place tampering cannot be detected, only replaced arrays. The command snapshot is a private clone. `VertexSelectionState.VertexWeights` is sized at creation, so the state is recreated after any vertex count change. `SelectionManager` caches the edge list per `IndexArray` reference (`EnsureEdgeCache`), because an array swap crashed the old cache. Whole-mesh snapshots cost about 116 bytes per vertex (D4, measure in Phase 10). Hard limit is 65,536 vertices (`ushort` indices).
- **Lock enforcement points (S5).**
  - `CommandManager.TryLock(allow)`: `ExecuteCommand` drops refused commands, undo stops at the history floor, redo from before the lock is set aside and restored on release only if the history is back at the floor. `TryRegisterApplied` is not filtered, so the edit service still commits.
  - `SelectionManager.SetStateGate`: the scene explorer tree calls `SetState` directly, and undo replays call it too.
  - `GizmoComponent.SetToolLocked`: the existing suppression only works while input routing is active.
  - Menus: `MenuAction.LockOverride`. `TriggerAction` is deliberately not gated because `MenuBarViewModel.OnSelectionChanged` triggers the mode actions to sync buttons. Gating is in `KitbasherMenuItem.TriggerInternal`, the rule engine and the hotkey handler.
  - Scene explorer: tree disabled and context menu cleared while locked.
  - Allowed while locked: Undo, vertex mode, focus and reset camera, render settings, view selected, UV editor (enabled so a second click focuses the window).
  - The lease ends on mesh removal and on scene close, and the UV window closes itself.

---

## 10. Out of scope in iteration 1

- Moving other subtools or converting the remaining `Interactions` types.
- Multi-mesh UV editing, UV unwrapping, packing, projection, brush tools.
- A persisted logical vertex id or sidecar metadata.
- A generic subtool registry, factory or auto-discovery.
