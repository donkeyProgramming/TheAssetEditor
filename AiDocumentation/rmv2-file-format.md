# RMV2 rigid model format

## Scope

This document describes the RMV2 implementation in `Shared/GameFiles/RigidModel/`. It covers versions 5–9 and the application path used to open RMV2 geometry, WsModel materials, and animations.

The implementation is code-driven; version 5 is declared but is not currently loadable.

## File-wide layout

All integer fields are little-endian in the binary format.

### File header — 140 bytes

| Offset | Size | Field |
|---:|---:|---|
| 0 | 4 | ASCII file type, normally `RMV2` |
| 4 | 4 | `RmvVersionEnum` |
| 8 | 4 | LOD count |
| 12 | 128 | fixed UTF-8 skeleton name |

Skeleton names are UTF-8, padded with NUL bytes, and limited to 127 bytes. The RMV2 header is implemented by `RmvFileHeader.cs`.

Next come `lodCount` LOD headers, followed by mesh sections.

```text
[RmvFileHeader: 140 bytes]
[LodHeader × LodCount]
[Mesh sections for LOD 0]
[Mesh sections for LOD 1]
...
```

## LOD headers

LOD headers begin at offset 140.

### Version 6 — 20 bytes per LOD

| Offset | Size | Field |
|---:|---:|---|
| 0 | 4 | mesh count |
| 4 | 4 | total LOD vertex bytes |
| 8 | 4 | total LOD index bytes |
| 12 | 4 | absolute offset of the first mesh |
| 16 | 4 | float LOD camera distance |

Implementation: `Rmv2LodHeader_V6.cs`.

### Versions 7 and 8 — 28 bytes per LOD

| Offset | Size | Field |
|---:|---:|---|
| 0 | 4 | mesh count |
| 4 | 4 | total LOD vertex bytes |
| 8 | 4 | total LOD index bytes |
| 12 | 4 | absolute offset of the first mesh |
| 16 | 4 | float LOD camera distance |
| 20 | 4 | authored LOD index |
| 24 | 1 | quality level |
| 25 | 3 | padding/alignment bytes |

Implementation: `Rmv2LodHeader_V7_V8.cs`. Newly created headers default the three padding bytes to `125, 136, 174`; existing files preserve their read values.

LOD header selection is performed by `LodHeaderFactory.cs`. It has creators for versions 6, 7, 8 and 9 (v9 shares the v7/v8 layout).

### Version 5

`RMV2_V5` exists in `RmvVersionEnum`, but `LodHeaderFactory` does not register a v5 creator. Loading or saving a v5 file currently throws or fails through the unsupported Lod-header lookup. A future format implementation must add a v5 Lod-header layout and any version-specific mesh behavior before v5 can be supported here.

## Mesh-common header — 80 bytes

Each mesh starts at `lod.FirstMeshOffset`, with later meshes placed sequentially at their preceding `MeshSectionSize` boundaries. The mesh-common header is defined by `RmvCommonHeader.cs`.

| Offset | Size | Field |
|---:|---:|---|
| 0 | 2 | `ModelMaterialEnum` |
| 2 | 2 | render flags |
| 4 | 4 | mesh section size |
| 8 | 4 | vertex offset, relative to mesh start |
| 12 | 4 | vertex count |
| 16 | 4 | index offset, relative to mesh start |
| 20 | 4 | index count |
| 24 | 24 | bounding box: minimum XYZ and maximum XYZ, six float32 values |
| 48 | 32 | shader parameters |

The shader parameter block contains:

- 12 bytes fixed shader name
- 10 bytes of unknown values
- 10 bytes of zero values

## Normal mesh section layout

```text
Mesh common header: 80 bytes
Material header/data
Vertex block
Index block: IndexCount × uint16
Optional section tail
```

The offsets are relative to the start of the mesh section:

- `VertexOffset` points to the first vertex.
- `IndexOffset` points to the first index.
- The vertex block normally occupies `[VertexOffset, IndexOffset)`.
- Indices are 16-bit and are stored as `IndexCount` unsigned 16-bit values.
- Bytes from `modelStart + indexEnd` through `MeshSectionSize` are retained as `RmvMesh.SectionTail`.

`SectionTail` is used for data after the main index block, such as rope or triangulation data.

## Indices-first mesh layout

A mesh is considered indices-first when:

```text
IndexOffset > 0
IndexOffset < VertexOffset
IndexOffset + IndexCount × 2 == VertexOffset
```

This layout is used by the furthest-tree-LOD billboard case:

```text
Mesh common header
Material header/data
Index block
Vertex block to end of file
```

It is expected to be the last mesh. The vertex block size is calculated from the end of the input byte array rather than `IndexOffset`. `RmvMesh.IndicesFirst` records the layout.

## Material layouts

Material parsing begins immediately after the 80-byte mesh-common header. The material type is selected from `ModelMaterialEnum` and the expected material size.

### Weighted material

