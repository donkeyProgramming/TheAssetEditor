# Dawn of War IV Reference Plugin - Code Review

## Remediation status — 2026-12-30

| Status | Finding | Work completed |
| --- | --- | --- |
| Fixed | H1 SystemFolder icon | Restored `SystemFolder` icon handling while retaining virtual-container icons. |
| Fixed | M2 Submesh vertex duplication | Converter now remaps and compacts vertices per submesh; round-trip test updated and passing. |
| Fixed | M3 Descriptor rebuild cost | Added a best-effort descriptor cache keyed by install/catalog/filter/cache schema. |
| Fixed | M6 Virtual-container reverse lookup | Added reverse `PackFile` → path lookup and disposal cleanup. |
| Fixed | M8 Silent demo skips | Added a reusable `D4DemoFactAttribute`; remaining conditional tests use explicit skips or the attribute. |
| Fixed | L5 Catalog offset indexing | CLI now validates location/dependency offsets through `RequireLocation`. |
| Fixed | CLI name ambiguity | `extract-mesh --name` now prints all matches and fails when ambiguous. |
| Fixed | Kitbash manifest dependency | Added `PluginDependsOn=kitbash` to the DOW4 plugin project. |
| Fixed | Solution project visibility | Added plugin and plugin-test projects to `AssetEditor.sln`. |
| Addressed in implementation | M5 UI-thread opening | Extraction remains synchronous because `IFileOpenInterceptor.TryOpen` is synchronous; migration requires a host API change. |
| Still open/manual | M1 Coordinate handedness | No independent visual transform exists in automated tests; Kitbash visual acceptance remains required. |
| Still open | M4 structured scan result | Warning/fallback behavior remains callback-based. |
| Still open | M7 full localization | Menu keys and some plugin strings are localized; settings XAML and direct dialogs retain English text. |
| Deferred by design | Skinned/texture/usage support | Explicit unsupported or default-material behavior remains unchanged. |

### Validation after remediation

#### Test-Explorer fallout resolution — 2026-12-30

The earlier "lots of failures" run was cascading plugin-registration fallout from three integration gaps:

1. `Test.E2EVerification` did not reference the DOW4 plugin project, so `Assembly.Load` could not find `Editors.DawnOfWar4Reference`.
2. The plugin used relative file-icon paths, but plugin assembly context was unavailable during registration.
3. `D4ReferenceMountService` took `IGlobalEventHub`, contrary to the repository's plugin-construction ban.

The fixes were:

- Add the DOW4 project as an E2E test project reference.
- Register DOW4 file icons with absolute `pack://application:...` URIs.
- Remove `IGlobalEventHub` from the mount service constructor and subscription.
- Update built-in plugin dependency expectations and the File-menu test to include valid DOW4 entries.

Final affected-suite validation:

- Pipeline: **49 passed, 0 failed**.
- Plugin: **5 passed, 0 failed**.
- Core virtual-container: **2 passed, 0 failed**.
- UI filtered suites: **42 passed, 0 failed**.
- `AssetEditor/AssetEditor.csproj`: build succeeded.
- `git diff --check`: passed.

Companion to [`DawnOfWarIV_AssetEditor_Plugin_Architecture_and_Plan_v4.md`](DawnOfWarIV_AssetEditor_Plugin_Architecture_and_Plan_v4.md).
Review date: 2026-12-30. Scope: everything uncommitted for the DOW4 feature (pipeline, CLI, plugin, tests, generic host changes). Kitbash was not modified.

## 1. Scope and method

Reviewed by reading the source and the `git diff` of the host, then checking claims against the code. Nothing was re-run for this review. The last validated state was: pipeline tests 49/49, plugin tests 5/5, core virtual-container tests 2/2, UI visibility test 1/1, `AssetEditor.csproj` builds, `git diff --check` clean.

Reviewed areas:

