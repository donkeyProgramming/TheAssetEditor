# Dawn of War IV File Formats and Mesh Extraction Research

**Document version:** 1.0  
**Research date:** 30 December 2026  
**Purpose:** Standalone technical reference for reading Dawn of War IV (DOW4) game data and extracting Unity Mesh / Texture2D assets.  
**Companion architecture:** [`DawnOfWarIV_AssetEditor_Plugin_Architecture_and_Plan_v4.md`](DawnOfWarIV_AssetEditor_Plugin_Architecture_and_Plan_v4.md)

> **Important evidence boundary:** No raw Dawn of War IV `.bundle`, catalogue, `.entities`, `.entityheader` or resource file was available for byte-level inspection during this research. This document separates DOW4-specific public evidence from general Unity format documentation and from hypotheses that must be validated against the user's installed game. Do not treat the illustrative layouts below as a verified dump of a DOW4 file.

## 1. Executive summary

The strongest current evidence points to DOW4 using Unity's Addressables/AssetBundle content pipeline and standard Unity serialized asset types, including Unity `Mesh` and `Texture2D` objects. The DOW4 modding ecosystem independently reports the game as Unity `6000.3.23f1`, IL2CPP, metadata version 39, and community tools access the local `Addressables\Base\catalog_base.bin` installation path.

This means the first technical path to test is:

```text
DOW4 game installation
    -> Addressables catalogue(s)
        -> bundle locations and dependencies
            -> Unity Archive / AssetBundle
                -> SerializedFile(s)
                    -> Unity object graph and PPtr references
                        -> Mesh / Texture2D objects
                            -> streamed resource data if referenced
                                -> parser-neutral extracted asset
                                    -> AssetEditor RMV2 conversion
```

**Do not assume the game uses a separate proprietary mesh byte format.** The available evidence is consistent with standard Unity Mesh serialization, but actual Mesh objects still need to be inspected in the installed build.

The intended first proof is a C# console application that accepts a stable Mesh identifier, resolves the necessary source data, converts one Mesh to RMV2 and writes a `.rigid_model_v2` file. See the companion plan for implementation phases and acceptance tests.

## 2. DOW4-specific evidence

### 2.1 Engine and runtime

The DOW4 BepInEx community package reports:

- Unity `6000.3.23f1`.
- IL2CPP player.
- IL2CPP metadata version 39.
- A Steam build identified by that package as `6938.118397` (November 2026 release).
- Game code split across `Assembly-CSharp`, `KingArt.*` and `Dow4.*` assemblies.
- The game installation contains folders such as `Addressables`, `biomes` and `DawnOfWar4`.

Source: [BepInEx at Warhammer 40,000: Dawn of War IV — Nexus Mods](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/2?tab=description).

**Interpretation:** this establishes the reported player engine/runtime version for the cited modding package/build. It does *not* establish the SerializedFile format version inside every bundle. Unity engine version and SerializedFile format version are separate pieces of metadata; inspect the real file.

### 2.2 Installation layout and Addressables

Community tools identify this Base catalogue path:

```text
<GameRoot>/Addressables/Base/catalog_base.bin
```

DoW4 Studio instructs users to choose the folder containing `Addressables\Base\catalog_base.bin` and then load units from the local installation. This is useful practical evidence that the Base catalogue is a real entry point for browsing game content.

Source: [DoW4 Studio — Offline Model Animation and VFX Viewer](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/133).

SteamDB patch records show files under paths such as:

```text
Addressables/Base/<hash>.bundle
Addressables/Base/catalog_base.bin
Addressables/Base/catalog_base.hash
biomes/DesertWasteland/Addressables/<hash>.bundle
biomes/DesertWasteland/Addressables/catalog_desertwasteland.bin
```

Earlier depot research identified biome groups named `DesertWasteland`, `GreenHell`, `Highlands`, `HiveCity`, `Iceland` and `TheLastStand`, each with an Addressables subdirectory/catalogue. The exact current set and names should still be discovered from the user's installation instead of hard-coded.

