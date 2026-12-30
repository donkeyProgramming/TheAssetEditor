# Dawn of War IV extractor prototype

This console app inspects the installed game's UnityFS bundles and provides Mesh object scanning using AssetsTools.NET. The Unity Addressables version-2 catalog is parsed for string keys, locations, and dependency-location closure. Catalog-selected bundle scanning is used for CLI Mesh listing, with explicit physical coverage warnings and an all-physical-bundles override.

## Commands

- `inspect --game-root <path>` inventories the Base catalog, bundles, biome catalogs, and `.entities` sidecars and verifies the binary catalog header.
- `inspect-bundle --bundle <path>` reports the UnityFS and SerializedFile versions, entries, object counts, and Unity class IDs.
- `list-catalog --game-root <path> [--key <string>]` reports catalog key/location counts and physical bundle selection coverage; an optional key prints matching catalog entries.
- `resolve-catalog --game-root <path> --key <string>` prints matching locations and the transitive dependency-location closure.
- `list-meshes --game-root <path> [--name <query>] [--all-bundles true]` scans catalog-selected bundles by default; `--all-bundles true` scans all physical Addressables bundles.
- `extract-mesh --game-root <path> --mesh-id <stable-id> --output <file>` converts a static triangle-list Mesh to RMV2. Unsupported compression, topology, or geometry limits fail explicitly.

Catalog mode resolves `.bundle` internal IDs by safe direct paths or unique physical basenames. If any IDs are unresolved or any physical bundles are not selected, it warns and scans all physical bundles rather than silently omitting possible assets. Missing or unsupported catalogs also trigger a warning and all-physical fallback. Neither mode guarantees a complete asset index: catalog provider runtime transformations/extra data are not interpreted, and unreadable bundles or assets are reported as warnings. See `AiDocumentation/Dow/d4_addressables_v2_evidence.md` for parser provenance, coverage details, evidence, and limitations.

The local demo install validated in `AiDocumentation/Dow/d4_install_validation_2026-12-30.md` uses UnityFS bundle version 8 and SerializedFile version 22. A real `admechskull` Mesh was extracted and round-tripped through AssetEditor's RMV2 reader. No source game payloads are included in this repository.
