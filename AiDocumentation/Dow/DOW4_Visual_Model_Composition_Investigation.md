# Dawn of War IV: Visual Model Composition Investigation

## Purpose

The current Dawn of War IV extractor can load individual Unity `Mesh` objects, but each extracted mesh appears to be only a small piece of geometry rather than a complete character or vehicle.

This is most likely a **model discovery and reconstruction problem**, not a simple scale problem. The extractor may be finding mesh sub-assets without discovering the GameObject hierarchy and other objects that assemble those meshes into a complete visual model.

The next development step should therefore be to discover how a mesh is used, identify its owning visual hierarchy, and reconstruct that hierarchy before changing the RMV2 conversion logic.

## Relevant Unity asset concepts

Unity commonly represents visual models using a hierarchy of `GameObject` objects, `Transform` components, renderers and mesh assets.

A typical relationship looks like this:

```text
Addressable model asset / Prefab
└── Root GameObject
    └── Transform hierarchy
        ├── Body
        │   ├── Torso          -> Mesh A
        │   ├── Head           -> Mesh B
        │   ├── Arms           -> Mesh C
        │   ├── Legs           -> Mesh D
        │   ├── Equipment      -> Mesh E
        │   └── Backpack       -> Mesh F
        └── Other child objects
```

This is an illustrative example, not a confirmed Dawn of War IV hierarchy. The actual names, structure, renderer types and number of mesh components must be discovered from the game data.

Important distinction:

- A **Mesh** contains geometry data.
- A **GameObject** owns components, including renderers.
- A **Transform** places a GameObject in a hierarchy.
- A **Prefab/model asset** can provide the root and complete hierarchy.
- A **gameplay Unit definition** may reference one or more visual models. It is a separate composition level and should not be conflated with a visual model.

Unity Addressables may expose a prefab's root GameObject and its child hierarchy as one asset, while mesh and material data are separate objects/sub-assets. Do not assume an individual Mesh is the main model asset.

## Investigation objective

Add a capability to the existing console extractor:

> Given a Mesh object, discover the renderer(s) that reference it, trace those renderers back to their GameObjects and Transforms, identify the owning model root/addressable asset where possible, and enumerate the complete visual hierarchy and its mesh components.

The immediate goal is to prove whether several small meshes are siblings or descendants in a shared GameObject hierarchy.

Do not change the RMV2 writer or introduce arbitrary scale multipliers as part of this investigation.

## Verified findings — 2026-12-31

### Files that contain the composition information

The relevant Unity objects can be distributed across separate bundles and SerializedFiles:

| Unity data | Source | Composition role |
|---|---|---|
| `Mesh` | Mesh dependency bundles | Geometry only; not the complete model |
| `MeshFilter` | Prefab/scene/renderer bundles | Links `m_Mesh` to `m_GameObject` |
| `SkinnedMeshRenderer` | Prefab/scene/renderer bundles | Links skinned geometry to bones and root bone |
| `MeshRenderer` | Prefab/scene/renderer bundles | Links the GameObject to material-slot arrays |
| `GameObject` | Prefab/scene/renderer bundles | Name and component PPtrs |
| `Transform` | Prefab/scene/renderer bundles | Parent, children, local position, rotation and scale |
| `LODGroup` | Prefab/scene/renderer bundles | LOD renderer membership |
| `AssetBundle` | Asset-bundle SerializedFiles | `m_Container`, preload and dependency ownership clues |
| Addressables catalog | `Addressables/Base/catalog_base.bin` | Maps keys and locations to bundle/internal-ID ownership |

Current implementation files:

- `DawnOfWar4.AssetPipeline/D4UnityAssetScanner.cs` — indexes Mesh and Texture2D assets and preserves stable bundle/SerializedFile identity.
- `DawnOfWar4.AssetPipeline/D4DemoFidelityTests.cs` — live proof of `MeshFilter -> m_Mesh -> m_GameObject -> Transform -> MeshRenderer -> Material` relationships.
- `DawnOfWar4.AssetPipeline/D4VisualHierarchy.cs` — searches local and cross-bundle renderer usages and follows Transform ancestors.
- `DawnOfWar4.AssetPipeline/D4AddressablesOwnership.cs` — inspects AssetBundle container/preload metadata.
- `Editors.DawnOfWar4Reference/D4ReferenceTreeBuilder.cs` — creates a visible `.d4hierarchy` entry beside every `.d4mesh` entry.
- `Editors.DawnOfWar4Reference/D4ReferenceCommands.cs` — opens hierarchy descriptors and reports usage diagnostics.
- `DawnOfWar4.Extractor.Cli/Program.cs` — provides the `hierarchy` command.