Most weighted/default meshes use `WeightedMaterialStruct`, with an 860-byte fixed header. It includes:

- 2-byte vertex format
- 32-byte model name
- 256-byte texture directory
- 256-byte filter string
- 2-byte alignment padding
- 156-byte transform/pivot/matrix data
- matrix and parent-matrix indices
- attachment, texture, string, float, integer, and float4 counts
- 124-byte padding

Variable data follows:

- attachment points: 32-byte name + 48-byte 3×4 matrix + 4-byte bone index
- textures: 4-byte type + 256-byte path
- string parameters
- float parameters
- integer parameters
- float4 parameters
- optional physics data for cloth, collision, or rope

### Short/other materials

The short-header implementation handles decals, terrain tiles, banners, static point lights, custom terrain, and no-header bow-wave-style meshes. These materials have special or ambiguous layouts; exact material size is used to disambiguate cases such as decals.

Unknown or unsupported material layouts should be treated conservatively by a future format validator.

## Vertex layouts

Vertex stride is calculated as:

```text
stride = (vertexBlockSize - 0) / VertexCount
```

The parser divides the vertex block size by `commonHeader.VertexCount` and resolves the layout using both the declared vertex format and stride.

The principal formats are:

| Format | Version 5–7 stride | Version 8 stride | Contents |
|---|---:|---:|---|
| Static | 32 | 32 | half4 position, UV/UV1, packed normal/tangent/bitangent, RGBA |
| Weighted2 | 28 | 32 | half4 position, two bone indices/weights, normal, UV, bitangent, tangent, plus v8 RGBA |
| Weighted4/cinematic | 32 | 36 | half4 position, four bone indices/weights, normal, UV, bitangent, tangent, plus v8 RGBA |
| Position16 | 16 | 16 | xyz + float scale |
| Collision | 24 | 24 | float xyz position + float xyz normal |

Additional resolved layouts include position-only, position/UV, sway, static-no-UV2, grass, Rome2 tree billboard, bow wave, vegetation, and custom terrain variants.

A layout is called with the RMV2 version because version 8 changes:

- Weighted2 vertex stride from 28 to 32 bytes.
- Weighted4 vertex stride from 32 to 36 bytes.
- V8 static/weighted half-position encoding gains extra precision scale encoding.
- V5–v7 skinned W encoding and V5–v7 static W encoding differ.

If no layout can be resolved, the parser keeps `RmvMesh.RawVertexData` and leaves `VertexList` empty. That preserves bytes but prevents normal geometry reconstruction.

## Version differences

| Version | LOD header | Notable behavior |
|---|---:|---|
| 5 | Unsupported | Enum exists but no Lod-header creator is registered |
| 6 | 20 bytes | No authored LOD index or quality field |
| 7 | 28 bytes | Authored LOD index and quality field; non-LOD padding preserved |
| 8 | 28 bytes | V7 LOD layout plus v8 weighted/V8 vertex encodings |
| 9 | 28 bytes | V7/V8-style 28-byte Lod layout; direct XYZ weighted positions; preserved 288-byte extended header block |

## How RMV2 files are loaded

`ModelFactory.Load(byte[] bytes)` performs the following:

1. Read `RmvFileHeader` at offset 0.
2. Read `lodCount` Lod headers at offset 140.
3. For each Lod, read `lod.MeshCount` models starting at `lod.FirstMeshOffset`.
4. Advance mesh positions by each previous mesh's `MeshSectionSize`.
5. Read the mesh-common header.
6. Determine normal or indices-first layout.
7. Load material data.
8. Read indices and decode or preserve vertex data.

The parser does not maintain a global consumed-byte cursor. It has no final check that every byte between the mesh data and EOF was accounted for.

Saving is implemented by `RmvFile.Save()` and `ModelFactory.Save()`. It writes headers and mesh sections, validates first-mesh offsets, reloads the output, and throws if the generated file cannot be loaded again.

## Preservation and unparsed bytes

The implementation deliberately preserves several byte regions:

- Unknown vertex layouts: raw vertex block
- Trailing bytes after indices: `SectionTail`
- V7/v8 Lod padding bytes
- Weighted-material alignment/padding
- Physics blocks for cloth/collision/rope
- Indices-first vertex blocks through EOF

This makes load/save tolerant of unknown layouts, but it does not prove that every field is understood or that `MeshSectionSize`, Lod totals, or offsets describe the file correctly.

## Opening a RMV2 and WsModel

A `.wsmodel` is XML. It associates a RMV2 geometry file with optional material overrides:

```xml
<model>
  <geometry>path/to/model.rigid_model_v2</geometry>
  <materials>
    <material lod_index="0" part_index="0">path/to/material.xml.material</material>
  </materials>
</model>
```

`WsModelFile.cs` reads:

- `/model/geometry`
- `/model/materials/material/@lod_index`
- `/model/materials/material/@part_index`
- the referenced material path

The `ModelAssetResolver` resolves inputs as follows:

