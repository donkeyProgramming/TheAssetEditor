# DOW4 demo installation validation (30 Dec 2026)

Target: local Steam demo installation named `Warhammer 40,000 Dawn of War IV Demo`. No game binaries or extracted payloads are committed.

## Observed

- `version.txt`: `7143.120251.2026-12-15T20-11-39`, followed by `2026_11_delivery_painter_demo`.
- Base Addressables catalogue exists at `Addressables/Base/catalog_base.bin` (7,974,799 bytes) with companion `catalog_base.hash` (32 bytes). It is binary, not JSON. Its first words are `0x0DE38942` (Unity Addressables catalog magic), `2` (catalog format version), and `0x24` (meaning unverified; possibly an offset).
- Unity's Addressables source documents this format as `BinaryContentCatalogData` serialized through `BinaryStorageBuffer`; the live source's catalog magic matches the observed first word. The catalog format version 2 means the exact serializer build/version matters; current source is version 3 and rejects nonmatching versions.
- `Addressables/Base` contains 482 `.bundle` files (aggregate about 37.6 GB as installed at validation time).
- Sample bundle headers are `UnityFS`, bundle format version 8, engine `6000.3.23f1`.
- AssetsTools.NET 3.0.6 reads the sampled UnityFS v8 bundles. Sample SerializedFiles report format version 22, Unity `6000.3.23f1`, and TypeTrees enabled.
- One inspected small bundle contains an AssetBundle, GameObject, Transform, MonoBehaviours and a LODGroup. A second contains an AssetBundle, MonoBehaviours and AudioClips plus a `.resource` entry.
- The installed tree contains 521 `.entities` and 521 `.entityheader` sidecars. Sample `.entities` begins with ASCII `DOTSBIN!`, followed by a plausible little-endian version field and `EntityBinaryFi...`; its paired `.entityheader` is binary without a readable magic in its first 48 bytes. Their schemas and relevance to Addressables Mesh discovery are not established.
- Base contains only `catalog_base.bin`; no separate biome catalogs were found under `Addressables` in this demo install.
- Direct bundle scanning found real Unity Mesh objects, including `admechskull` (PathID `5693848521131735481`) in `8552cf51b39d9bbb90213a71dd8353d2.bundle`.
- Direct extraction of that static triangle Mesh succeeded: 740 vertices, one triangle submesh, RMV2 V7 output 29,132 bytes. The generated RMV2 was reread successfully by AssetEditor's `ModelFactory` in the automated test suite.

## Implications / caution

- The UnityFS/SerializedFile research is materially validated for these sample bundles. Do not equate UnityFS version 8 with SerializedFile version 22; the installed sample shows both distinct values.
- The scanner can select bundles from parsed Addressables catalog location internal IDs. CLI and plugin indexing request catalog selection and fall back with a warning to all physical bundles if IDs are unresolved or selection does not account for every physical bundle. The CLI also exposes catalog key listing and transitive dependency-location resolution.
- Some triangle-list meshes with supported Unity vertex formats and in-bundle streamed vertex data can be exported. Recognized skinning and blend-shape fields are rejected, but renderer context and all serialization variants have not been independently verified. Compressed-only geometry, non-triangle topology, missing stream resources and unsupported channels/formats are not handled. Coordinate conversion, winding, materials and visual fidelity remain unverified; RMV2 readback is not a visual acceptance test.
- DOW4 has real `.entities`/`.entityheader` data, with an observed `DOTSBIN!` signature. That is a format clue, not yet a schema; these sidecars have not been needed for the tested Mesh.

## Independent source-buffer and renderer investigation

- The sample's streamed vertex buffer contains 740 interleaved vertices at 44 bytes each: float32 positions, float16x4 normals and tangents, and two float32x2 UV channels. All fourth normal components are zero. The single triangle-list submesh has 2,172 16-bit indices.
- An installation-gated test independently reads the source bytes and compares every position, normal, tangent, tangent-handedness-derived bitangent, UV0, UV1 and index against RMV2 readback. Maximum observed absolute component errors were 0.000972867 for positions, 0.003921628 for directions, and 0.000487268 for UVs; indices matched exactly. These quantify source-local value preservation through the current writer/reader, not coordinate correctness in a reference viewer. Both the production path and this test rely on AssetsTools.NET for bundle/SerializedFile access; the byte interpretation is independent of the production decoder.
- Two local MeshFilters in the sample SerializedFile reference this Mesh. Their GameObjects both have a MeshRenderer, one identical local material reference (PathID `-2899867137697379170`), and uniform local scale approximately 1.0906621; their parent Transform IDs differ. No additional vertex streams are assigned. This is a local-file search, not proof that other bundles contain no additional usages. Parent/world transforms and material contents have not been resolved.
- The pipeline currently decodes the Mesh object in isolation: it does not select or apply either renderer usage, hierarchy transform or material. Thus the current output is source-local geometry with a default material, not a reconstruction of either observed rendered instance. The plan's usage selection, material association, hierarchy/dependency resolution and coordinate/visual acceptance remain open; the two local usages alone do not prove their final world transforms materially differ.
- The new tests explicitly skip when the sample is absent. Set `DOW4_DEMO_ROOT` to a non-default demo installation root to run them. No game content is copied into the repository.
- The manual Kitbash visual comparison required by the plan has not been performed. Automated path opening and source-byte comparisons do not verify coordinate handedness, rendered orientation or visual credibility.

## Plugin integration status

- The built-in plugin mounts read-only Mesh and Texture2D descriptors and opens supported meshes in Kitbash through a hidden in-memory container. A host integration test exercises the `admechskull` handoff and verifies cleanup after the editor closes; it does not render or visually compare the model.
- CLI and plugin Mesh/Texture2D discovery share the pipeline index, with type filtering, progress, cancellation and warnings for unreadable objects or bundles. Both now request catalog-selected bundles; incomplete mapping triggers an all-physical fallback. Texture descriptors include optional dimensions, format and mip count. They do not decode texture pixels, although the Unity object field parser may still read inline payload bytes.
- Indexing and texture metadata reads may be expensive and may produce an incomplete index if individual bundles fail; failures are logged. Catalog provider extra data/runtime internal-ID transformations, asset usages, renderer transforms and dependencies outside the parsed catalog are not resolved. See `d4_addressables_v2_evidence.md` for catalog provenance and exact limitations.
- Extraction is synchronous when a mesh is opened. The installed sample's Mesh-local attribute and index values have an automated independent byte-level comparison, but instance transforms/usages/materials and coordinate convention are not incorporated. RMV2 oversized vertex/index sections are explicitly rejected because current serialization round-trip behavior for arbitrary splitting is not proven. Visual Kitbash inspection, read-only UI interaction checks, usage selection, and broader unsupported-asset detection remain required before treating the plan's acceptance gates as complete.

## Parser package

NuGet's latest stable lookup returned AssetsTools.NET 3.0.6 (published 8 Dec 2026). It successfully parsed the sample bundle and SerializedFile metadata. Production Mesh indexing/extraction uses it for AssetBundle and SerializedFile access; Addressables catalog decoding remains separate.