### Live bundle evidence

A demo bundle containing the admech skull Mesh proved the renderer/hierarchy relationship:

- the Mesh has two `MeshFilter` usages;
- both usages point to GameObject `deco_admechsign-vertigus-A_01`;
- the usages have separate Transform components;
- the Transforms have non-identity uniform scale (approximately `1.09066`);
- the parent and material PPtrs were resolved locally;
- the parent Transform PPtrs are non-zero, proving the object is not a world-root Transform.

The live `spm_bladeguard_LOD0_Mesh` bundle provided a dependency-boundary result:

- stable ID: `base/Addressables/Base/df254506cba1cf8ec6f7554b51ae297e.bundle/CAB-3586d66e5a35e02bf16134dccdc60da1/5772001845711083576/43`;
- the bundle contains one Mesh, one Material and six Texture2D objects;
- it contains no `GameObject`, `Transform`, `MeshFilter`, `MeshRenderer`, or `SkinnedMeshRenderer` objects;
- cross-bundle search found no exact Mesh PPtr owner for this Mesh PathID;
- hierarchy search correctly reports unresolved prefab/scene ownership instead of inventing a root.

### Confirmed versus unresolved findings

Confirmed:

- a Mesh is not automatically a complete model;
- `MeshFilter.m_Mesh`, `m_GameObject`, `m_Component`, `Transform.m_Father` and `m_LocalScale` exist and can be resolved locally;
- one Mesh can have multiple renderer usages;
- transform scale and parent relationships must be preserved during reconstruction;
- meshes, textures and hierarchies can be in different bundles;
- hierarchy candidates and mesh descriptors are visible in the tree.

Not yet confirmed or implemented:

- resolving external `m_FileID` PPtrs to the correct dependency SerializedFile and bundle;
- selecting an Addressables prefab/scene root with confidence;
- enumerating every descendant beneath a candidate root;
- resolving nested prefab instances;
- preserving world transforms in one complete RMV2 export;
- preserving LOD and skinned-bone relationships in one complete model.

### Immediate implementation conclusion

Scale was not the primary diagnosis. The main blocker is cross-bundle/cross-SerializedFile PPtr and prefab ownership resolution. Individual mesh extraction works, but complete-model reconstruction requires dependency resolution before hierarchy data can be converted to RMV2.

## Step 1 — Build a reverse-reference index

The current extractor can enumerate Mesh objects. Extend it to enumerate relevant Unity objects and index their object references.

At minimum, inspect these fields:

| Unity object | Fields / references | Purpose |
|---|---|---|
| `MeshFilter` | `m_Mesh`, `m_GameObject` | Find static meshes and their owning GameObjects |
| `SkinnedMeshRenderer` | `m_Mesh`, `m_GameObject`, `m_Bones`, `m_RootBone` | Find skinned meshes and skeleton relationships |
| `MeshRenderer` / Renderer base | `m_GameObject`, `m_Materials` | Find owning GameObjects and material references |
| `GameObject` | `m_Component[]`, `m_Name` | Resolve components attached to the object |
| `Transform` | `m_GameObject`, `m_Father`, `m_Children[]`, local transform fields | Reconstruct the hierarchy and transforms |
| `LODGroup` | `m_LODs` | Identify geometry alternatives for different LOD levels |

Create reverse mappings such as:

```text
Mesh PPtr
  -> Renderer component(s)
      -> GameObject
          -> Transform
```

The reference index must work across SerializedFiles and bundles. Do not assume that a referenced object is in the same CAB file or bundle as the object that references it.

### Suggested internal keys

Use a reference identity that includes the SerializedFile identity and PathID. A PathID alone is not globally unique across files.

```csharp
public readonly record struct UnityObjectKey(
    string SerializedFileId,
    long PathId);

public sealed class UnityReferenceIndex
{
    // Target object -> objects that reference it.
    public Dictionary<UnityObjectKey, List<UnityObjectKey>> ReferencedBy { get; }
        = new();

    // Object -> references found in its serialized fields.
    public Dictionary<UnityObjectKey, List<UnityObjectKey>> References { get; }
        = new();
}
```

This is illustrative C#; adapt it to the extractor's existing object and PPtr abstractions.

## Step 2 — Find the owning GameObject and Transform

For each selected Mesh:

1. Find all `MeshFilter` objects whose `m_Mesh` points to it.
2. Find all `SkinnedMeshRenderer` objects whose `m_Mesh` points to it.
3. Resolve each renderer's `m_GameObject` reference.
4. Find the associated Transform component on that GameObject.
5. Follow `m_Father` repeatedly to discover the ancestor chain.
6. Identify candidate roots and preserve the full ancestor chain for diagnostics.