1. RMV2 input: load it directly and search for a sibling `.wsmodel`.
2. WsModel input: read the geometry path and load that RMV2.
3. Load the RMV2 through `ModelFactory.Load()`.
4. Match `.wsmodel` entries against RMV2 `(LOD, part)` pairs.
5. Load complete material mappings from `.material` XML when available.

An RMV2 can therefore function by itself with its embedded material headers. A `.wsmodel` is the external assembly/part/material-description layer; it does not replace the RMV2 binary format.

## Skeleton and animation relation

The fixed 128-byte skeleton name in the RMV2 header is not an animation itself.

For a kitbash scene:

1. `KitbasherRootScene.SetSkeletonFromName()` searches `animations/skeletons/<name>.anim`.
2. The `.anim` is loaded as `AnimationFile`.
3. It becomes the `GameSkeleton` used by the animation player.
4. Weighted vertex bone indices reference bones in that skeleton.
5. Material matrix indices and attachment-point matrices connect mesh parts and rigid-bone pieces to the scene hierarchy.

Without a matching skeleton animation file, geometry can still open, but no skeleton is assigned and weighted animation cannot be driven. Animation clips are separate `.anim` files and can be selected and applied after the model/skeleton has loaded.

## Relationship summary

- `.rigid_model_v2`: binary geometry, Lods, mesh sections, embedded materials, vertices, indices, skeleton name.
- `.wsmodel`: XML that points to RMV2 geometry and optionally maps Lod/part indices to external `.material` files.
- `.material`: external renderer/material parameters and texture references.
- `.anim`: separate skeleton/clip data referenced by the skeleton name or chosen in the animation UI.

## RMV2 version 9 (ION Preview)

The ION Preview pack format has RMV2 version 9.

### Header structure found

- The normal file header remains 140 bytes:
  - 4-byte `RMV2` magic
  - 4-byte version `9`
  - 4-byte Lod count
  - 128-byte fixed skeleton name
- A 288-byte extended header block follows the normal 140-byte file header.
- The Lod headers begin at offset `428` and use the 28-byte v7/v8 Lod layout:

| Offset within Lod header | Size | Field |
|---:|---:|---|
| 0 | 4 | mesh count |
| 4 | 4 | total Lod vertex bytes |
| 8 | 4 | total Lod index bytes |
| 12 | 4 | absolute offset of first mesh |
| 16 | 4 | float Lod camera distance |
| 20 | 4 | authored Lod index |
| 24 | 1 | quality level |
| 25 | 3 | padding bytes |

Six Lod headers therefore occupy offsets `428–595`, and the first mesh begins at offset `596` for both validated ION samples.

The 288-byte block is preserved as raw `RmvFile.ExtendedHeaderData`. Its internal fields are not yet decoded; preserving it is required for byte-exact re-save/reload.

### Vertex behavior

V9 follows the V8 weighted vertex stride for known weighted/cinematic vertices:

- Weighted2: 32-byte vertex with RGBA.
- Weighted4/cinematic: 36-byte vertex with RGBA.
- Direct XYZ half4 position values; residual W values are ignored rather than used as V8 precision scales.

Unknown vertex-format IDs remain raw vertex blocks. Format ID `9` is specifically recognized for ION V9 as the static-no-second-UV layout; other unknown IDs remain raw until their layout is identified.

### ION V9 static rifles

The Kasrkin lasgun in `units_asm_post.pack` uses standard 32-byte static vertices, but its V9 half4 position W field is residual/subnormal rather than a V8 precision scale. Scaling XYZ by W collapsed the rifle to a line.

RMV2 V9 static position decoding now uses direct XYZ half values and ignores W. The validated 692088-byte lasgun has 6 Lod levels and two mesh parts in every Lod. Decoded vertex ranges match the mesh bounding boxes across all Lods and re-save/re-load is byte-exact.

### Validated ION samples

Both files loaded from `units_asm.pack` and re-saved/re-loaded to exactly the original byte length:

| File | Size | Lod count | Meshes per Lod |
|---|---:|---:|---|
| Kasrkin chin strap | 123088 | 6 | `1,1,1,1,1,1` |
| Commissar cap | 276820 | 6 | `2,2,2,2,2,2` |

Both declare skeleton `trooper_base`. Lod mesh offsets, declared mesh counts, mesh-section sizes, vertex/index offsets, Lod totals, and mesh boundaries passed the validator.

Version 9 format ID `9` is the ION static-no-second-UV layout. It is a 28-byte vertex: scaled half4 position, half2 UV, packed normal, packed tangent, packed bitangent, and RGBA. It is now decoded and loaded as a static mesh; it previously remained raw and was skipped.

Version 9 weighted vertices and format ID `9` use direct XYZ half values. RMV2 V9 does not use the V8 half4 extra-precision W scale. Residual W values are usually zero or subnormal; V9 position decoding ignores them. Format ID `9` is the ION static-no-second-UV layout with a 28-byte stride. It is now decoded and loaded as a static mesh; it previously remained raw and was skipped.
