# PR #437 — Second Code Review

**Pull request:** [donkeyProgramming/TheAssetEditor#437](https://github.com/donkeyProgramming/TheAssetEditor/pull/437)  
**Review outcome:** Request changes  
**Review scope:** Re-check of the three remediation items from the previous review, plus the previously identified split-persistence issue and surrounding architecture.

> This document records the findings from a static review of the current PR source. The test suite was not independently executed as part of this review. At the time of review, the GitHub Checks page did not provide a confirmed successful run.

## 1. Executive summary

The current implementation still appears to contain the three previously reported problems:

1. Logical vertices are inferred solely from bit-identical positions.
2. UV merge aligns coordinates but does not weld UV topology across different logical 3D vertices.
3. Viewport selection can invalidate existing redo history while the UV tool lock is active.

The previously reported split-persistence issue also remains: split tags are stored in session-local memory and are cleared when the UV editor is reopened. A split that has not been followed by moving the resulting UV points can therefore collapse when topology is rebuilt.

The recommendation is to retain the existing project structure and most of the implementation, but request changes until these correctness issues have been fixed and covered by regression tests.

---

## 2. P1 — Logical vertices are inferred solely from identical positions

**Status: Not fixed**  
**Area:** UV topology, selection synchronization, split/merge correctness  
**File:** `UvEditor/Topology/UvTopology.cs`

### Observed implementation

The current topology builder groups physical mesh vertices using only the bit patterns of their XYZ positions. The grouping key is effectively:

```csharp
(
    BitConverter.SingleToInt32Bits(position.X),
    BitConverter.SingleToInt32Bits(position.Y),
    BitConverter.SingleToInt32Bits(position.Z)
)
```

It does not consider connectivity, normals, material boundaries, skinning information or other evidence that might distinguish unrelated physical vertices.

### Why this is a problem

Two unrelated physical vertices can occupy exactly the same position. Examples include:

- Disconnected mesh components that touch at the same coordinates.
- Overlapping or duplicated geometry.
- Hard-normal boundaries.
- Game meshes that intentionally contain coincident vertex records.

The current implementation can incorrectly treat these as one logical vertex. Consequences include:

- Selecting one 3D vertex selecting UV points belonging to unrelated geometry.
- UV-to-3D selection selecting unrelated vertices.
- Split or merge operations affecting more geometry than the user intended.

### Required behaviour

Logical identity must not be inferred solely from position equality.

The implementation should investigate a more reliable identity strategy. A recommended direction is:

1. Preserve explicit logical identity for physical vertex copies created by the UV editor.
2. Reconstruct initial logical relationships using mesh connectivity and a documented policy for coincident vertices.
3. Keep disconnected, coincident vertices independent unless there is sufficient evidence that they represent the same logical vertex.
4. Document ambiguous cases where the source mesh format does not contain explicit vertex provenance.

Position equality may be used as one signal, but it must not be the sole definition of logical identity.

### Required regression tests

- Connected duplicated physical vertices representing a UV seam should synchronize as one logical vertex.
- Two disconnected triangles with bit-identical XYZ positions should remain independently selectable.
- Coincident vertices with different normals should be tested and should not be merged solely because their positions match.
- Splitting one component must not affect another coincident component.
- Selecting a logical vertex must select only the UV points belonging to that logical vertex.

### Acceptance criteria

- Disconnected coincident geometry is not accidentally joined by the logical-vertex model.
- Existing seam behaviour still works.
- UV split and selection behaviour use the same logical-identity rules.
- Tests cover both valid seam duplicates and unrelated coincident vertices.

---

## 3. P2 — Merge does not weld UV vertices across different 3D vertices

**Status: Not fixed**  
**Area:** UV topology and merge semantics  
**Files:**
- `UvEditor/Operations/UvOperations.cs`
- `UvEditor/Topology/UvTopology.cs`

### Observed implementation

The current merge operation calculates an average UV coordinate and writes that coordinate into the physical vertex records associated with the selected UV points. The index buffer remains unchanged.

The topology model also associates each UV point with exactly one logical 3D vertex. Its grouping key includes the logical vertex and UV coordinate. Therefore, two points with identical UV coordinates but different logical vertex identities remain separate UV points.

This is effectively a stack/align operation, not a true UV weld.

### Why this is a problem

The agreed behaviour allows UV vertices to be merged independently of 3D geometry. A merged UV point must be able to represent multiple logical 3D vertices without physically merging those 3D vertices.

The current single-logical-vertex association cannot represent this relationship.

### Required data-model behaviour

The topology model must support a many-to-many relationship:

```text
Before:

UV Point A -> Logical Vertex 100
UV Point B -> Logical Vertex 200

After weld:

UV Point C -> Logical Vertex 100
           -> Logical Vertex 200
```

The physical 3D vertices must remain separate. A UV weld must not merge, move or otherwise alter their 3D geometry.

### Clarify operation semantics

The implementation should distinguish two operations:

- **Stack / Align:** Move multiple UV points to the same UV coordinate while retaining independent UV topology.
- **Weld / Merge:** Combine UV topology so the resulting UV point is associated with all logical 3D vertices represented by the merged points.

The UI should use wording consistent with the implemented behaviour. Do not label an alignment operation as a topology weld.

### Required regression tests

1. Merge two UV points belonging to different logical 3D vertices.
2. Verify that both physical 3D positions remain unchanged.
3. Verify that the result is one UV topology point, not two coincident independent points.
4. Select the resulting UV point and verify that both associated 3D vertices are selected.
5. Undo the merge and verify that the original UV topology and associations are restored.
6. Redo the merge and verify that the merged topology is restored exactly.
7. Verify that unrelated UV channels are unchanged.
8. Verify that merging points does not modify triangle geometry or merge physical mesh vertices.

### Acceptance criteria

- One UV point can represent multiple logical 3D vertices.
- Selection synchronization handles all associated logical vertices.
- UV merge does not alter 3D geometry.
- Stack/align and topology weld have explicitly distinct semantics.
- Undo/redo restores the exact topology and associations.

---

## 4. P2 — Viewport selection can discard existing redo history

**Status: Not fixed**  
**Area:** Command history and tool-lock integration  
**Files:**
- `KitbasherEditor/Interactions/KitbashToolLock.cs`
- `Shared.Core/Events/CommandManager.cs`

### Observed implementation

The tool lock allows `VertexSelectionCommand` while the UV editor is open:

```csharp
var history = _commands.TryLock(
    command => command is VertexSelectionCommand);
```

This is necessary because viewport vertex selection remains available while the UV editor is active.

However, `VertexSelectionCommand` is still an undoable command, even though it reports `IsMutation = false`.

The current `CommandManager.ExecuteCommand()` clears the redo stack after a successfully executed command, before considering whether the command should be added to the undo stack:

```csharp
_redo.Clear();

if (isUndoable)
{
    _commands.Push(command);
}
```

The `IsMutation` property is not used to protect redo history. The tool lock's `Unlock()` logic only restores the saved redo history when the command stack has returned to its original floor.

### Reproduction scenario

1. Perform a normal mesh edit.
2. Undo it, creating an available redo operation.
3. Open the UV editor.
4. Select a vertex in the 3D viewport.
5. Close the UV editor.
6. Attempt to redo the original mesh edit.

The viewport selection can have cleared the redo history, so the original redo operation is no longer available.

### Required behaviour

Selection changes made while the UV editor is active must not invalidate document redo history or pollute the mesh-edit undo stack.

Genuine UV edits must continue to participate in normal document undo/redo behaviour. A committed UV edit should invalidate an older redo branch in the normal way.

### Recommended implementation direction

Introduce an explicit distinction between:

- Document mutations that should affect undo/redo history.
- History-neutral state changes such as viewport selection while a subtool is active.

Do not assume that passing `isUndoable: false` is sufficient. In the current implementation, `_redo.Clear()` occurs before the `isUndoable` check.

The command manager should make the history policy explicit and test it independently. Avoid brittle fixes based only on command-stack counts if a clear command classification or execution policy can solve the problem more directly.

### Required regression tests

1. Execute a mesh edit and undo it, leaving a redo operation available.
2. Acquire the UV tool lease.
3. Change viewport vertex selection through the normal command path.
4. Release the UV tool lease.
5. Verify that the original redo operation is still available.
6. Redo the operation and verify the expected mesh state.
7. Verify that viewport selection does not appear as a mesh-edit undo entry.
8. Verify that a committed UV edit still invalidates the previous redo branch as expected.
9. Verify that cancelling a UV preview does not change undo or redo history.
10. Verify that denied commands during the tool lease do not alter history.

### Acceptance criteria

- Allowed viewport selection does not clear existing redo history.
- Selection commands do not pollute document-edit undo history while the tool is active.
- Committed UV edits use the normal Kitbash history.
- Cancelled previews do not create history entries.
- Existing command-manager behaviour outside the tool lease remains unchanged.

---

## 5. P1 — UV split identity is lost when the editor is reopened

**Status: Still outstanding from the previous review**  
**Area:** UV topology persistence  
**Files:**
- `UvEditor/Presentation/UvEditorViewModel.cs`
- `UvEditor/Topology/UvTopologyMemory.cs` (previously `UvPointTagMemory.cs`)

### Observed implementation

Split tags are held in session-local in-memory state. The tag memory is cleared when a target mesh is opened. Closing and reopening the UV editor creates a new view model and therefore a new tag-memory instance.

A split that has not subsequently moved its UV coordinates can be grouped back into one UV point when the topology is rebuilt without those tags.

The existing save/reopen integration test moves the detached UV coordinates after splitting, which means the points remain distinguishable by their different UV coordinates. It does not test persistence of a split where the detached coordinates remain identical.

### Required behaviour

A successful UV split must remain represented as an independent UV topology relationship after closing and reopening the UV editor, even when the resulting UV coordinates are identical.

The implementation must provide an explicit persistence or reconstruction strategy. It must not depend on the user moving the newly split points to preserve the split.

The strategy must not change the existing mesh vertex declaration or vertex format.

### Required regression test

```text
Open mesh
  -> Split selected face
  -> Do not move the resulting UV points
  -> Close UV editor
  -> Reopen UV editor
  -> Verify the split remains independent
```

Also test a full save/reload cycle if the chosen persistence strategy is expected to survive saving the mesh, not merely closing and reopening the tool in the same process.

### Acceptance criteria

- Split identity is not dependent on session-local memory alone.
- An unmoved split remains independent after reopening the UV editor.
- Save/reload preserves the split if the supported file or host metadata mechanism is intended to persist it.
- The existing vertex declaration and vertex format remain unchanged.

---

## 6. Additional usability issue — Restore selection mode on close

**Priority:** P3  
**Area:** Tool lifecycle  
**File:** `KitbasherEditor/Interactions/KitbashToolLock.cs`

The current tool-lock release path switches to object selection mode and discards the prior vertex selection instead of restoring the user's previous selection mode/state.

The original design called for restoring the previous state when the UV editor closes, provided the previous target is still valid.

### Recommendation

Capture the previous selection mode and relevant selection state when acquiring the lease. Restore it on normal release if the prior target still exists. Handle exceptional shutdown or target removal safely, without restoring stale references.

### Test

- Open the UV editor from a non-default selection mode.
- Close the UV editor normally.
- Verify the prior selection mode is restored.
- Verify safe fallback behaviour when the original target has been removed.

This is a usability improvement and is not as important as the topology and history issues above.

---

## 7. Architecture observations

The current project separation is a useful foundation and should be retained. The following coupling remains:

- `Editors.KitbasherEditor.Interface` targets `net10.0-windows` and enables WPF.
- It references `GameWorld.Core` and `Shared.Core`.
- The tool-lock contract exposes `Rmv2MeshNode`.
- `KitbashMeshEdit` exposes `VertexPositionNormalTextureCustom[]`.

This means the Interface project is still a Kitbash-specific integration contract rather than a fully implementation-independent mesh-tool API.

This is not a blocker for the current PR. Avoid rewriting the architecture solely to remove this coupling now. Before introducing another subtool, evaluate whether a neutral mesh reference and read-only mesh access abstraction would allow the new tool to avoid depending on concrete GameWorld mesh types.

---

## 8. Recommended implementation order

1. **Fix logical vertex identity.** This underpins UV selection, split and merge semantics.
2. **Fix UV topology representation and weld semantics.** Support multiple logical 3D vertex associations per UV point, and distinguish stack/align from weld.
3. **Fix split persistence.** Ensure split identity survives reopening even when coordinates remain identical.
4. **Fix command-history policy.** Make viewport selection history-neutral while preserving normal history behaviour for committed UV edits.
5. **Add the regression tests** described in each section and run the relevant test projects.
6. **Restore selection state on close** as a follow-up usability improvement.

The coding agent should avoid adding special cases to individual UI handlers to compensate for incorrect topology or history models. Correct the underlying abstractions and then verify the complete user workflows.

---

## 9. Required verification report from the coding agent

When implementation is complete, report:

1. The logical vertex identity strategy and its limitations for source meshes without explicit provenance.
2. How a UV point can represent multiple logical 3D vertices after a weld.
3. The distinction between stack/align and topology weld in code and UI.
4. How split identity survives closing/reopening and, where applicable, saving/reloading.
5. How selection commands avoid invalidating redo history while committed UV edits still participate in normal undo/redo.
6. The exact regression tests added for each finding.
7. The test projects and commands executed, with pass/fail results.
8. Any remaining limitations or unsupported mesh cases.

## 10. Definition of done

The remediation is complete when:

- [ ] Unrelated coincident vertices remain distinct logical vertices.
- [ ] Connected seam duplicates retain the intended shared logical identity.
- [ ] A UV point can be associated with multiple logical 3D vertices.
- [ ] Stack/align and weld have distinct, documented behaviour.
- [ ] UV weld does not physically merge or move 3D vertices.
- [ ] Split identity survives closing and reopening the UV editor without requiring UV movement.
- [ ] Viewport selection during the tool lease preserves existing redo history.
- [ ] Committed UV edits still participate correctly in undo/redo.
- [ ] Cancelled preview operations leave mesh state and history unchanged.
- [ ] Regression tests cover all the scenarios above.
- [ ] Relevant test suites pass.
- [ ] The existing vertex declaration and vertex format have not been changed.

**Review recommendation:** Request changes until the P1/P2 correctness issues have been resolved and covered by automated regression tests.