Sources: [SteamDB hotfix file changes, 1 December 2026](https://steamdb.info/patchnotes/27061036/), [SteamDB day-one patch file changes, 3 December 2026](https://steamdb.info/patchnotes/27088309/).

### 2.3 Steam depot inventory snapshot

SteamDB's public manifest for depot `2272361`, dated 4 December 2026, reported approximately:

| Extension | File count | Total size | Interpretation |
|---|---:|---:|---|
| `.bundle` | 510 | 74.01 GiB | Main large bundle inventory in that manifest |
| `.entities` | 3,901 | 2.00 GiB | Game-specific data; exact structure unknown |
| `.entityheader` | 3,901 | 4.05 MiB | Paired/associated game-specific data; exact structure unknown |
| `.unity3d` | 1 | 738.51 MiB | Unity player data archive in that snapshot |
| `.bin` | 16 | 16.99 MiB | Includes catalogue-related files; do not assume all `.bin` have one format |

Source: [SteamDB depot 2272361 manifest](https://steamdb.info/depot/2272361/manifests/).

**Caveat:** this is a dated manifest snapshot, not a guarantee of the current installation's exact file counts or sizes. DOW4 patches modify bundles, catalogues, `data.unity3d`, `GameAssembly.dll` and IL2CPP metadata. The reader must discover actual files at runtime.

### 2.4 Existing DOW4 community extraction and viewing projects

| Project | What it demonstrates | How to use it in research |
|---|---|---|
| [DoW4 Studio](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/133) | Can browse installed game units from the Base Addressables catalogue and inspect models/animations | Asset naming, model structure and visual reference |
| [Cartographia Imperialis](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/111) | Reads game files and builds local 3D model/texture/terrain representations; the published source edition lists UnityPy among its dependencies | Existing practical extraction pipeline and independent visual comparison |
| [DoW4 ModKit](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/12) | Community custom content loading for units/buildings/models | Understand expectations for custom model assets; not a native format specification |
| [Dawn of War IV Custom Maps](https://github.com/narfman0/dow4-custom-maps) | Community tooling around map data/runtime access | Additional game-specific data exploration |

Cartographia Imperialis describes itself as reading the game files and building local models/textures from the user's own game installation. Its published temporary source version identifies UnityPy as one of its technologies. That is practical evidence of an existing extraction path, but it does not prove that every DOW4 bundle or every Mesh variation is supported by UnityPy.

Source: [Cartographia Imperialis — Nexus Mods](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/111).

## 3. Unity content container model

This section describes the documented Unity model that the DOW4 reader should test against.

### 3.1 Unity Archive and AssetBundle

Unity's current documentation distinguishes:

- **SerializedFile:** Unity's binary format for serialized objects. It contains a header, metadata and serialized object data.
- **Unity Archive:** a container that can hold files and compressed data blocks.
- **AssetBundle:** an archive using Unity Archive conventions; Addressables build content as AssetBundles.

Unity states that AssetBundles contain at least one SerializedFile and may contain auxiliary data files. `.resS` commonly holds streamed texture and mesh payloads; `.resource` commonly holds audio/video payloads.

Sources:

- [UnityDataTools — Overview of Unity Content](https://github.com/Unity-Technologies/UnityDataTools/blob/main/Documentation/unity-content-format.md)
- [UnityDataTools — AssetBundle Format](https://github.com/Unity-Technologies/UnityDataTools/blob/main/Documentation/assetbundle-format.md)
- [UnityDataTools — Player Build Format](https://github.com/Unity-Technologies/UnityDataTools/blob/main/Documentation/playerbuild-format.md)
- [UnityDataTools SerializedFile header detector](https://github.com/Unity-Technologies/UnityDataTools/blob/main/UnityBinaryFormat/SerializedFileDetector.cs)
- [AssetRipper SerializedFileHeader](https://github.com/AssetRipper/AssetRipper/blob/master/Source/AssetRipper.IO.Files/SerializedFiles/Parser/SerializedFileHeader.cs)

A common Unity Archive signature is `UnityFS`, but the file extension `.bundle` is not proof of a specific archive variant. **Inspect the first bytes and header of an actual DOW4 bundle.** Do not assume every file called `.bundle` is an unmodified UnityFS archive or that all bundles use the same compression flags.

### 3.2 UnityFS / archive layout (conceptual)

A typical UnityFS archive includes:

```text
Archive header
    signature / format version
    player version / engine version
    total archive size
    compressed and uncompressed block-info sizes
    archive flags

Block information (compressed or uncompressed)
    uncompressed data hash
    block table
        uncompressed block size
        compressed block size
        compression flags
    node/directory table
        uncompressed data offset
        file size
        flags
        internal path

Concatenated uncompressed data blocks
    SerializedFile(s)
    .resS / .resource / other auxiliary file(s), where present
```

The archive's internal node offsets refer to the concatenated uncompressed data address space, not necessarily the byte offset in the compressed source file. A reader must use the directory and block table to map a requested node to the required compressed blocks.

Do not allocate/decompress every bundle fully just to load one Mesh. Use block-aware lazy access and a bounded cache.

### 3.2.1 UnityFS header and block-directory layout (common UnityFS form)

For a bundle that actually has the `UnityFS\0` signature, the common header sequence is:

| Field | Representation | Notes |
|---|---|---|
| Signature | Null-terminated string | Common value `UnityFS` |
| Format version | UInt32 big-endian | Archive format generation, not the Unity engine version |
| Player version | Null-terminated string | May be empty or build-specific |
| Engine version | Null-terminated string | May be empty or build-specific |
| Total size | Int64 big-endian | Advertised archive size |
| Compressed block-info size | UInt32 big-endian | Bytes stored in archive |
| Uncompressed block-info size | UInt32 big-endian | Expected decoded size |
| Flags | UInt32 big-endian | Controls block-info location, compression and alignment |

The header is variable length because of its strings. For modern UnityFS generations, data/block-info alignment rules apply. The block-info may be stored after the header or at the end of the archive depending on flags. Do not calculate the data start from a fixed constant.

After decompressing the block-info payload, the common layout is:

```text
16-byte uncompressed-data hash
int32 blockCount
    repeated blockCount times:
        uint32 uncompressedSize
        uint32 compressedSize
        uint16 flags
int32 nodeCount
    repeated nodeCount times:
        int64 offset        // in concatenated uncompressed data
        int64 size
        uint32 flags
        null-terminated path
```

The low six flag bits are commonly used for compression selection. Common compression identifiers are None (0), LZMA (1), LZ4 (2) and LZ4HC (3). Archive flags also control whether block-info is at the end and whether padding is required. Treat the flag definitions and alignment as format-version-dependent and verify them with the selected parser/official tool.

**Do not marshal these records as one packed C# struct.** The header contains strings and conditional alignment, and the block and node arrays have variable counts.

Suggested logical C# models (not on-disk `StructLayout` declarations):

```csharp
public sealed record UnityArchiveHeader(
    string Signature,
    uint FormatVersion,
    string PlayerVersion,
    string EngineVersion,
    long TotalSize,
    uint CompressedBlockInfoSize,
    uint UncompressedBlockInfoSize,
    uint Flags);

public sealed record UnityArchiveBlock(
    uint UncompressedSize,
    uint CompressedSize,
    ushort Flags);

public sealed record UnityArchiveNode(
    long Offset,
    long Size,
    uint Flags,
    string Path);
```

A robust reader should expose an archive file abstraction that reads a requested node by mapping its uncompressed offset/size onto one or more archive blocks. It should decompress only the blocks needed by the requested file and enforce size limits before allocation.

### 3.2.2 Container-level implementation notes

- Confirm the signature and format version from actual DOW4 bundle bytes.
- Parse the block-info location from flags; do not assume it is always immediately after the header.
- Decompress block-info first, then parse the block table and node table.
- Reconstruct file content using uncompressed offsets, not compressed-file offsets.
- Support the compression method actually used by the selected DOW4 bundle. Add other methods only when a sample requires them.
- Preserve internal node paths so `.resS` and other companion resources can be resolved by name.
- Use bounded decompression caches; DOW4 bundles are large.


### 3.3 AssetBundle object and dependencies

Unity's AssetBundle object has ClassID 142. Its important fields include:

- `m_Name`;
- `m_Container`: asset path/address to asset information;
- `m_PreloadTable`: flat list of object references used for preloading;
- `m_Dependencies`: bundle-level dependencies (or internal SerializedFile names depending on build pipeline);
- `m_IsStreamedSceneAssetBundle`;
- scene metadata such as `m_SceneHashes` where applicable.

Each container entry includes an `AssetInfo` with `preloadIndex`, `preloadSize` and the asset `PPtr`. `preloadIndex`/`preloadSize` describe a slice of the preload table. Assets referenced implicitly may exist in the preload/dependency data without being separate top-level container entries.

The bundle name alone is not enough to resolve every object. Bundle dependencies and object-level references must be traversed.

Source: [UnityDataTools — AssetBundle Format](https://github.com/Unity-Technologies/UnityDataTools/blob/main/Documentation/assetbundle-format.md).

### 3.4 SerializedFile

A SerializedFile contains:

```text
SerializedFile
    header
    metadata
        Unity version / target platform / type-tree flags
        type records and type hashes
        TypeTrees (when present)
        object table
        script type metadata
        external references
        reference type records (where applicable)
    object data region
        serialized objects at offsets described by the object table
```

The metadata object table identifies each object using a PathID and describes its byte offset, size and type entry. The object data start offset plus each object's relative byte offset locates the object payload.

SerializedFile header layouts vary by format version. UnityDataTools documents a 32-bit legacy header for versions below 22 and a modern 64-bit header for version 22 and later. It reports the endianness separately. Do not assume that the SerializedFile version equals the Unity player engine version.

Useful inspection commands from UnityDataTools include:

```powershell
UnityDataTool archive info "<bundle>"
UnityDataTool archive list "<bundle>"
UnityDataTool sf header "<bundle>" -e "<SerializedFile entry>"
UnityDataTool sf metadata "<bundle>" -e "<SerializedFile entry>"
UnityDataTool sf objectlist "<bundle>" -e "<SerializedFile entry>"
UnityDataTool sf externalrefs "<bundle>" -e "<SerializedFile entry>"
UnityDataTool dump --stdout "<bundle>" -e "<SerializedFile entry>" --type Mesh
```

The exact CLI syntax should be checked against the installed UnityDataTools build. The documented `sf` command is also usable on a direct SerializedFile.

Sources:

- [UnityDataTools — SerializedFile commands](https://github.com/Unity-Technologies/UnityDataTools/blob/main/Documentation/command-serialized-file.md)
- [UnityDataTools — Overview of Unity Content](https://github.com/Unity-Technologies/UnityDataTools/blob/main/Documentation/unity-content-format.md)

#### Header layout notes

The header is always read in big-endian order. The common legacy generation (format versions 9–21) starts with four big-endian 32-bit fields (metadata size, file size, version and data offset), followed by the endianness byte and reserved bytes. For version 22 and later, Unity introduced large-file support and the header grows to 48 bytes: the legacy leading fields remain for compatibility, followed by the endianness/reserved region and widened metadata/file/data offsets (plus a reserved/unknown 64-bit value in common implementations). Some later format revisions change the metadata-size width/layout again. The actual reader must branch on the exact format version and compare against a maintained parser, not assume one permanent 48-byte struct.

Before version 9, the endianness marker is located differently and the metadata/data ordering differs. Do not support those historical variants unless an actual target file requires them.

A useful logical representation is:

```csharp
public sealed record SerializedFileHeaderInfo(
    uint FormatVersion,
    long MetadataSize,
    long FileSize,
    long DataOffset,
    bool IsBigEndian,
    int HeaderSize);

public sealed record SerializedObjectInfo(
    long PathId,
    ulong ByteStart,
    uint ByteSize,
    int TypeIndex,
    int ClassId);

public readonly record struct UnityPPtr(
    int FileId,
    long PathId);
```

`SerializedObjectInfo.ByteStart` is relative to the serialized data section; the absolute payload position is `DataOffset + ByteStart`. Object-table alignment and PathID width are version-dependent. `TypeIndex` selects a type record; it is not itself a Unity ClassID.

A `PPtr` is resolved against the current SerializedFile when `FileId` is zero, or against the corresponding external reference entry otherwise. Its exact serialized PathID width must follow the file version.


### 3.5 TypeTrees and object decoding

A TypeTree describes a serialized object's fields and nested structure. It is the safest source for the actual layout of version-dependent Unity objects.

Unity's documentation notes that Player builds omit TypeTrees by default, which can limit generic inspection/dumping. This must be checked in the actual DOW4 files rather than assumed either way. If TypeTrees are absent, investigate the parser's versioned class database and whether the DOW4 IL2CPP metadata can help recover custom type layouts.

Do not hard-code offsets for a Mesh or Texture2D from a different Unity build. Prefer a version-aware parser and validate it against UnityDataTools/AssetStudio/UnityPy outputs.

### 3.6 PPtr object references

Unity serialized objects commonly refer to other serialized objects through `PPtr` rather than raw process pointers. Conceptually:

```text
PPtr<T>
    m_FileID : int
    m_PathID : (version-dependent integer width)
```

`m_FileID` selects the current SerializedFile or an external reference entry; `m_PathID` identifies the object in the target file. Exact integer width and layout are determined by the SerializedFile format version. Cross-file references mean a Mesh cannot always be interpreted from one object payload alone.

## 4. Unity Mesh object model

### 4.1 Unity Mesh is an object, not a standalone file

The target asset is expected to be a serialized Unity `Mesh` object inside a SerializedFile. It is normally connected to renderer and transform context through the Unity object graph. A Mesh can be shared by multiple renderer usages.

Common relevant object types include:

- `GameObject` and `Transform` — model hierarchy and transforms;
- `MeshFilter` and `MeshRenderer` — static mesh use;
- `SkinnedMeshRenderer` — skinned mesh use, materials and ordered bone references;
- `Mesh` — geometry and related mesh metadata;
- `Material` and `Texture2D` — material/texture association.

The actual prefab/model assembly must be discovered from references in the game data. Do not assume a Mesh object by itself describes a complete unit or model.

### 4.2 Common serialized Mesh fields

Depending on Unity serialization version and data path, a Mesh TypeTree may expose fields such as:

```text
Mesh
    m_Name
    m_SubMeshes[]
    m_IndexFormat
    m_IndexBuffer
    m_VertexData
        m_VertexCount
        m_Channels[]
        m_Streams[] (where present in that schema)
        m_DataSize / vertex data bytes
    m_BindPose[]
    m_Skin / bone weights
    m_Shapes (blend-shape data)
    m_CompressedMesh
    m_StreamData
```

This is a field inventory for investigation, not a guaranteed fixed struct. Field presence, spelling, nesting and representation can differ by Unity version and TypeTree.

Suggested parser-neutral C# structures for the decoded data (not raw serialized structs):

```csharp
public sealed record UnityVertexChannel(
    byte Stream,
    byte Offset,
    int Format,
    byte Dimension);

public sealed record UnityVertexStream(
    uint ChannelMask,
    uint Offset,
    uint Stride,
    byte DividerOperation,
    ushort Frequency);

public sealed record UnityMeshSubMesh(
    uint FirstByte,
    uint IndexCount,
    int Topology,
    uint BaseVertex,
    uint FirstVertex,
    uint VertexCount);

public sealed class UnityMeshPayload
{
    public required string Name { get; init; }
    public required int VertexCount { get; init; }
    public required IReadOnlyList<UnityVertexChannel> Channels { get; init; }
    public required IReadOnlyList<UnityVertexStream> Streams { get; init; }
    public required byte[] VertexBytes { get; init; }
    public required byte[] IndexBytes { get; init; }
    public required int IndexFormat { get; init; }
    public required IReadOnlyList<UnityMeshSubMesh> SubMeshes { get; init; }
    public string? StreamedResourcePath { get; init; }
    public ulong StreamedResourceOffset { get; init; }
    public ulong StreamedResourceSize { get; init; }
}
```

The source parser should produce this kind of normalized object only after it has resolved any streamed bytes and interpreted the actual TypeTree. Avoid exposing AssetsTools.NET `AssetTypeValueField` (or UnityPy objects) beyond the parser adapter.

### 4.3 Vertex data and channel descriptors

The raw vertex data is not necessarily an array of interleaved XYZ `float`s. Unity describes vertex attributes using channel metadata. A current-style channel descriptor commonly identifies:

- stream index;
- byte offset within the vertex stream;
- vertex attribute format;
- component dimension.

Stream metadata commonly identifies:

- stream data offset;
- vertex stride;
- channel mask;
- instancing/divider metadata where applicable.

Multiple vertex streams may be used. For each vertex `v`, a channel's byte address is conceptually:

```text
stream.offset + v * stream.stride + channel.offset
```

The attribute decoder must then interpret the channel's format and number of components. Validate the actual field layout from DOW4 TypeTrees or the selected parser's decoded object model.

Unity's public `VertexAttribute` semantic ordering is commonly:

| Semantic slot | Attribute |
|---:|---|
| 0 | Position |
| 1 | Normal |
| 2 | Tangent |
| 3 | Color |
| 4–11 | UV0–UV7 |
| 12 | BlendWeight |
| 13 | BlendIndices |

The public `VertexAttributeFormat` enum includes Float32, Float16, normalised and integer formats. Relevant values in the Unity API include:

| Value | Format | Component bytes |
|---:|---|---:|
| 0 | Float32 | 4 |
| 1 | Float16 | 2 |
| 2 | UNorm8 | 1 |
| 3 | SNorm8 | 1 |
| 4 | UNorm16 | 2 |
| 5 | SNorm16 | 2 |
| 6 | UInt8 | 1 |
| 7 | SInt8 | 1 |
| 8 | UInt16 | 2 |
| 9 | SInt16 | 2 |
| 10 | UInt32 | 4 |
| 11 | SInt32 | 4 |

These are Unity API enum values, not proof that every value appears in DOW4. The parser must support the formats actually found, and must treat normalized formats differently from integer bone-index formats.

For authoritative API semantics, see [Unity Mesh.GetVertexAttributes](https://docs.unity3d.com/ScriptReference/Mesh.GetVertexAttributes.html) and [VertexAttributeFormat](https://docs.unity3d.com/ScriptReference/Rendering.VertexAttributeFormat.html).

### 4.4 Index buffer and submeshes

Unity supports 16-bit and 32-bit mesh index formats. The serialized Mesh may expose an index-format selector plus raw index-buffer bytes. Decode integer endianness according to the SerializedFile/platform schema.

A submesh describes a region of the index buffer and how it should be interpreted. Common fields include:

- first byte offset in the index buffer;
- index count;
- topology (triangles, strip, lines, line strip, points, and sometimes quads in legacy data);
- base vertex;
- first vertex and vertex count;
- local bounds.

The extraction process must preserve all submeshes and their material-slot correspondence. Do not assume every Mesh is one triangle list. For the first RMV2 milestone, triangle-list support is a sensible scope; unsupported topologies must be rejected or deliberately triangulated with tests.

### 4.5 Skinning and skeleton context

Mesh skinning is split across data:

- the Mesh contains bind poses and vertex bone indices/weights (or a version-specific variable-influence representation);
- the `SkinnedMeshRenderer` supplies an ordered bone-reference array and root bone;
- the transform hierarchy defines the bone hierarchy and local transforms.

A vertex's bone index is interpreted against the renderer's ordered bones array, not a global alphabetical or hierarchy sort. Bind-pose matrix layout/convention must be converted carefully to AssetEditor's RMV2 skeleton representation.

Do not assume that a skinned Mesh can be converted by copying weight data alone. The skeleton and renderer context are essential. Keep static Mesh extraction as the first proof; treat skinned conversion as a later explicit capability.

### 4.6 Compressed mesh data

Unity has a compressed Mesh representation separate from archive-level compression. A Mesh may expose packed attribute vectors for positions, UVs, normals, tangents, weights, bone indices and triangles, with bit-size/range metadata required to reconstruct values.

Do not confuse:

- archive/bundle compression (e.g. LZ4/LZMA on archive blocks);
- compressed or packed Mesh attribute representation;
- external/streamed data stored in a `.resS` file.

The console prototype should initially implement the path used by its selected real Mesh. Add compressed Mesh support only when a target sample requires it.

### 4.7 Streamed Mesh data

Some Mesh payload bytes may be stored outside the serialized Mesh object in a companion resource file. The Mesh's streaming metadata commonly supplies a path, offset and size. The path may identify an auxiliary file inside the archive or a related resource source.

A reader must:

1. inspect whether streamed data is referenced;
2. resolve the path in the correct bundle/serialized-resource context;
3. read the requested byte range safely;
4. validate that the data length matches the expected stream layout;
5. keep the source and cache lifetime valid during decoding.

Unity documentation identifies `.resS` as a common storage for streamed texture and mesh data. See the UnityDataTools Player Build and AssetBundle documentation linked above.

## 5. Unity Texture2D object model

Texture2D should be visible in the initial reference tree, but the MVP only needs metadata and source identity. Full pixel decoding/preview can follow later.

Common Texture2D metadata fields may include:

- object name;
- width and height;
- texture format;
- mip count;
- image count and texture dimension;
- texture settings/wrap/filter information;
- inline image data or a streamed-resource reference.

The exact serialized fields and enum values must be read from the actual TypeTree/parser model for the target DOW4 build. Do not assume a particular GPU compression format or pixel layout from the extension or object name. Textures may use platform-specific formats and streamed data.

For the File Explorer descriptor/tooltip, capture only metadata needed for identification and useful display. Do not decode every texture's pixel data during initial indexing.

A normalized metadata record can be as small as:

```csharp
public sealed record UnityTextureMetadata(
    string Name,
    int Width,
    int Height,
    int TextureFormat,
    int MipCount,
    int ImageCount,
    int TextureDimension,
    string? StreamedResourcePath,
    ulong StreamedResourceOffset,
    ulong StreamedResourceSize);
```

Treat fields as optional when absent from a particular serialized version. This is an extraction model, not a promise that all fields exist in every DOW4 Texture2D.

## 6. `.entities` and `.entityheader` files

SteamDB's 4 December 2026 depot snapshot contains thousands of files with these extensions. Their exact format, purpose and relationship to Unity Addressables have not been established by the sources reviewed here.

Do **not** assume they are Unity DOTS Entities data just because the extension is `.entities`. Do not implement a parser for them as part of the first Mesh extraction milestone unless a real test demonstrates that the catalogue/SerializedFile object graph is insufficient to locate or interpret the Mesh.

Investigation path if they later prove necessary:

1. compare paired filenames and sizes;
2. inspect signatures and a small prefix of representative files;
3. search for known asset names/IDs only as a clue, not proof;
4. inspect references to these extensions in recovered IL2CPP/game assemblies;
5. correlate one known unit/model from DoW4 Studio with the data records;
6. document the actual schema and versioning only after multiple samples agree.

## 7. Recommended tools

| Tool | Role | Notes |
|---|---|---|
| [AssetsTools.NET](https://github.com/nesrak1/AssetsTools.NET) | Candidate C# production parser | Verify actual DOW4 compatibility in the CLI prototype. NuGet listed version 3.0.6 as updated 8 December 2026. |
| [UnityDataTools](https://github.com/Unity-Technologies/UnityDataTools) | Official Unity archive/SerializedFile inspection | Use to validate archive headers, object lists, dependencies and metadata independently. |
| [AssetStudio maintained fork](https://github.com/Razviar/assetstudio) | GUI inspection and model-export comparison | Useful to find Mesh objects and compare output. |
| [UnityPy](https://github.com/K0lb3/UnityPy) | Independent Unity parser and mesh extraction comparison | Also cited as a dependency/technology used by Cartographia Imperialis. |
| [DoW4 Studio](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/133) | DOW4-native visual/model/animation reference | Use to identify units and compare results. |
| [Cartographia Imperialis](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/111) | Existing DOW4 extraction/rendering project | Study the published source where useful; it is marked temporary/unsupported and frozen at 0.88.0. |

Do not choose a parser solely from its stated Unity-version support. The acceptance criterion is that it loads the actual local DOW4 catalogue/bundles and produces decoded objects that agree with independent inspection.

## 8. Required validation protocol against a real installation

### 8.1 Capture the target build

Record:

- game root path (local only; do not commit it);
- game executable version/build where available;
- installed catalogue filenames and hashes;
- DOW4 engine/runtime version evidence;
- parser and package versions used;
- bundle path, SerializedFile entry and object ID for each fixture.

A future game update may change bundles or serialized data. Treat the catalogue hash/build identity as part of cache invalidation and test-fixture metadata.

### 8.2 Inspect before decoding

For a candidate bundle:

1. confirm file signature/header (do not infer from `.bundle` extension);
2. list archive entries;
3. identify contained SerializedFiles;
4. inspect SerializedFile format version, endianness, metadata and TypeTree availability;
5. list object types and locate candidate Mesh IDs;
6. inspect external references and AssetBundle dependencies;
7. determine whether streamed resource files are referenced.

Keep the diagnostic report with the prototype output. It should be possible to explain exactly which source file/object produced an RMV2 file.

### 8.3 Cross-check a selected Mesh

Use the same source Mesh in at least one independent tool (UnityDataTools object inspection, AssetStudio, UnityPy, or DoW4 Studio where the UI exposes the same object). Compare:

- object identity/name where available;
- vertex count;
- submesh count and topology;
- index/triangle counts;
- bounds;
- selected position/normal/UV values;
- material-slot count;
- skinning metadata if applicable.

### 8.4 Validate RMV2 result

- Re-open the output with AssetEditor's RMV2 reader.
- Open it in Kitbash.
- Compare its orientation, winding, proportions, bounds and sections with an independent source view/export.
- Record missing features and supported scope honestly.
- Save a small test report (no proprietary game binary data) alongside the test result.

## 9. Implications for the console prototype

The first console milestone should be deliberately narrow but end-to-end:

- input: game root + stable Mesh ID (and usage ID if needed) + output path;
- action: resolve all required game data, decode one static triangle-list Mesh, convert it through AssetEditor's RMV2 implementation;
- output: a `.rigid_model_v2` file readable by AssetEditor;
- diagnostics: source identity, parser version, geometry counts, warnings and any unsupported feature;
- validation: reopen the RMV2 and visually inspect in Kitbash.

Suggested command surface (names may adapt to the chosen CLI library):

```powershell
DawnOfWar4.Extractor.Cli inspect --game-root "<DOW4 install>"
DawnOfWar4.Extractor.Cli list-meshes --game-root "<DOW4 install>" --name "<query>"
DawnOfWar4.Extractor.Cli extract-mesh --game-root "<DOW4 install>" --mesh-id "<stable-id>" --output ".\SelectedMesh.rigid_model_v2"
```

The `list-meshes` output must provide the exact ID used by `extract-mesh`. A display name is not a reliable unique identifier. If multiple renderer usages exist, the CLI must expose them and require an explicit choice.

## 10. Sources and further reading

### DOW4-specific

- [BepInEx at Warhammer 40,000: Dawn of War IV](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/2?tab=description) — engine, IL2CPP and game assembly information.
- [DoW4 Studio](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/133) — catalogue path and model/animation inspection.
- [Cartographia Imperialis](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/111) — DOW4 local asset extraction/rendering implementation.
- [DoW4 ModKit](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/12) — custom model loading ecosystem.
- [SteamDB depot manifest](https://steamdb.info/depot/2272361/manifests/) — dated file inventory.
- [SteamDB hotfix file changes, 1 December 2026](https://steamdb.info/patchnotes/27061036/) — Base catalogue/bundle changes.

### Unity format documentation

- [UnityDataTools — Overview of Unity Content](https://github.com/Unity-Technologies/UnityDataTools/blob/main/Documentation/unity-content-format.md)
- [UnityDataTools — AssetBundle Format](https://github.com/Unity-Technologies/UnityDataTools/blob/main/Documentation/assetbundle-format.md)
- [UnityDataTools — SerializedFile commands](https://github.com/Unity-Technologies/UnityDataTools/blob/main/Documentation/command-serialized-file.md)
- [UnityDataTools — Player Build Format](https://github.com/Unity-Technologies/UnityDataTools/blob/main/Documentation/playerbuild-format.md)
- [UnityDataTools SerializedFile header detector](https://github.com/Unity-Technologies/UnityDataTools/blob/main/UnityBinaryFormat/SerializedFileDetector.cs)
- [AssetRipper SerializedFileHeader](https://github.com/AssetRipper/AssetRipper/blob/master/Source/AssetRipper.IO.Files/SerializedFiles/Parser/SerializedFileHeader.cs)
- [Unity Mesh.GetVertexAttributes](https://docs.unity3d.com/ScriptReference/Mesh.GetVertexAttributes.html)
- [Unity VertexAttributeFormat](https://docs.unity3d.com/ScriptReference/Rendering.VertexAttributeFormat.html)

### Parser implementations

- [AssetsTools.NET](https://github.com/nesrak1/AssetsTools.NET)
- [AssetsTools.NET NuGet package](https://www.nuget.org/packages/AssetsTools.NET)
- [UnityDataTools](https://github.com/Unity-Technologies/UnityDataTools)
- [UnityPy](https://github.com/K0lb3/UnityPy)
- [AssetStudio maintained fork](https://github.com/Razviar/assetstudio)

---

**Maintenance rule:** update this file when a real DOW4 sample disproves or extends any format assumption. Record the game build, catalogue/bundle identity, SerializedFile version, TypeTree availability and parser version alongside every newly confirmed behaviour. Keep plugin architecture and implementation decisions in the companion plan; keep game-format findings here.