| Area | Location |
| --- | --- |
| Catalog parser | [D4BinaryCatalogV2.cs](../../Editors/DawnOfWar4Reference/DawnOfWar4.AssetPipeline/D4BinaryCatalogV2.cs) |
| Bundle scanner | [D4UnityAssetScanner.cs](../../Editors/DawnOfWar4Reference/DawnOfWar4.AssetPipeline/D4UnityAssetScanner.cs) |
| Mesh decoder | [UnityMeshDecoder.cs](../../Editors/DawnOfWar4Reference/DawnOfWar4.AssetPipeline/UnityMeshDecoder.cs) |
| RMV2 converter | [D4Rmv2Converter.cs](../../Editors/DawnOfWar4Reference/DawnOfWar4.AssetPipeline/D4Rmv2Converter.cs) |
| CLI | [Program.cs](../../Editors/DawnOfWar4Reference/DawnOfWar4.Extractor.Cli/Program.cs) |
| Plugin | [D4ReferenceCommands.cs](../../Editors/DawnOfWar4Reference/Editors.DawnOfWar4Reference/D4ReferenceCommands.cs) and neighbours |
| Host | `Shared.Core` (virtual container, `PackFileService`, `EditorOpenFileService`), `EditorManager`, `Shared.Ui` pack browser |
| Tests | `DawnOfWar4.AssetPipeline.Tests`, `Test.DawnOfWar4Reference`, `Shared.CoreTest`, `Shared.UiTest` |

## 2. Verdict

The pipeline is well structured: parser-neutral mesh model, bounds-checked decoding, explicit rejection of unsupported features (skinning, blend shapes, compressed meshes, oversized sections), and a catalog parser that follows the Addressables 2.7.6 source. The host changes are small and generic.

It is **not merge-ready** for two reasons that have nothing to do with DOW4 itself:

1. A regression in the shared pack-tree icon converter (H1).
2. Unrequested churn in `AssetEditor.sln` (H2).

The plan's acceptance gates are also not all met (section 6). Geometry correctness in Kitbash is unverified.

Severity: **High** = fix before merge. **Medium** = fix or consciously accept. **Low** = cleanup.

## 3. Findings

### High

#### H1. `SystemFolder` containers lose their icon (regression in shared code)

