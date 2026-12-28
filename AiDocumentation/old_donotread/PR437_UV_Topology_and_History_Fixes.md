# PR #437 — UV Topology and Undo/Redo Remediation Specification

## Purpose

This document isolates three issues identified during the review of [PR #437](https://github.com/donkeyProgramming/TheAssetEditor/pull/437). It is intended to be handed directly to a coding agent for investigation, implementation and verification.

The three required work items are:

1. **P1 — Logical vertices are inferred solely from identical positions.**
2. **P2 — Merge does not actually weld UV vertices across 3D vertices.**
3. **P2 — Viewport selection can discard existing redo history while the UV editor is open.**

The agent must inspect the current checked-out implementation before changing it. File names and implementation details may have changed since the review. Trace the actual call paths and update this document's proposed locations if the code has moved.

The goal is to correct the underlying data and history semantics, not to add UI workarounds that hide the defects.

---

# 1. P1 — Logical vertices are inferred solely from identical positions

## 1.1 Observed problem

The reviewed implementation builds logical vertex groups by using the exact bit patterns of the physical vertex XYZ positions as the grouping key.

Conceptually, the current approach is equivalent to:

```csharp
key = (
    BitConverter.SingleToInt32Bits(position.X),
    BitConverter.SingleToInt32Bits(position.Y),
    BitConverter.SingleToInt32Bits(position.Z));
```

Every physical mesh vertex with the same key is treated as the same logical 3D vertex.

This is not a safe identity rule. Different mesh vertices can occupy exactly the same position without representing the same logical vertex. Examples include:

- Separate, disconnected components that happen to touch or overlap.
- Duplicated geometry.
- Hard-normal boundaries.
- Material or submesh boundaries.
- Vertices intentionally duplicated by the source asset format.
- Distinct objects or shells represented inside one mesh node.

The resulting false associations can cause selecting one vertex in the 3D viewport to select UV points belonging to unrelated geometry. It can also make UV split/merge operations affect the wrong topology.

Position equality is useful evidence when reconstructing identity, but it is not proof of identity.

## 1.2 Required behaviour

The system must distinguish:

- **Physical mesh vertex:** one record in the existing vertex buffer.
- **Logical 3D vertex:** a set of physical records known to represent the same logical vertex for UV/selection purposes.
- **UV vertex:** one independently editable point in UV space.
- **Face corner:** a particular triangle-corner use of a physical/logical vertex.

The following invariants must hold:

1. UV splitting may create additional physical mesh vertex records, but those records must retain the original logical vertex identity.
2. Two unrelated physical vertices must not become the same logical vertex merely because their XYZ bit patterns match.
3. UV selection must resolve to the correct logical vertices, not every vertex at the same coordinate.
4. UV split/merge operations must use explicit topology/corner associations rather than broad position-based grouping.
5. The existing mesh vertex format and vertex declaration must not be changed to solve this problem.

## 1.3 Investigation required before implementation

Trace the source mesh representation and determine what information is available to establish vertex identity:

- Triangle/index connectivity.
- Physical vertex indices.
- Existing duplicate-vertex relationships, if any.
- Vertex attributes other than position, including normals, tangents, skinning and custom attributes.
- Mesh/submesh/material boundaries.
- Import-time source identity or metadata, if available.
- Existing serialization constraints.

Do not assume that matching normals, matching attributes or shared position alone proves logical identity. These may be useful disambiguation signals, but the policy must be explicit and tested.

The agent must document the cases that cannot be disambiguated from the source representation. If the source format does not preserve enough information to know whether two coincident physical vertices were originally one logical vertex or two, do not silently guess. Prefer keeping them independent unless a reliable relationship can be established.

## 1.4 Recommended implementation direction

Use explicit logical identity for duplicates created by the UV editor itself.

For a physical vertex duplicated during a UV split:

- Create a new physical vertex record by copying the complete existing vertex record.
- Preserve the source logical vertex identity for the new record.
- Preserve the identity association through subsequent operations in the active editing session.
- Do not infer this relationship again from position after the split.

For the initial mesh topology, create logical groups using a documented reconstruction policy based on available topology and source information. Avoid globally grouping all vertices by exact position.

Possible implementation mechanisms include:

- A host-managed logical-vertex mapping associated with the mesh editing state.
- Persistent sidecar metadata, if required and compatible with the asset workflow.
- Deterministic reconstruction from stable source topology, where that topology is sufficient.

The chosen implementation must not require changing the existing vertex declaration or adding fields to `VertexPositionNormalTextureCustom`.

If identity metadata is session-only, document which relationships cannot survive closing/reopening and verify whether this limitation is acceptable. Do not claim persistence unless it is implemented and tested.

## 1.5 Required regression tests

Add tests at the lowest practical layer (topology builder / logical vertex mapping), plus an integration test where appropriate.

### Test 1.5.1 — UV seam duplicates map to one logical vertex

**Arrange**

- Create two connected triangles that share the same geometric vertex.
- Represent the shared vertex as two physical records, as can happen at a UV seam.
- Provide sufficient topology/source information to establish that they represent the same logical vertex.

**Act**

- Build the UV topology and logical vertex mapping.
- Select the logical vertex through the 3D selection bridge.

**Assert**

- Both associated UV points are selected.
- The topology has not incorrectly merged their separate UV coordinates.
- The physical records remain distinct where required by the UV seam.

### Test 1.5.2 — Disconnected coincident vertices remain independent

**Arrange**

- Create two disconnected triangles or mesh components.
- Give one vertex in each triangle exactly identical XYZ float bit patterns.
- Ensure there is no source identity or connectivity relationship stating that they are the same logical vertex.

**Act**

- Build the logical vertex mapping.
- Select the vertex from the first component.

**Assert**

- The vertex from the second component is not selected.
- UV points belonging exclusively to the second component are not selected.
- The two vertices have distinct logical identities.

### Test 1.5.3 — Coincident vertices with different normals remain independent

**Arrange**

- Create coincident physical vertices with different normal values and separate face usage.

**Act**

- Build the logical mapping and synchronise selection.

**Assert**

- The vertices remain independent unless an explicit source relationship establishes otherwise.
- Selecting one does not select the other's UV points.

This test is a guard against replacing position-only grouping with another equally broad attribute heuristic.

### Test 1.5.4 — Split duplicates retain logical identity

**Arrange**

- Create a mesh with one logical vertex shared by multiple face corners.

**Act**

- Split a subset of the relevant face corners, causing physical vertex duplication.

**Assert**

- New physical records retain the original logical vertex identity.
- Selecting the original 3D logical vertex selects all corresponding UV points, including the newly split point.
- Unrelated coincident vertices remain independent.

### Test 1.5.5 — Logical identity survives undo and redo

**Arrange**

- Create a mesh with a known logical vertex mapping.

**Act**

- Split a UV point.
- Commit the operation.
- Undo, then redo.

**Assert**

- Physical vertex records, indices and logical identity relationships are restored exactly at each state.
- Selection mapping is correct after redo.

### Test 1.5.6 — No vertex format changes

**Arrange**

- Use representative supported mesh vertex formats.

**Act**

- Perform UV split and rebuild the topology.

**Assert**

- Existing vertex declarations and strides are unchanged.
- All non-UV attributes on copied records are preserved.

---

# 2. P2 — Merge does not actually weld UV vertices across 3D vertices

## 2.1 Observed problem

The reviewed `UvOperations.Merge()` implementation:

1. Calculates a common/average UV coordinate for selected UV points.
2. Assigns that coordinate to the relevant physical vertex UV values.
3. Leaves the mesh index buffer unchanged.
4. Does not combine the UV topology identities.

The selected UV points can therefore occupy the same numerical position while remaining independent UV points.

The operation behaves as **stack/align**, not as a true UV weld.

The current topology model also assumes one logical 3D vertex per UV point. That prevents a welded UV point from representing several distinct logical 3D vertices.

This conflicts with the required behaviour:

- UV vertices must be mergeable independently of 3D geometry.
- Merging UV points must not merge or move the underlying 3D vertices.
- Selecting a merged UV point must select every associated 3D logical vertex.

## 2.2 Required semantic distinction

The implementation must distinguish two separate operations. Do not call both of them “Merge”.

### Stack / Align

Moves multiple UV points to the same UV coordinate but preserves their independent topology and identity.

Expected behaviour:

- UV point identities remain separate.
- Face-corner associations remain unchanged.
- Selection of one point does not automatically select the other points merely because they share coordinates.
- No 3D vertex or index connectivity is changed.

### Weld / Merge

Combines multiple UV topology points into one UV point, even when those points belong to different logical 3D vertices.

Expected behaviour:

- One resulting UV point represents the union of the selected face corners.
- The resulting UV point retains associations with every logical 3D vertex represented by those corners.
- The underlying 3D positions and logical 3D vertex identities are unchanged.
- The physical mesh index buffer must only change if required by the underlying UV storage representation; do not physically merge unrelated 3D vertices just to weld their UVs.
- Selecting the welded UV point selects the union of all associated logical 3D vertices.
- Undo restores the exact previous UV topology and associations.

The UI may expose these as separate actions (for example, **Stack** and **Weld**) or use a clear interaction that makes the distinction unambiguous. The data and operation layers must distinguish them regardless of the UI design.

## 2.3 Required data model changes

The UV topology representation must support a many-to-many relationship between UV points and logical 3D vertices.

A UV point must be able to reference:

- Multiple face corners.
- Multiple logical 3D vertices.

A logical 3D vertex may still reference multiple UV points because UV seams remain possible.

Conceptually:

```text
Welded UV point U
    ├── Face corner A -> Logical 3D vertex 100
    ├── Face corner B -> Logical 3D vertex 100
    ├── Face corner C -> Logical 3D vertex 200
    └── Face corner D -> Logical 3D vertex 300

Selecting U selects logical vertices 100, 200 and 300.
```

The face-corner-to-UV-point relationship should be authoritative. Do not derive weld relationships from equal UV coordinates alone.

## 2.4 Required operation behaviour

A weld operation must:

1. Validate that at least two distinct UV points are selected.
2. Resolve every selected point to its associated face corners.
3. Compute the resulting UV coordinate according to an explicit policy.
4. Redirect all affected face-corner associations to the resulting UV point in the UV topology model.
5. Preserve each face corner's original logical 3D vertex association.
6. Preserve all underlying 3D positions and unrelated mesh attributes.
7. Return a result describing the resulting UV point and affected corners/logical vertices.
8. Be fully undoable and redoable.

For the initial coordinate policy, use the arithmetic average of the selected UV coordinates unless the current UI already establishes a different documented policy. Keep the coordinate policy separate from the topology-weld semantics.

Do not physically merge different 3D mesh vertices merely because their UVs are welded.

## 2.5 Required regression tests

### Test 2.5.1 — Stack does not weld topology

**Arrange**

- Create two UV points belonging to different logical 3D vertices and different face corners.

**Act**

- Stack/align the points to the same UV coordinate.

**Assert**

- Their numerical UV positions are equal.
- Their UV identities remain distinct.
- Their face-corner associations remain separate.
- Selecting one does not implicitly select the other logical 3D vertex.

### Test 2.5.2 — Weld UV points belonging to different logical 3D vertices

**Arrange**

- Create two or more UV points belonging to different logical 3D vertices.
- Ensure their 3D positions differ.

**Act**

- Weld the selected UV points.

**Assert**

- One resulting UV point represents all affected face corners.
- The resulting UV point references all associated logical 3D vertices.
- The logical 3D vertices remain distinct.
- Their 3D positions are unchanged.
- No unrelated physical mesh vertices are merged.

### Test 2.5.3 — Selection of welded UV point selects all associated 3D vertices

**Arrange**

- Use the welded result from Test 2.5.2.

**Act**

- Select the resulting UV point.

**Assert**

- The 3D selection contains the union of all associated logical 3D vertices.
- No unrelated logical vertices are selected.

### Test 2.5.4 — 3D selection resolves to welded UV point

**Arrange**

- Create a welded UV point associated with logical 3D vertices A and B.

**Act**

- Select only logical 3D vertex A in the 3D viewport.

**Assert**

- The welded UV point is selected.

Repeat with B. The same UV point must be selected.

### Test 2.5.5 — Weld is independent of 3D geometry

**Arrange**

- Create UV points associated with different physical mesh vertices and different XYZ positions.

**Act**

- Weld the UV points.

**Assert**

- No XYZ coordinates change.
- No normals, tangents, skinning data or other non-UV vertex attributes change.
- Mesh triangle connectivity and 3D geometry remain unchanged.

### Test 2.5.6 — Weld and stack undo/redo

**Arrange**

- Create several independently selectable UV points.

**Act**

- Stack points, commit, undo and redo.
- Then weld points, commit, undo and redo.

**Assert**

- Stack restores and reapplies coordinate changes without changing topology.
- Weld restores and reapplies UV identities and face-corner associations exactly.
- Selection mappings remain correct after each transition.

### Test 2.5.7 — Invalid weld requests fail atomically

Cover:

- Fewer than two distinct selected UV points.
- Duplicate IDs in the request.
- Unknown/stale UV point IDs.
- A request containing points from different meshes or channels, if those can reach the API.
- Non-finite UV coordinates.

**Assert**

- The operation fails with a useful result/error.
- No partial topology or mesh changes occur.
- The transaction remains cancellable and the mesh is unchanged.

---

# 3. P2 — Viewport selection can discard existing redo history

## 3.1 Observed problem

The tool lock permits `VertexSelectionCommand` so that users can continue selecting vertices in the 3D viewport while the UV editor is open.

The selection command is undoable and is pushed onto the normal command undo stack, even though it does not mutate mesh/document data.

The reviewed `CommandManager.Unlock()` logic preserves the original redo history only when the undo stack count has returned to its original floor. A viewport selection performed during the tool lease adds a command to the undo stack. When the lease closes, the history state is therefore treated as changed and the previously available redo stack can be discarded.

This is incorrect because selecting a vertex is allowed while the UV editor is active and should not invalidate a redo operation for an unrelated mesh edit.

## 3.2 Reproduction scenario

1. Perform a normal mesh edit that creates an undo entry.
2. Undo that edit, leaving a redo operation available.
3. Open the UV editor for a mesh.
4. Select a vertex in the 3D viewport. This must remain permitted.
5. Close the UV editor.
6. Attempt to redo the original mesh edit.

**Expected:** The original redo operation remains available and restores the mesh edit.

**Observed in the reviewed implementation:** The selection command can cause the saved redo history to be discarded when the tool lock is released.

## 3.3 Required behaviour

The system must distinguish document/mesh mutations from selection-only state changes when preserving undo/redo history across a tool lease.

The implementation must ensure:

- Viewport vertex selection remains available while the UV editor is open.
- Selection changes do not invalidate redo history for prior mesh/document edits.
- UV edits are still recorded in the normal Kitbash undo/redo history.
- A genuine mesh mutation must invalidate redo history according to the existing command-manager semantics.
- Undo/redo invoked during the tool session must respect the tool lock and the intended UV editing history behaviour.
- Releasing the tool lease must restore a valid history state without silently dropping user work.

Do not fix this by disabling viewport selection. That would violate a core requirement of the UV editor.

## 3.4 Investigation required

Inspect:

- `CommandManager.ExecuteCommand()` and how commands enter undo history.
- `VertexSelectionCommand` and its mutation/undo semantics.
- Tool-lock acquisition and release behaviour.
- How the undo floor and saved redo stack are captured/restored.
- Whether other non-document commands are permitted during a tool lease.
- Whether selection is already maintained independently elsewhere in Kitbash.

Determine whether the cleanest fix is to:

1. Keep selection-only commands out of document mutation history; or
2. Maintain separate history semantics for transient selection state; or
3. Make the lock's history preservation logic aware of non-mutating commands without breaking normal command ordering.

Prefer the smallest change that is correct for all command types, not a special-case workaround that only recognises one exact selection command if the architecture has a broader command classification mechanism.

Be careful: `IsMutation == false` does not automatically mean a command is non-undoable or irrelevant to all user history. Confirm the intended semantics of each affected command before changing the manager.

## 3.5 Required regression tests

### Test 3.5.1 — Viewport selection preserves pre-existing redo history

**Arrange**

- Execute a normal mesh mutation command.
- Undo it.
- Verify that redo is available.

**Act**

- Acquire the UV tool lease.
- Execute one or more allowed viewport vertex selection commands.
- Release the lease.

**Assert**

- Redo remains available.
- Redo executes successfully.
- The original mesh mutation is restored correctly.
- Selection activity has not changed the mesh mutation history.

This is the mandatory regression test for the reported defect.

### Test 3.5.2 — Repeated selection changes preserve redo history

**Arrange**

- Create a redoable mesh edit.

**Act**

- Open the UV editor.
- Perform multiple vertex selections and deselections in the viewport.
- Close the UV editor.

**Assert**

- The redo operation remains available and correct.

### Test 3.5.3 — UV edit still participates in undo/redo

**Arrange**

- Open the UV editor.

**Act**

- Move UV vertices and commit the transaction.
- Undo and redo through the normal Kitbash history.

**Assert**

- The UV edit is undone and redone correctly.
- UV topology and selection mappings remain valid.
- The fix for selection history has not excluded UV edits from document history.

### Test 3.5.4 — Genuine mutation invalidates redo as normal

**Arrange**

- Execute a mesh edit and undo it, creating redo history.

**Act**

- Execute a genuine document/mesh mutation through an allowed normal workflow outside the UV lock, or through the appropriate host test seam.

**Assert**

- Redo history is invalidated according to the existing CommandManager contract.
- The fix does not preserve redo across real conflicting edits.

### Test 3.5.5 — Lock release after cancellation preserves history

**Arrange**

- Create a redoable mesh edit.

**Act**

- Open the UV editor.
- Perform viewport selection.
- Begin a UV transaction and cancel it.
- Close the UV editor.

**Assert**

- The original redo entry remains available.
- The cancelled UV transaction created no committed history entry.
- The mesh is unchanged by the cancelled transaction.

### Test 3.5.6 — Exceptional lease termination preserves valid history

**Arrange**

- Create redo history.

**Act**

- Open the UV editor and make allowed selection changes.
- Terminate the target mesh/session or close the host through the test lifecycle path.

**Assert**

- The tool lease is released.
- No stale lock remains.
- Existing redo history is not discarded merely because of selection-only commands.
- No invalid command or history state is left behind.

---

# 4. Cross-cutting requirements and constraints

The agent must preserve the following architectural and implementation constraints while fixing the issues.

## 4.1 Mesh and vertex format constraints

- Do not change the existing mesh vertex struct or vertex declaration.
- Do not add UV-specific identity fields to the physical vertex format.
- Do not merge or move 3D vertices as a side effect of UV weld/stack operations.
- A UV split may duplicate a complete physical vertex record and redirect affected triangle indices, preserving all non-UV attributes.
- Preserve all supported UV channels when duplicating a vertex record; only the selected channel may be edited by a channel-specific operation.
- Respect the existing index type and vertex-count limits. Reject operations before mutation if they would exceed limits.

## 4.2 Ownership and project boundaries

- `Kitbash` remains the authority for physical mesh storage, index buffers, logical vertex identity mapping, actual mesh mutation and undo/redo history.
- `KitbasherTool.Interface` contains shared contracts and data types, not concrete mesh implementation.
- `Kitbash.UvEditor` coordinates UV interaction and presentation; it must not directly mutate host-owned vertex/index arrays.
- UV topology operations should remain independently testable without WPF or a running editor.
- Do not expose new concrete Kitbash mesh internals merely to implement these fixes.

## 4.3 Transaction constraints

- A drag gesture is one transaction and one undo entry.
- Preview updates must not create one history entry per mouse event.
- Cancel must restore all affected UV coordinates, UV topology associations, vertex records and indices.
- Commit must create one valid undoable operation.
- Undo/redo must restore both physical mesh data and logical UV topology metadata.
- Invalid operations must fail atomically; no partial mutation is allowed.

## 4.4 Selection constraints

- Selection synchronization must use logical vertex identities and face-corner/UV topology associations, not coordinate equality.
- Selecting a 3D logical vertex selects every UV point associated with it in the active channel.
- Selecting a UV point selects the union of all logical 3D vertices associated with it.
- Selection-origin handling must prevent event feedback loops.
- A selection-only action must not corrupt or invalidate document redo history.

## 4.5 Persistence constraints

- Do not claim UV topology identity survives save/reopen unless a test proves it.
- If persistent metadata is introduced, document where it is stored, how it is versioned, and what happens when metadata is missing or stale.
- If the source asset cannot unambiguously distinguish originally shared vertices from coincident unrelated vertices, document the limitation and use a conservative policy.
- Test both a split whose UV coordinates remain identical and a split whose UV coordinates are moved apart.

---

# 5. Suggested implementation sequence

The coding agent should work in small, verifiable steps. Do not implement all three changes in one large refactor.

## Step 1 — Reproduce and characterise current behaviour

1. Locate the current UV topology builder and logical vertex grouping.
2. Locate split, merge/stack operations and face-corner mappings.
3. Locate UV selection-to-3D selection mapping.
4. Locate command history lock, acquire/release and `VertexSelectionCommand` execution paths.
5. Add or write focused failing tests for the three defects before changing production code.

**Verification gate:** The new tests must reproduce the current defects against the checked-out branch. Record the exact test names and observed failures.

## Step 2 — Correct logical vertex identity

1. Define the identity model and document the reconstruction policy.
2. Remove the assumption that equal XYZ bits alone establish logical identity.
3. Preserve explicit identity through UV-created physical vertex duplication.
4. Update topology building and selection mapping to use explicit identity/face-corner relationships.
5. Ensure undo/redo restores identity mapping consistently.

**Verification gate:** All tests in section 1.5 pass. Existing seam and selection tests continue to pass. No vertex-format changes are present.

## Step 3 — Implement distinct stack and weld semantics

1. Preserve or introduce an explicit Stack/Align operation.
2. Introduce a true UV Weld operation that unifies selected UV topology points.
3. Extend UV topology to support one UV point associated with multiple logical 3D vertices.
4. Keep face-corner associations authoritative.
5. Update bidirectional selection mapping.
6. Add undo/redo and invalid-request validation.
7. Update UI labels/tooltips to make the difference clear.

**Verification gate:** All tests in section 2.5 pass. A welded UV point selects all associated 3D vertices while the underlying 3D geometry remains unchanged.

## Step 4 — Correct redo preservation during viewport selection

1. Trace how selection commands are added to history.
2. Establish the intended distinction between selection state and document mutation history.
3. Update command manager or tool-lock history semantics accordingly.
4. Preserve normal history behaviour for genuine mesh mutations.
5. Add regression tests for selection, UV edits, cancellation and exceptional lease termination.

**Verification gate:** All tests in section 3.5 pass. Existing command-manager and Kitbash undo/redo tests continue to pass.

## Step 5 — Full regression and integration verification

1. Run all UV editor unit tests.
2. Run Kitbash editor tests.
3. Run command/history-related tests.
4. Run relevant GameWorld/Core tests.
5. Run solution build.
6. Run save/reopen integration tests on representative real model fixtures.
7. Review the final diff for vertex format changes, accidental project coupling and unrelated refactoring.

**Verification gate:** All required test suites pass, and all acceptance criteria below are met. Record commands and results in the PR summary.

---

# 6. Definition of done

The work is complete only when all of the following are true:

- [ ] Coincident but unrelated physical vertices are not automatically grouped into one logical vertex.
- [ ] Known physical copies of one logical vertex remain associated through UV splitting.
- [ ] UV selection and 3D selection use explicit logical/topological associations rather than XYZ equality.
- [ ] Stack/align and weld/merge have distinct, documented semantics.
- [ ] Weld supports UV points belonging to different logical 3D vertices.
- [ ] A welded UV point selects all associated logical 3D vertices.
- [ ] UV weld does not merge, move or otherwise alter distinct 3D geometry.
- [ ] Stack preserves separate UV topology identities.
- [ ] Undo/redo restores all UV topology and identity relationships.
- [ ] Viewport selection during the UV tool lease does not discard pre-existing redo history.
- [ ] UV edits remain part of the normal Kitbash undo/redo history.
- [ ] Genuine mesh mutations still invalidate redo according to existing history rules.
- [ ] Cancelled and invalid operations leave the mesh and history unchanged.
- [ ] Existing vertex structs and vertex declarations are unchanged.
- [ ] All relevant unit, integration and build checks pass.

---

# 7. Final report required from the coding agent

When the work is complete, provide:

1. A concise description of the root cause of each of the three issues.
2. The implementation approach chosen for logical vertex identity, including limitations when source identity is ambiguous.
3. A clear explanation of Stack versus Weld semantics and the many-to-many UV/3D mapping.
4. The exact history/redo change and why selection no longer invalidates redo.
5. A list of changed files/projects.
6. The new and modified test names, grouped by the three issues.
7. The exact build and test commands run, with pass/fail results.
8. Confirmation that the existing vertex format/declaration was not changed.
9. Any remaining limitations or follow-up work.

Do not mark an item complete based only on code inspection. Each required behaviour must have a regression test or a clearly documented manual verification where automated coverage is not feasible.