A mesh can potentially be referenced by more than one renderer or prefab instance. Do not assume a one-to-one relationship between Mesh and GameObject.

Also do not assume that the highest Transform found is automatically the correct visual-model root. The root may be an enclosing scene object, a prefab instance root, or a larger gameplay object. The AssetBundle/Addressables ownership relationship is needed to identify the likely asset boundary.

## Step 3 — Resolve the Addressables/model asset root

Once a candidate GameObject hierarchy has been found, determine which Addressables entry owns or exposes the root GameObject.

Investigate:

- AssetBundle `m_Container` entries and their object PPtrs.
- Preload tables and dependencies.
- Whether the selected object is the main GameObject of a prefab/model asset or a sub-asset.
- Whether the hierarchy contains nested prefab instances or references to other assets.
- Whether model assets are stored in separate bundles from their meshes, materials or textures.

Do not identify the model root solely by the Transform ancestry. Record the Addressables path (when resolvable) alongside the root GameObject and its SerializedFile/PathID identity.

## Step 4 — Reconstruct all descendants

Once a likely visual root has been identified, traverse its child Transform hierarchy and collect all visual components below it.

For each GameObject, retain:

- Name and stable object identity.
- Local position, rotation and scale.
- Parent/child relationships.
- All renderer components.
- Mesh references.
- Material references and material-slot ordering.
- Skinned renderer bone references and root bone.
- Any relevant LOD membership.
- References to nested prefab/model objects, if present.

Use an intermediate representation that preserves the hierarchy. Do not flatten all geometry during discovery.

### Suggested intermediate representation

```csharp
public sealed class ExtractedModel
{
    public string Name { get; set; } = string.Empty;
    public UnityObjectKey RootObject { get; set; }
    public string? AddressablePath { get; set; }
    public List<ExtractedModelNode> Nodes { get; set; } = new();
}

public sealed class ExtractedModelNode
{
    public string Name { get; set; } = string.Empty;
    public UnityObjectKey GameObject { get; set; }
    public UnityObjectKey Transform { get; set; }
    public Matrix4x4 LocalTransform { get; set; }
    public List<ExtractedModelNode> Children { get; set; } = new();
    public List<ExtractedRenderer> Renderers { get; set; } = new();
}

public sealed class ExtractedRenderer
{
    public UnityObjectKey RendererObject { get; set; }
    public UnityObjectKey? MeshObject { get; set; }
    public List<UnityObjectKey> Materials { get; set; } = new();
    public bool IsSkinned { get; set; }
}
```

This is a design sketch, not an existing AssetEditor API. Adapt matrix types and collection choices to the codebase.

## Step 5 — Preserve transforms and coordinate conventions

For each node, preserve the local transform. Calculate world transforms by composing the complete parent chain:

```text
WorldTransform(node) = WorldTransform(parent) * LocalTransform(node)
```

Use the matrix multiplication convention expected by the implementation's math library. Validate the result with a simple parent/child test before applying it to game assets.

Do not bake transforms into vertices until the intended AssetEditor/RMV2 representation is clear. In particular:

- Preserve the hierarchy for separate rigid parts where possible.
- Apply the correct transform chain when producing a flattened/static export.
- Keep skinned mesh transforms and bone relationships consistent.
- Verify handedness, coordinate-axis conversion and triangle winding independently of scale.

A transform problem may make a model appear misplaced or incorrectly sized, but the present symptom—each extracted mesh being a small geometric fragment—makes missing model composition the first hypothesis to test.

## Step 6 — Handle LODs and skinning

### LODs

Inspect `LODGroup` objects and their LOD renderer lists. A model may have multiple representations of the same visual object for different viewing distances.

Do not merge all LOD meshes into one output. The prototype should identify LOD membership and select one LOD (normally the highest-detail LOD) for the first complete-model export. Preserve enough metadata to support other LODs later.

### Skinning

For `SkinnedMeshRenderer` objects:

- Resolve `m_Bones` in their original order.
- Resolve `m_RootBone`.
- Preserve Mesh bind poses and per-vertex weights.
- Keep the relationship between bone indices and the renderer's `m_Bones` array.
- Preserve attachment objects parented beneath bones where possible.

Do not merge skinned meshes into one static mesh. Multiple body parts may share one skeleton while remaining distinct mesh components.

## Step 7 — Keep gameplay Unit composition separate

A gameplay Unit can potentially contain multiple visual model entries, such as different soldier roles in a squad. This is separate from the hierarchy that assembles one visual model.