[PackFileToImageValueConverter.cs](../../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/ValueConverters/PackFileToImageValueConverter.cs#L42-L50): the diff *replaced* `case PackFileContainerType.SystemFolder: return IconLibrary.SystemFolderModPackIcon;` with the new `ExternalReference` case instead of adding it. Project (system-folder) roots now fall to `default` and show `MissingIcon`.

Why tests did not catch it: the UI test added for this feature only checks container visibility.

Fix: restore the `SystemFolder` case and add `ExternalReference` and `Transient` next to it. Add a converter test that covers every `PackFileContainerType` value (a theory over `Enum.GetValues`) and asserts the result is not `MissingIcon` for the real types.

#### H2. `AssetEditor.sln` diff is far larger than the three added projects

`git diff --stat` shows +43 / -398 lines. The project list is correct (87 to 90, only the three new projects), but about 33 existing projects lost their `Debug|x86`, `Release|x86`, `Debug|x64` and `Release|x64` configuration lines, and the file header/BOM was rewritten. This looks like a tool rewriting the solution. It changes build configuration for unrelated projects.

Also, `Editors.DawnOfWar4Reference` and `Test.DawnOfWar4Reference` are not in the solution (they build only through `AssetEditor.csproj`'s plugin reference and via direct test invocation). Visual Studio users will not see or run the plugin tests from the solution.

Fix: restore the solution from `HEAD` and re-add the five DOW4 projects with a minimal edit that keeps the existing line endings and configuration blocks.

### Medium

#### M1. Coordinate system and handedness are unverified

[D4Rmv2Converter.cs](../../Editors/DawnOfWar4Reference/DawnOfWar4.AssetPipeline/D4Rmv2Converter.cs) copies Unity positions, normals and tangents straight into `CommonVertex` and keeps the triangle winding. Unity is left-handed; the plan (section 10.4) requires establishing the transform against a known model and checking handedness, winding, normals, tangents and bounds. The Kitbash visual check has not been done, so a mirrored or inside-out model cannot be ruled out. `D4DemoFidelityTests` proves decode determinism, not orientation.

Recommendation: do the manual Kitbash check on the demo sample, then encode the result as a unit test with a hand-made asymmetric mesh.

#### M2. Whole vertex array rebuilt and written once per submesh

[D4Rmv2Converter.cs](../../Editors/DawnOfWar4Reference/DawnOfWar4.AssetPipeline/D4Rmv2Converter.cs#L40-L53): inside the `foreach (var subMesh ...)` loop the full `CommonVertex[]` is built from all positions, and each `RmvModel` carries every vertex. For N submeshes the file is roughly N times larger than needed and unreferenced vertices end up in every section. The 65,536 vertex limit is applied to the whole mesh rather than to the vertices a section actually uses, so some meshes are rejected unnecessarily.

Recommendation: remap each submesh to the vertices it references (compact index remap, preserving triangle order) and apply the limits to the remapped section. This also removes the need for "section splitting" for most inputs. Keep the explicit failure for sections that are still too large.

#### M3. Mount re-indexes every bundle each time, with no cache

`D4ReferenceMountService.MountAsync` runs `D4ReferenceTreeBuilder.Build` on every add, refresh and (if enabled) every startup. For the demo that means opening all 482 bundles (about 37.6 GB on disk, decompressing the serialized files). The plan's cache strategy (settings/lifecycle section) is not implemented. The `id` computed from the catalog write time in `MountAsync` is only logged; it was clearly meant to be a cache key.

Recommendation: persist the descriptor list under `D4ReferencePaths.PluginDataDirectory` keyed by that id and the pipeline version; rebuild only when the key changes or on explicit refresh.

#### M4. Index can be silently partial

- `ScanBundle` swallows every non-cancellation exception per bundle and per asset ([D4UnityAssetScanner.cs](../../Editors/DawnOfWar4Reference/DawnOfWar4.AssetPipeline/D4UnityAssetScanner.cs)), reporting only through the optional `warning` callback. `IndexBundles` returns a plain list, so neither the plugin nor the CLI can tell a complete index from one with failed bundles.
- Catalog mode falls back to scanning all physical bundles on any unresolved ID, unlisted bundle or parse error. That is a safe choice, but the user only sees a log warning and the fallback may silently re-introduce the cost in M3.

Recommendation: return a result object (`Assets`, `FailedBundles`, `Warnings`, `UsedFallback`) and show a one-line summary in the plugin when it is not clean.

#### M5. Opening a mesh runs on the UI thread and the interceptor claims by extension only

`OpenD4MeshCommand.TryOpen` in [D4ReferenceCommands.cs](../../Editors/DawnOfWar4Reference/Editors.DawnOfWar4Reference/D4ReferenceCommands.cs) loads a bundle, decodes, converts and mounts synchronously inside `EditorOpenFileService.OpenFile` ([EditorOpenFileService.cs](../../Shared/SharedCore/Shared.Core/Editors/EditorOpenFileService.cs#L31-L40)). Bundles can be large; the UI freezes during the load.

Related:

- `CanOpen` matches `.d4mesh` by extension. A `.d4mesh` file in any user pack is intercepted and deserialized. It should also check that the file belongs to the mounted reference container.
- `TryOpen` rethrows every failure ("unsupported skinned mesh", "no normals", and so on). The interceptor loop has no try/catch, so a normal "this mesh is not supported" outcome surfaces as an unhandled exception instead of a message. Convert expected `NotSupportedException` and `InvalidDataException` into a dialog and return `true` (handled).

Recommendation: run extraction through `ILongRunningTaskRunner`, then open the editor on completion; catch and show expected failures.

#### M6. Virtual container lookups are O(n)

[VirtualPackFileContainer.cs](../../Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/VirtualPackFileContainer.cs#L48-L49): `GetFullPath` scans the dictionary with `FirstOrDefault(ReferenceEquals)`, and `GetAllFiles` copies the dictionary on every call. The reference container holds tens of thousands of descriptors, and both methods are called from tree building, search and the open path.

Recommendation: keep a reverse `Dictionary<PackFile, string>` (reference comparer) built in the constructor, and return a read-only view or cached copy from `GetAllFiles`.

#### M7. Localization is only partly done

The three menu items use keys in `Language_en.json`, but dialog titles, `MessageBox` captions, exception messages shown to users, the container name and [D4ReferenceSettingsView.xaml](../../Editors/DawnOfWar4Reference/Editors.DawnOfWar4Reference/D4ReferenceSettingsView.xaml) are hard-coded English. `MessageBox.Show` is called directly from commands (D4ReferenceCommands.cs [L36](../../Editors/DawnOfWar4Reference/Editors.DawnOfWar4Reference/D4ReferenceCommands.cs#L36) and [L46](../../Editors/DawnOfWar4Reference/Editors.DawnOfWar4Reference/D4ReferenceCommands.cs#L46)) instead of the host's `IMessageDialogs`, which also makes the commands hard to test.

The localization JSON is embedded correctly by `Directory.Build.props`. The file is named `Language_en.json` while other plugins use `Language_En.json`; harmless on Windows, but align it.

#### M8. Tests can pass without testing anything

Several installation-dependent tests `return;` when the demo install is missing, so they report as passed:
[UnityBundleInspectionTests.cs](../../Editors/DawnOfWar4Reference/DawnOfWar4.AssetPipeline.Tests/UnityBundleInspectionTests.cs#L15) and [D4UnityAssetScannerTests.cs](../../Editors/DawnOfWar4Reference/DawnOfWar4.AssetPipeline.Tests/D4UnityAssetScannerTests.cs#L72). [D4DemoFidelityTests.cs](../../Editors/DawnOfWar4Reference/DawnOfWar4.AssetPipeline.Tests/D4DemoFidelityTests.cs#L178) uses a proper `Skip`. A CI run without the game therefore looks green while covering less.

Recommendation: use the `Skip` pattern consistently (or a small `DemoFact` attribute) so skipped tests are visible. Fixtures that name one specific demo mesh should say so in the test name.

#### M9. Plugin depends on Kitbash at compile time

The plugin references `Editors.KitbasherEditor` and calls `KitbasherPlugin.KitbashEditor` directly. This is the intended route (no Kitbash changes), but the dependency should be declared as a plugin dependency in the generated `plugin.json` (`dependsOn`, see `Editors/Plugin.props`) so a missing Kitbash gives a clear load error instead of a runtime failure. Verify that it is currently declared.

### Low

| # | Finding | Location |
| --- | --- | --- |
| L1 | Dead and duplicated code: unused `maximumIndicesPerSection`, the `MaxIndicesPerSection` check appears twice, and the vertex-count check is repeated inside the loop after the check at the top | [D4Rmv2Converter.cs L23](../../Editors/DawnOfWar4Reference/DawnOfWar4.AssetPipeline/D4Rmv2Converter.cs#L23), [L46-L52](../../Editors/DawnOfWar4Reference/DawnOfWar4.AssetPipeline/D4Rmv2Converter.cs#L46-L52) |
| L2 | Missing tangents produce a zero tangent and a zero binormal (`Cross(normal, 0)`). Fine for untextured output, but should be documented, or tangents derived from UVs | D4Rmv2Converter.cs L62-L67 |
| L3 | `FindAssets` defaults to `AllPhysicalBundles`, while the CLI and plugin pass `Catalog`. A new caller that omits `source` gets the slow, less accurate path | D4UnityAssetScanner.cs `FindAssets` |
| L4 | `SelectCatalogBundles` re-reads and re-parses the 8 MB catalog on every call | D4UnityAssetScanner.cs |
| L5 | CLI indexes `catalog.Locations[offset]` directly in three places; a bad offset throws `KeyNotFoundException` instead of a friendly message | [Program.cs L107](../../Editors/DawnOfWar4Reference/DawnOfWar4.Extractor.Cli/Program.cs#L107), [L142](../../Editors/DawnOfWar4Reference/DawnOfWar4.Extractor.Cli/Program.cs#L142), [L165](../../Editors/DawnOfWar4Reference/DawnOfWar4.Extractor.Cli/Program.cs#L165) |
| L6 | `ReadMesh` guards on `m_CompressedMesh.m_Vertices.m_NumItems` using a dotted path in a single indexer. Confirm AssetsTools.NET 3.0.6 resolves dotted paths; if it returns a dummy field the guard never fires (compressed meshes are still caught by the missing-`m_VertexData` check) | D4UnityAssetScanner.cs `ReadMesh` |
| L7 | `MountVirtualContainer` falls back to `Game.Warhammer3` when no game is active, without saying so | [PackFileService.cs L88-L104](../../Shared/SharedCore/Shared.Core/PackFiles/PackFileService.cs#L88-L104) |
| L8 | `IEditorManager.AttachCloseLease` is a new member on a public plugin-facing interface; any external implementer or mock breaks. Leases are only released from `DestroyEditor`, so confirm every close path (including windowed editors) goes through it | [EditorManager.cs L394-L416](../../AssetEditor.Hosting/EditorManager.cs#L394-L416) |
| L9 | `IFileOpenInterceptor` has no defined ordering and no error isolation; first handler wins | EditorOpenFileService.cs |
| L10 | `Transient` containers use `MissingIcon`; `ExternalReference` reuses the Kitbash "open reference" icon. Acceptable, but dedicated icons would avoid confusion | PackFileToImageValueConverter.cs |
| L11 | `[assembly: InternalsVisibleTo("DawnOfWar4.AssetPipeline.Tests")]` was added to `Shared.Core`. Confirm it is actually needed; it widens an internal surface for one test project | [Assembly.cs](../../Shared/SharedCore/Shared.Core/Assembly.cs) |
| L12 | Add command reads plugin settings twice and passes an empty string as `InitialDirectory` on first use | D4ReferenceCommands.cs `AddD4ReferenceCommand` |
| L13 | `VirtualPackFileContainer.IsReadOnly` and `IsCaPackFile` setters throw. Safe today, but any code that assigns these on every container (for example a bulk "set read-only") would throw | VirtualPackFileContainer.cs |

## 4. What is done well

- Catalog parsing is strict: magic and version checks, bounds checks, cycle detection in string reads, and a hard failure on unsupported key types instead of guessing. The demo catalog resolves all 482 bundles.
- The decoder refuses to drop data silently (skinning, blend shapes, non-triangle topology, extra UV channels, non-finite values, index overflow).
- Path-traversal protection in the scanner (`IsWithin`, `StartsWith(root + separator)`) for both catalog internal IDs and descriptor IDs read from packs.
- Virtual container validates path segments (`..`, `.`, rooted paths), duplicates, and read-only status. Mounting is generic and not tied to DOW4.
- The transient model container is released through a lease tied to the editor lifetime, with failure paths disposing the lease.
- Mount/refresh handles cancellation and a refresh-vs-refresh race without leaving two reference containers mounted.
- The converter output is round-tripped through the real RMV2 reader in tests, and CLI output is deterministic.
- Third-party license entry added for AssetsTools.NET.

## 5. Test coverage assessment

| Area | Coverage | Gap |
| --- | --- | --- |
| Catalog parser | Synthetic fixture plus demo catalog | No malformed-input fuzz (truncated or looping offsets) beyond the few explicit cases |
| Decoder | Unit tests for formats, streams, index ranges, skinning rejection | Channel rejection is tested; no test was found for 32-bit index buffers combined with `baseVertex` |
| Converter | Validation cases and RMV2 round trip | No orientation or winding test (M1); no multi-submesh size test (M2) |
| Scanner | Demo-dependent, some silently skipped (M8) | No test for the fallback and `UsedFallback` behaviour with a synthetic bundle set |
| Plugin | 5 tests for registration and mount behaviour | No test for `OpenD4MeshCommand` error paths (M5), refresh race, or lease release on editor close |
| Host | Two virtual-container tests, one visibility test | No converter test (H1), no `EditorOpenFileService` interceptor test, no `AttachCloseLease` test |
| CLI | Exercised manually and through determinism checks | No automated CLI tests |

## 6. Plan conformance

| Plan item | Status | Note |
| --- | --- | --- |
| Section 5 generic host changes (virtual container, hidden containers, interceptor, close lease) | Done | See H1, M5, M6, L8, L9 |
| Section 6 plugin UI, reference root, `TreeViewFilter.txt` | Done | Settings UI and some strings not localized (M7) |
| Section 7 descriptors and stable identity | Done | |
| Section 8 backend, Addressables v2 catalog resolution | Done | Catalog mode with fallback (M4) |
| Section 9 usage and context resolution (renderer usage, material slots, skeleton) | **Not done** | No `--usage-id`; no usage candidates in `list-meshes`; no material-slot association |
| Section 9.1 `--name` ambiguity handling | Not applicable | `extract-mesh` accepts only `--mesh-id`; `--name` exists only for listing |
| Section 10.3 geometry preservation | Mostly done | Oversized sections are rejected with counts rather than split, which the plan allows |
| Section 10.4 coordinate conversion | **Not verified** | M1 |
| Section 10.5 skinning | Deferred by design | Rejected explicitly, not silently dropped |
| Section 11 Kitbash handoff, no Kitbash changes | Done | Kitbash untouched; visual acceptance check still pending |
| Section 12 textures | Not done | Treated as a non-goal for the first version; mesh material is `default_type` with an empty texture directory |
| Section 14 cache strategy | **Not done** | M3 |
| Acceptance: manual Kitbash visual and handedness check | **Not done** | Needs a person at the UI |

## 7. Open risks

1. Mirrored or inside-out geometry in Kitbash (M1).
2. Startup cost and disk I/O if `AutoMountOnStartup` is enabled on a full (non-demo) installation, which is likely far larger than the 37.6 GB demo (M3).
3. The full game may contain compressed meshes, skinned meshes and 32-bit index meshes that the demo does not exercise. They fail explicitly, which is correct, but the share of unsupported meshes in the real data is unknown.
4. The binary catalog parser is validated against one catalog version (the demo). Later patches may change provider types or key encodings; the parser will throw, and the scanner will fall back to the full scan.
5. Shared-host API additions (`IFileOpenInterceptor`, `AttachCloseLease`, new container types) become part of the plugin SDK surface once merged.

## 8. Recommended next steps

1. Fix H1 and add the converter test over all `PackFileContainerType` values.
2. Restore `AssetEditor.sln` and re-add the DOW4 projects with a minimal diff (H2).
3. Do the manual Kitbash check, then add an orientation unit test (M1).
4. Move mesh opening to the long-running task runner and handle expected failures with a dialog (M5).
5. Compact vertices per submesh (M2).
6. Return a structured scan result and add a descriptor cache (M4, M3).
7. Index `GetFullPath` in the virtual container (M6).
8. Finish localization and replace direct `MessageBox` calls (M7).
9. Make demo-dependent tests skip visibly (M8) and add the missing host and plugin tests from section 5.
10. Clean up the low-severity items (L1-L13).

#### Skinned-mesh geometry-only support — 2026-12-30

Skinned meshes are no longer an immediate hard failure. The strict decoder remains the default and reports the specific skinning field or channel. Callers can explicitly enable `allowGeometryOnly`:

- CLI: `extract-mesh ... --geometry-only true`
- Plugin: a Yes/No prompt retries the selected mesh as static geometry only.
- Compressed skinning fields and Unity vertex channels 12+ are ignored only in explicit geometry-only mode.
- Blend shapes and other unsupported channels remain rejected.

Validated against the live demo mesh `adm_skitarii_corpse_R_leg_LOD0`: strict extraction rejected `m_BindPose`, while geometry-only extraction wrote a 507-vertex, 1-submesh RMV2 file successfully.

#### Oversized-submesh splitting — 2026-12-30

RMV2 conversion now splits source submeshes into bounded RMV2 sections instead of rejecting index counts above 65535. Each chunk uses compacted local vertices, remapped triangle indices, and the source submesh material slot. Validated with `spm_bladeguard_LOD0_Mesh`: an 85,203-index source mesh converted successfully to a 2,153,204-byte RMV2 file.