Keep the concepts distinct:

```text
UnitDefinition
└── ModelEntries[]
    ├── VisualModel A
    └── VisualModel B

VisualModel
└── GameObject hierarchy
    ├── Renderer -> Mesh A
    ├── Renderer -> Mesh B
    └── Renderer -> Mesh C
```

The first target is `VisualModel` reconstruction. Do not attempt squad/unit assembly in this task.

## Diagnostic experiment: reconstruct one Intercessor

Use one known infantry unit as the test subject. Ideally select a unit whose appearance can also be inspected in DoW4 Studio.

Start from one of the small Mesh objects already found by the extractor.

For that Mesh, emit a diagnostic report containing:

```text
Mesh:
    Name:
    PathID:
    SerializedFile:
    Bundle:
    VertexCount:
    SubMeshCount:
    Bounds:

References:
    MeshFilter / SkinnedMeshRenderer:
    Renderer PathID:
    GameObject:
    Transform:

Ancestor chain:
    Parent:
    Grandparent:
    ...
    Candidate root:

Addressables:
    Candidate asset path:
    Bundle:
    Root GameObject PPtr:

Descendants:
    GameObject A
        Renderer:
        Mesh:
    GameObject B
        Renderer:
        Mesh:
    ...

Skinning:
    RootBone:
    BoneCount:
    BindPoseCount:

LOD:
    LODGroup:
    LOD index:
```

Then export the complete candidate hierarchy, retaining separate nodes and meshes, into the RMV2 representation supported by the current AssetEditor pipeline.

Compare the result with the same unit in DoW4 Studio. The success criterion is one recognizable, correctly proportioned Intercessor composed from the expected mesh fragments—not merely one tiny extracted component.

## Required tests

| Test | Expected result |
|---|---|
| Mesh with `MeshFilter` | Renderer, GameObject and Transform are resolved |
| Mesh with `SkinnedMeshRenderer` | Renderer, GameObject, bones and root bone are resolved |
| Mesh referenced by multiple renderers | All owners are reported; no arbitrary single owner is selected |
| Cross-SerializedFile reference | PPtr resolves to the correct file and object |
| Transform parent chain | All ancestors are found without cycles |
| Child traversal | All descendants are enumerated once |
| Multiple sibling meshes | All renderer/mesh pairs are included in the candidate model |
| Nested prefab/reference | External hierarchy dependency is identified or reported as unresolved |
| LODGroup | LOD membership is retained; LODs are not combined accidentally |
| Skinned model | Bone ordering, weights and bind poses are preserved |
| Reused mesh | Shared Mesh asset is not duplicated unnecessarily in the object cache |
| Candidate root selection | Root and Addressables ownership evidence are included in diagnostics |

## Risks and things not to assume

1. **A Mesh does not have to belong to exactly one renderer.** Shared mesh assets may be reused.
2. **The highest Transform ancestor is not necessarily the model root.** It may belong to a larger scene or gameplay object.
3. **The Addressables entry may point to a prefab root or another asset object.** Establish the asset relationship using the catalogue and bundle container data.
4. **Not all visual parts need to be under one hierarchy.** Some may be loaded through game-specific references or nested prefab assets.
5. **A complete visual model is not necessarily a complete gameplay unit.** Keep unit composition out of scope initially.
6. **LOD meshes are alternatives, not additional geometry to combine.**
7. **Skinned mesh fragments must retain skeleton relationships.** Flattening them as static geometry loses animation behaviour.
8. **Do not apply arbitrary scale multipliers.** Diagnose transforms, bounds, vertex decoding and model composition separately.

## Recommended implementation order

1. Enumerate GameObject, Transform, MeshFilter, MeshRenderer, SkinnedMeshRenderer and LODGroup objects.
2. Build a cross-file PPtr/reference index.
3. Given a Mesh PathID and SerializedFile identity, find every renderer referencing it.
4. Resolve the renderer's GameObject and Transform.
5. Trace the ancestor chain and enumerate descendants.
6. Identify candidate Addressables/model roots and report confidence/evidence.
7. Export the candidate hierarchy as an intermediate scene/model representation.
8. Add LOD selection and skinned-mesh preservation.
9. Convert the reconstructed visual model to RMV2.
10. Validate against DoW4 Studio and an in-game reference.

## Scope boundary

This investigation extends the existing console extraction prototype. It does not change the planned AssetEditor plugin architecture yet. First prove that the extractor can reconstruct one complete visual model from its component meshes. Once that works, the same model-discovery and reconstruction pipeline can be reused by the plugin.
