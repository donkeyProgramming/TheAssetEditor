# Dawn of War IV Reference Assets Plugin
## Architecture and implementation handover — console prototype first

**Document version:** 4.0  
**Updated:** 30 December 2026  
**AssetEditor source audit carried forward from v3:** `3ee43fc7460a8db8e64670d511f46060f3c436cc` (verify against the implementation checkout before coding)  
**Plugin:** `Editors.DawnOfWar4Reference` (`dawn-of-war-4-reference`)  
**First deliverable:** a standalone C# console application that reads the user's DOW4 installation, extracts a specifically identified Unity Mesh, converts it using AssetEditor's RMV2 model/writer code, and saves a `.rigid_model_v2` file.  
**Final plugin scope:** mount logical DOW4 `Mesh` and `Texture2D` assets as a clearly labelled, read-only reference source in AssetEditor's existing File Explorer; double-clicking a mesh converts it in memory and opens it in the existing Kitbash editor.  
**Hard constraint:** Do not modify the Kitbash tool's code, view model, UI, commands, scene behaviour or interaction model.

> **Audit limitation:** The AssetEditor source findings below are carried forward from the v3 remote audit at the commit shown above. This update reorganises the implementation sequence and separates DOW4 format research; it does not claim a new checkout/build/runtime verification. No actual DOW4 bundle sample is available in this session. Confirm the target SHA against the coding agent's checkout before implementation.

> **Companion document:** All DOW4-specific format research and binary-layout notes belong in [`DawnOfWarIV_File_Formats_and_Extraction_Research.md`](DawnOfWarIV_File_Formats_and_Extraction_Research.md). This architecture/plan document intentionally avoids duplicating those format details.

---

## 1. Executive summary

**The first implementation step is a console prototype, not the AssetEditor plugin.** The prototype must prove the complete technical path against a real DOW4 installation:

1. Read the installed game's catalogue and locate the bundles/dependencies containing a selected Unity Mesh.
2. Resolve the selected Mesh and the renderer context required to interpret it.
3. Decode the source geometry and supported submeshes.
4. Convert the result to AssetEditor's existing RMV2 model representation.
5. Serialize it and write a `.rigid_model_v2` file to a caller-specified output path.
6. Re-open the generated file with AssetEditor's RMV2 reader and inspect it in AssetEditor/Kitbash.

Only after this succeeds should the work proceed to the plugin UI, virtual File Explorer root, and Kitbash in-memory handoff. The console application must use the same reusable extraction/conversion library that the eventual plugin will use; do not create a throwaway parser that must later be rewritten.

### 1.1 Deliverables and order

| Order | Deliverable | Purpose | Gate |
|---|---|---|---|
| 1 | `DawnOfWar4.AssetPipeline` library + `DawnOfWar4.Extractor.Cli` console app | Read DOW4 data, select and extract one Mesh, save valid RMV2 | Must pass before plugin UI work |
| 2 | Automated fixtures and repeatable CLI tests | Lock down parsing, conversion and RMV2 output | Required for prototype acceptance |
| 3 | `Editors.DawnOfWar4Reference` plugin | Reuse the proven pipeline to mount Mesh/Texture2D reference entries | Begins only after CLI acceptance |
| 4 | Small generic AssetEditor host extension | Safe read-only reference and hidden transient containers, distinct root icon | Implement when plugin integration requires it |
| 5 | Kitbash handoff | Convert selected Mesh to RMV2 bytes and open it in existing Kitbash | Must not modify Kitbash |

### 1.2 Important decisions carried forward from the HEAD audit

- **The console prototype owns the first end-to-end proof.** It must create a real RMV2 output file before any File Explorer integration is attempted.
- **Use one shared pipeline.** The CLI and plugin must call the same DOW4 loading, asset resolution, mesh decoding and RMV2 conversion code. The plugin must not contain a second implementation.
- **Do not put DOW4-specific code into Shared.Core.** Keep the game-specific pipeline in a library next to the new plugin; the CLI references that library.
- **The Kitbash view model does not implement `IAcceptsImportedFile` at the audited HEAD.** It implements `IFileEditor`, and its `LoadFile(PackFile)` calls `KitbashSceneCreator.CreateFromPackFile`. Do not use the old “send an imported reference file to the active Kitbash editor” design.
- **Opening an RMV2 file in Kitbash means loading it as the main editable model**, not inserting it into the Reference Meshes group of an already-open scene. If the intended UX changes to inserting a reference object, that is a separate requirement and cannot be solved by modifying Kitbash under the current constraint.
- **A memory-backed `PackFile` is supported**, through `PackFile.CreateFromBytes` and `MemorySource`. But a detached `PackFile` is not enough for Kitbash: the generated file needs a registered container/path context while it is being opened.
- **A plugin cannot implement `IPackFileContainer` and pass it to `IPackFileService.AddContainer`.** The service casts to internal `IPackFileContainerInternal`. A small generic host-side factory is required.
- **Read-only support already exists.** Reuse `IsReadOnly`; do not set `IsCaPackFile=true` to fake read-only semantics.
- **The existing RMV2 GLTF builder is a reference, not a drop-in converter.** Its first-primitive handling and attribute/vertex constraints must not cause data loss in DOW4 conversion.
- **All binary-format details are moved to the companion format document.** The plan only defines what the pipeline must achieve and links to the format specification.

### 1.3 Recommended project shape

Create a game-specific pipeline library and two front ends:

- `DawnOfWar4.AssetPipeline`: reusable DOW4 catalogue/archive/asset reader abstractions, mesh extraction model, conversion and RMV2 serialization adapter.
- `DawnOfWar4.Extractor.Cli`: first deliverable; a console front end to the pipeline, with `inspect`, `list-meshes` and `extract-mesh` commands.
- `Editors.DawnOfWar4Reference`: later plugin front end; tree, settings, commands, icons and in-memory Kitbash opener.

Place these projects together under `Editors/DawnOfWar4Reference/` (or the repository's agreed feature-project location) so the pipeline remains owned by this feature and is not promoted into generic Shared.Core. The exact project-reference graph and target framework must follow the current AssetEditor solution and be proven by building the console app early.

The console app should be useful independently for debugging and regression testing. It must not require AssetEditor to be running. It may reference the AssetEditor assemblies required for RMV2 model construction and serialization.

---

## 2. User workflow and exact interpretation

### 2.1 Mounting the game data

1. User selects **Add Dawn of War IV Game Data…** from the plugin's menu or command.
2. Plugin asks for the game's installation directory.
3. Plugin validates the executable and Addressables data.
4. Plugin reads `TreeViewFilter.txt`.
5. Plugin indexes catalogue locations and discovers Mesh/Texture2D references without eagerly decoding all payloads.
6. Plugin asks the host's generic virtual-container factory to mount the visible descriptors as a read-only external-reference container.
7. The existing File Explorer shows a new root with a distinct reference icon and the text `Dawn of War IV — REFERENCE [Read Only]`.

### 2.2 Browsing

- Only the Unity types named in `TreeViewFilter.txt` are shown.
- Initial filter: `Mesh` and `Texture2D`.
- The plugin may still read other Unity object types internally to resolve GameObjects, transforms, renderers, materials, skeletons, dependencies and external resource streams.
- Bundle names and raw archive files must not be presented as model/texture entries. The tree represents logical Unity assets.

### 2.3 Double-clicking a mesh

The requested wording is “open it in the Kitbash tool”. Based on the current Kitbash implementation, this handover defines that as:

> **Open the converted RMV2 as the main model in a Kitbash editor tab.**

It does not mean importing the mesh as a non-editable reference object into an already-open Kitbash scene. At the audited HEAD there is no `IAcceptsImportedFile` implementation on `KitbasherViewModel`, and the current `LoadReference` path is used for `.variantmeshdefinition` files via `ComplexMeshLoader`.

If the intended UX is instead “add this DOW4 mesh as a reference object to the currently open Kitbash scene”, that is a separate requirement. The current shared contract does not provide that route for a generated RMV2 file without additional generic host/editor integration. It is deliberately not part of this implementation because Kitbash must remain unchanged.

### 2.4 Non-goals for the first version

- Writing anything back to the game installation or original Addressables bundles.
- Exposing raw `.bundle`, `.resS`, `.resource`, `.entities` or `.entityheader` files in the tree.
- Editing Unity assets or writing modified Unity data.
- Recreating DOW4 shaders/materials in full.
- Animation editing, blend-shape editing, terrain, VFX, audio or scene editing.
- Modifying Kitbash or building a second modelling interface.
- Using temporary disk files for the RMV2 handoff.


### 2.5 Console prototype workflow (developer deliverable)

Before the plugin workflow above exists, a developer must be able to run the console application directly:

```powershell
DawnOfWar4.Extractor.Cli inspect --game-root "D:\Games\Warhammer 40,000 Dawn of War IV"
DawnOfWar4.Extractor.Cli list-meshes --game-root "D:\Games\Warhammer 40,000 Dawn of War IV" --name "<query>"
DawnOfWar4.Extractor.Cli extract-mesh --game-root "D:\Games\Warhammer 40,000 Dawn of War IV" --mesh-id "<stable-id>" --output ".\out\SelectedMesh.rigid_model_v2"
```

The exact CLI framework and option spelling may follow repository conventions, but the three capabilities are required. The list command must emit the stable ID consumed by `extract-mesh`. An ambiguous name must never silently choose an arbitrary Mesh. The first milestone is complete only when `extract-mesh` has saved a real DOW4 Mesh as an RMV2 file that AssetEditor can read.

---

## 3. Source audit and evidence ledger

### 3.1 Audit target

The source files below were inspected at the full SHA:

`3ee43fc7460a8db8e64670d511f46060f3c436cc`

This was the latest remote `master` commit I could verify during the 29 December 2026 audit. Pin the implementation and tests to the actual checkout SHA used by the coding agent; do not rely on a moving `master` branch name.

- [Commit `3ee43fc7460a8db8e64670d511f46060f3c436cc`](https://github.com/donkeyProgramming/TheAssetEditor/commit/3ee43fc7460a8db8e64670d511f46060f3c436cc)
- [Repository activity](https://github.com/donkeyProgramming/TheAssetEditor/activity)
- [Live Plugin Developer Guide](https://donkeyprogramming.github.io/TheAssetEditor/Documentation/PluginDeveloperGuide.html)

### 3.2 Status labels

| Status | Meaning |
|---|---|
| **Verified at HEAD** | Directly observed in source pinned to `3ee43fc…`. |
| **Verified in live documentation** | Described by the current public Plugin Developer Guide. |
| **Design proposal** | Recommended new plugin or generic host design; not an existing API. |
| **Requires build/runtime proof** | Needs a local build, AssetEditor runtime, or actual DOW4 installation/bundle. |
| **Unverified game-data assumption** | Plausible from community research, but not proven against actual DOW4 binary files in this audit. |

### 3.3 Current plugin model — verified in live documentation

The live guide states:

- Plugins are built against AssetEditor source; there is no separate SDK or NuGet package contract.
- A plugin can be a built-in plugin under `Editors/` or a folder plugin installed separately.
- The plugin template uses a .NET 10 Windows/WPF project and `Editors/Plugin.props`.
- Registration uses `[assembly: AssetEditorPlugin(...)]`, an `AssetEditorPlugin` implementation, `ConfigureServices`, and `Register(IPluginRegistrar)`.
- `registrar.AddEditor<TViewModel,TView>(...)` registers an editor, and `.AddExtension(...)` associates file extensions with it.
- `IFileEditor` exposes `CurrentFile` and `LoadFile`; AssetEditor calls `LoadFile` when opening a file.
- `IReusableFileEditor` is the mechanism for reusing an empty editor tab. The guide describes Kitbash as reusable, but the audited `KitbasherViewModel` declaration should still be checked in the target checkout if code relies on that interface explicitly.
- `IAcceptsImportedFile` is a generic contract for code to send files to an already-open editor. **The current Kitbash view model does not list this interface.**
- `IUiCommandFactory` can create `OpenEditorCommand`; `Execute(file, preferredEditor)` opens a file in the preferred editor without asking which editor to use.
- `registrar.AddFileIcon(extension, resourcePath)` is the documented pack-tree file icon API; `IPackFileTooltipProvider` provides file tooltips.
- The guide documents no plugin API for selecting an arbitrary pack-root icon.
- The guide recommends not coupling editor plugins directly when a shared contract can be used.

Sources: [Plugin Developer Guide — plugin model and project structure](https://donkeyprogramming.github.io/TheAssetEditor/Documentation/PluginDeveloperGuide.html#what-a-plugin-is), [editor interfaces and opening an editor](https://donkeyprogramming.github.io/TheAssetEditor/Documentation/PluginDeveloperGuide.html#registering-editors), [pack-tree icons and tooltips](https://donkeyprogramming.github.io/TheAssetEditor/Documentation/PluginDeveloperGuide.html#pack-tree-file-icons-tooltips-and-new-files), [using another plugin's code](https://donkeyprogramming.github.io/TheAssetEditor/Documentation/PluginDeveloperGuide.html#using-another-plugins-code).

### 3.4 Current File Explorer and virtual container behaviour — verified at HEAD

The current `FileTreeView.xaml` embeds `PackFileBrowserView`:

- [FileTreeView.xaml at HEAD](https://github.com/donkeyProgramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/AssetEditor/Views/FileTreeView.xaml)

`PackFileBrowserViewModel`:

- Enumerates `IPackFileService.GetAllPackfileContainers()` when constructed.
- Listens for `PackFileContainerAddedEvent` and `PackFileContainerRemovedEvent`.
- Calls `ReloadTree(container)` for added containers.
- Creates a `RootTreeNode(container.Name, container)` and calls `PackFileTreeBuilder.BuildTreeFromFiles(root, container, ...)`.
- Handles double-click through `DoubleClickCommand` and raises `FileOpen(PackFile)`.

Source: [PackFileBrowserViewModel.cs at HEAD](https://github.com/donkeyProgramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/PackFileBrowserViewModel.cs).

`RootTreeNode` stores an `IPackFileContainer Owner`. The tree's XAML displays `[Read Only]` whenever `Owner.IsReadOnly` is true:

- [TreeNode.cs at HEAD](https://github.com/donkeyProgramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/TreeNode.cs)
- [PackFileBrowserView.xaml at HEAD](https://github.com/donkeyProgramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/PackFileBrowserView.xaml)

The pack-tree image converter chooses root icons from `IPackFileContainer.ContainerType`. The current enum contains `Database`, `Normal` and `SystemFolder`. The converter maps those to different built-in icons; unknown values map to a missing icon. It does not expose a plugin callback for root icons:

- [IPackFileContainer.cs at HEAD](https://github.com/donkeyProgramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/Models/IPackFileContainer.cs)
- [PackFileToImageValueConverter.cs at HEAD](https://github.com/donkeyProgramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/ValueConverters/PackFileToImageValueConverter.cs)

**Conclusion:** File Explorer already supports the important read-only label and automatically shows containers registered with the pack-file service. A custom root icon needs a generic container-type/icon extension; do not create a second file browser.

### 3.5 Critical container-integration constraint — verified at HEAD

The current public `IPackFileContainer` interface is not sufficient for a plugin to add an arbitrary implementation to the service:

- `IPackFileContainer` is public and exposes `Name`, `IsReadOnly`, `IsCaPackFile`, `SystemFilePath`, `PackFileSettings`, `ContainerType`, lookup methods and file enumeration.
- `IPackFileContainerInternal` is **internal** and exposes mutation methods such as `AddFiles`, `DeleteFile`, `MoveFile`, `RenameFile`, `SaveFileData` and `SaveToDisk`.
- The concrete `PackFileContainer` class is **internal**.
- `PackFileService.AddContainer(IPackFileContainer)` calls an internal cast to `IPackFileContainerInternal`; an arbitrary plugin implementation of the public interface will fail this cast.
- `IPackFileService.CreateNewPackFileContainer(...)` is a public factory, but it creates and registers a normal editable container immediately. It does not accept a container type, initial file list, read-only flag or “hide from explorer” flag.
- `PackFileContainer.CreateReadOnlyPackFile(...)` exists on the internal class, but the plugin cannot call it because the containing class is internal.

Sources:

- [IPackFileContainer.cs](https://github.com/donkeyProgramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/Models/IPackFileContainer.cs)
- [IPackFileContainerInternal.cs](https://github.com/donkeyProgramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/Models/IPackFileContainerInternal.cs)
- [PackFileContainer.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/PackFileContainer.cs)
- [IPackFileService.cs](https://github.com/donkeyProgramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/IPackFileService.cs)
- [PackFileService.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/PackFileService.cs)

**Conclusion:** v2's proposal to implement a custom `IPackFileContainer` in the plugin was not viable with the current service. Add a generic factory in Shared.Core that creates the internal implementation, populates it before publishing the added event, then registers it. The plugin supplies the metadata and `PackFile` entries; it does not implement the internal container interface.

### 3.6 Read-only enforcement — verified at HEAD, with UI/drag-drop checks still required

The current `PackFileService` checks `IsReadOnly` before:

- adding files,
- deleting a folder or file,
- moving a file,
- renaming a directory or file,
- saving a file,
- saving a pack container.

`SetEditablePack` rejects a read-only container. `PackFileContainer.IsReadOnly` returns true if the container is a CA pack or if its explicit read-only field is true.

The tree XAML displays `[Read Only]` based on the container property. These are useful existing guarantees. The following still need a UI/runtime test: whether all context-menu actions are hidden or disabled for a read-only container, whether drag/drop correctly refuses a move, and whether every write path goes through the guarded service methods.

Source: [PackFileService.cs at HEAD](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/PackFileService.cs), [PackFileBrowserView.xaml at HEAD](https://github.com/donkeyProgramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/PackFileBrowserView.xaml).

Do not set `IsCaPackFile = true` to obtain read-only behaviour. It means the container is a CA pack and affects loading semantics. Use the existing `IsReadOnly` flag through the new generic reference-container factory.

### 3.7 File icon documentation/source discrepancy — needs an E2E check

The live Plugin Developer Guide documents `registrar.AddFileIcon(".extension", resourcePath)` for files in the pack tree. However, the inspected `PackFileToImageValueConverter` currently returns `IconLibrary.FileIcon` for ordinary `NodeType.File` nodes, while it explicitly switches root icons by container type. This suggests either another registration/lookup path is involved or the UI code and documentation are out of sync.

Use `AddFileIcon` for `.d4mesh` and `.d4texture` because it is the documented API, but add an E2E test proving the icon is actually rendered at this HEAD. Do not mark per-file icon support “verified” until the test passes. The root icon requires separate container-type support regardless.

Sources: [Plugin Developer Guide](https://donkeyprogramming.github.io/TheAssetEditor/Documentation/PluginDeveloperGuide.html#pack-tree-file-icons-tooltips-and-new-files), [PackFileToImageValueConverter.cs](https://github.com/donkeyProgramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/ValueConverters/PackFileToImageValueConverter.cs).

### 3.8 Memory-backed PackFile and Kitbash — verified at HEAD

Current `PackFile` exposes:

```csharp
public static PackFile CreateFromBytes(string fileName, byte[] bytes)
    => new(fileName, new MemorySource(bytes));
```

`MemorySource` retains the byte array and implements `IDataSource`. This proves the core can represent an in-memory file.

Sources: [PackFile.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/Models/PackFile.cs), [MemorySource.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/Models/FileSources/MemorySource.cs).

However, the generated PackFile must be discoverable through `IPackFileService`:

- `KitbashSceneCreator.CreateFromPackFile` calls `GetFullPath(file)`.
- It then calls `_modelAssetResolver.Resolve(file)`.
- It calls `GetFullPath(resolvedAsset.GeometryFile)` for the resolved geometry file.
- `PackFileService.GetFullPath(file)` searches registered containers and throws if no container can resolve the file.

Therefore `PackFile.CreateFromBytes` alone is insufficient. The RMV2 file must be placed in a registered, temporary in-memory container with a stable logical path, or the host must provide an equivalent transient PackFile context. The transient container should be hidden from the ordinary File Explorer tree and disposed/unloaded when it is no longer needed.

### 3.9 Current Kitbash behaviour — verified at HEAD

`KitbasherViewModel` implements `IEditorInterface`, `IFileEditor`, `ISaveableEditor` and `IDropTarget<PackFile>`. It does not declare `IAcceptsImportedFile`.

Its `LoadFile(PackFile)` calls `_kitbashSceneCreator.CreateFromPackFile(fileToLoad)` and then focuses the scene (except for `.variantmeshdefinition`).

`KitbashSceneCreator.CreateFromPackFile`:

- Creates a skeleton node and a `MainEditableNode`.
- Creates a reference-mesh group.
- If the extension is `.variantmeshdefinition`, it calls `LoadReference(file)` and returns.
- For other supported models, it resolves the model asset, gets its geometry path, creates model nodes and adds them to the main editable node.
- It sets the Kitbash skeleton using the model header's skeleton name.

`LoadReference(PackFile)` uses `ComplexMeshLoader` and is called for the VMD branch. It is not a generic “insert any RMV2 file as a reference” import API.

Sources:

- [KitbasherViewModel.cs at HEAD](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Editors/Kitbashing/KitbasherEditor/Core/KitbasherViewModel.cs)
- [KitbashSceneCreator.cs at HEAD](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Editors/Kitbashing/KitbasherEditor/Services/KitbashSceneCreator.cs)

**Implementation consequence:** use the documented `OpenEditorCommand.Execute(file, preferredEditor)` route to open the generated `.rigid_model_v2` PackFile in the registered Kitbash editor. Do not implement or call an `IAcceptsImportedFile` path for Kitbash. Confirm the exact Kitbash `EditorId` in the target checkout's plugin registration.

### 3.10 Current RMV2 conversion reference — verified at HEAD

The current `RmvMeshBuilder` used by GLTF-to-RMV has the following behaviour:

- Constructs `RMV2_V7` output with one LOD header in this path.
- Creates one `RmvModel` per glTF logical mesh.
- Uses `mesh.Primitives.First()` for each logical mesh; additional primitives are ignored by this helper.
- Rejects more than `ushort.MaxValue + 1` (65,536) vertices for an individual mesh.
- Reads `VertexPositionNormalTangent`, `VertexTexture1` and `VertexJoints4` — one texture-coordinate set and four joint/weight slots in this path.
- Stores output indices as `ushort[]` and reverses triangle winding.
- Negates X for positions, normals and tangents, computes the bitangent, and recalculates tangent basis.
- If an `AnimationFile` skeleton is supplied, maps GLTF joint nodes to `AnimationFile.Bones` by name and writes the result to a byte bone index.
- Builds weighted vs static material headers depending on whether an animation skeleton is supplied.

The current bone mapping returns `Array.FindIndex` and casts the result to a byte; the new converter must explicitly validate “bone not found” and index-range cases rather than copying this without guards.

Source: [RmvMeshBuilder.cs at HEAD](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Editors/ImportExportEditor/Editors.ImportExport/Importing/Importers/GltfToRmv/Helper/RmvMeshBuilder.cs).

**Conclusion:** Reuse the existing RMV2 model classes, serializer and proven helpers where appropriate, but write a DOW4-specific `UnityMeshToRmv2Converter`. It must preserve all Unity submeshes and validate the target RMV2 constraints. Do not route Unity data through the existing GLTF builder unless the missing primitive/attribute limitations are deliberately addressed.

---

## 4. Architecture decisions

| Area | Decision |
|---|---|
| First deliverable | Standalone `DawnOfWar4.Extractor.Cli` console app that extracts one selected real DOW4 Mesh and saves RMV2. |
| Reusable code | `DawnOfWar4.AssetPipeline` library shared by CLI and plugin. |
| Plugin | New `Editors.DawnOfWar4Reference` plugin, id `dawn-of-war-4-reference`. |
| Deployment | Start as a built-in plugin in the AssetEditor repository while developing generic host support. |
| DOW4-specific code | Catalogue/archive/object parsing, asset identity, mesh extraction, conversion and DOW4 descriptors remain in the feature's pipeline/plugin projects, not Shared.Core. |
| Shared host change | Add a safe virtual reference-container factory and hidden transient-container support only after the console prototype succeeds. |
| Kitbash | No changes. Use `IFileEditor.LoadFile(PackFile)` through `OpenEditorCommand`. |
| Reference data | Always read-only; never set `IsCaPackFile=true`. |
| File tree | Existing `PackFileBrowserView` and `PackFileBrowserViewModel`; no separate explorer. |
| Visible object types | Unity `Mesh` and `Texture2D` by default, configured in `TreeViewFilter.txt`. |
| Tree node files | Lightweight plugin-defined descriptors `.d4mesh` and `.d4texture`; actual source payload remains in game bundles. |
| Unity backend | Start with a C# AssetsTools.NET adapter, but require actual DOW4 sample validation in the console prototype. |
| Mesh conversion | Shared source mesh document → AssetEditor RMV2 object model → RMV2 bytes. |
| Console output | Write RMV2 to an explicit user-specified output path; never change the game installation. |
| Plugin handoff | Add generated RMV2 PackFile to a hidden transient container and open with Kitbash as a normal model document. |
| Textures | List and expose metadata only for MVP; pixel decoding/preview is later work. |
| Format reference | All DOW4 format facts and binary layout notes live in the companion `DawnOfWarIV_File_Formats_and_Extraction_Research.md`. |
## 5. Required generic host changes (not Kitbash changes)

The source audit proves that a virtual external reference container cannot safely be mounted by having the plugin implement `IPackFileContainer`: the service casts to its internal interface. The host therefore needs a small generic API that hides the internal container implementation from plugins.

### 5.1 Add container kinds

Current `PackFileContainerType` values are `Database`, `Normal` and `SystemFolder`. Add a semantically correct value such as:

```csharp
public enum PackFileContainerType
{
    Database,
    Normal,
    SystemFolder,
    ExternalReference
}
```

Do not reuse `SystemFolder` or `Database` for a DOW4 bundle index. They have existing semantics and their own icon/behaviour.

The `PackFileToImageValueConverter` should map `ExternalReference` to a generic external-reference/link icon. The root label already shows `[Read Only]` from `Owner.IsReadOnly`; its name should include the word `REFERENCE` so users can identify its origin even without the icon.

### 5.2 Add a generic virtual-container factory

Add a host-level factory through `IPackFileService` or a dedicated `IVirtualPackFileContainerFactory`. The plugin should not construct internal containers or mutate private service lists.

Proposed conceptual API (adapt naming and types to current code style; this is **new design**, not an existing signature):

```csharp
public sealed record VirtualContainerOptions(
    string Name,
    PackFileContainerType ContainerType,
    bool IsReadOnly,
    bool ShowInFileExplorer,
    IReadOnlyList<NewPackFileEntry> Files);

public interface IVirtualPackFileContainerFactory
{
    IPackFileContainer Mount(VirtualContainerOptions options);
    void Unmount(IPackFileContainer container);
}
```

Required behaviour:

1. Create an internal `IPackFileContainerInternal` implementation inside Shared.Core.
2. Set `Name`, `ContainerType`, `IsReadOnly`, `IsCaPackFile=false`, and logical file path mappings before adding it to the service.
3. Populate all initial files before publishing the container-added event, so `PackFileBrowserViewModel.ReloadTree` sees a complete tree on first load.
4. Do not set the container as the main editable pack.
5. Do not apply the CA game-pack load-order check to an `ExternalReference` or `Transient` container. They are not CA game packs.
6. Unmount through the normal service removal/event/disposal lifecycle.
7. Ensure ordinary pack-file mutations continue to go through existing `IsReadOnly` guards.

### 5.3 Add hidden transient-container support

The generated RMV2 PackFile must be visible to `IPackFileService.GetFullPath`, `GetPackFileContainer` and `IModelAssetResolver`, but it should not appear as a second root in the File Explorer.

The generic factory should support `ShowInFileExplorer=false` for an in-memory transient container. `PackFileBrowserViewModel` must skip such containers both when it initially enumerates them and when it handles `PackFileContainerAddedEvent`.

This is a generic host capability, not a DOW4-specific filter. It is needed because `KitbashSceneCreator` relies on the pack-file service to resolve the generated RMV2 file's path and geometry context.

### 5.4 Why not use `CreateNewPackFileContainer` directly?

At HEAD, `IPackFileService.CreateNewPackFileContainer(...)` creates and registers a normal editable container immediately. It does not support:

- creating it read-only before the added event,
- selecting `ExternalReference` presentation,
- supplying an initial file list before publication,
- hiding transient containers from File Explorer.

It is a useful reference implementation for how the service creates and registers internal containers, but it is not a complete public API for this plugin's needs.

### 5.5 Read-only UI and operations

Keep the existing `IsReadOnly` property and XAML label. Validate that:

- Add, delete, rename, move, replace and save actions are disabled/hidden or safely rejected.
- Drag/drop cannot modify the source container.
- Copying from a reference container to an editable destination may be allowed, but must create a copy in the destination and never change the source.
- `SetEditablePack(referenceContainer)` remains rejected.
- Unmount is allowed and cleans up plugin resources.

Do not modify Kitbash as part of these generic changes.

---

## 6. Plugin UI, reference root and TreeViewFilter.txt

### 6.1 Root appearance

Root label:

`Dawn of War IV — REFERENCE`

Root container properties:

- `ContainerType = ExternalReference`.
- `IsReadOnly = true`.
- `IsCaPackFile = false`.
- `ShowInFileExplorer = true`.
- `SystemFilePath` should not pretend the Unity bundle index is a physical CA pack. Keep the actual game installation/catalogue path in plugin settings/metadata; use a stable virtual identity for the container.

The existing XAML displays `[Read Only]` when `Owner.IsReadOnly` is true. Combined with the root label and generic external-reference icon, this satisfies the reference-source visual requirement.

### 6.2 Child items and icons

Use two lightweight logical file types:

- `.d4mesh` — Unity Mesh descriptor.
- `.d4texture` — Unity Texture2D descriptor.

Register their icons using the documented `registrar.AddFileIcon` API and add an E2E test to prove they show under the currently audited tree renderer. If the current converter path does not honour registered extension icons, fix the generic icon-resolution mechanism rather than introducing a DOW4-only tree view.

Use `IPackFileTooltipProvider` for source metadata. Tooltips must be quick and must not trigger a full mesh/texture decode on the UI thread.

### 6.3 Filter file location and contents

Store the editable file under the user's plugin data directory, for example:

`%LOCALAPPDATA%/AssetEditor/Plugins/dawn-of-war-4-reference/TreeViewFilter.txt`

Ship a default template as a plugin resource and copy it only when no user file exists. Never overwrite a user's file during plugin updates.

Default contents:

```text
# Unity serialized object types visible in the Dawn of War IV reference tree.
# One Unity type name per line. Blank lines and comments are ignored.

Mesh
Texture2D
```

### 6.4 Filter semantics

- Match Unity serialized type/class names after the backend resolves the actual object type.
- Trim whitespace and compare case-insensitively.
- Ignore blank lines and `#` comments.
- Unknown type names should produce a warning, not broaden the filter.
- Missing or invalid file falls back to the safe built-in defaults `Mesh` and `Texture2D`; never interpret an empty file as “show every type”.
- The filter controls **visibility in the tree**, not which Unity objects can be loaded internally. Resolving a mesh can still require GameObject, Transform, MeshFilter, MeshRenderer, SkinnedMeshRenderer, Material, Texture2D, and external-resource objects.
- Refresh/reload should be cancellable and should rebuild descriptors, not eagerly decode payloads.

### 6.5 Tree layout

Suggested logical layout:

```text
Dawn of War IV — REFERENCE  [external-reference icon] [Read Only]
  Meshes
    Base
      <asset display name>.d4mesh
    <Biome / catalogue>
      <asset display name>.d4mesh
  Textures
    Base
      <texture display name>.d4texture
    <Biome / catalogue>
      <texture display name>.d4texture
```

Use catalogue/source grouping only where it is reliable. Do not display hashed bundle names as if they were useful model names. Duplicate names must remain distinguishable using source group and a short stable identifier.

---

## 7. Tree descriptors and identity

Every tree item should be a cheap descriptor, not a copy of the Unity mesh payload.

Proposed descriptor:

```csharp
public sealed record D4ReferenceAssetDescriptor(
    int DescriptorVersion,
    string InstallationKey,
    string CatalogueId,
    string BundleId,
    string SerializedFileId,
    long PathId,
    int ClassId,
    string UnityTypeName,
    string AssetName,
    string? AddressableKey,
    string? UsageContextId);
```

Identity must include the source catalogue/bundle, SerializedFile identity and PathID. Asset names are not unique.

Use `PackFile.CreateFromBytes("<name>.d4mesh", descriptorBytes)` or the current equivalent for descriptor payloads. This is safe because the tree node contains a small plugin-defined token. The actual source Mesh bytes remain in the game bundle and are decoded only after selection.

For textures, use `.d4texture` and store the same object identity plus known dimensions/format if available.

Do not put source `.bundle`, `.resS`, `.resource`, `.entities` or `.entityheader` data into the File Explorer as tree children.

---

## 8. DOW4 asset backend — implementation contract

**Read [`DawnOfWarIV_File_Formats_and_Extraction_Research.md`](DawnOfWarIV_File_Formats_and_Extraction_Research.md) for all game-specific format research.** That companion document owns the evidence and uncertainty around the DOW4 installation layout, Addressables catalogue, bundle/archive container, SerializedFiles, Unity object references, Mesh and Texture2D payloads, streamed resources, IL2CPP metadata and the unresolved `.entities` / `.entityheader` files.

This section only defines the pipeline responsibilities. Do not copy binary offsets or version-dependent Unity structures into this architecture document.

### 8.1 Shared pipeline contract

Keep parser-specific objects out of the console command, tree and conversion layers. Proposed pipeline contract:

```csharp
public interface IDawnOfWar4AssetPipeline : IAsyncDisposable
{
    Task<D4InstallationInfo> InspectInstallationAsync(
        string gameRoot,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<D4MeshCandidate>> FindMeshesAsync(
        D4MeshQuery query,
        IProgress<D4ScanProgress>? progress,
        CancellationToken cancellationToken);

    Task<D4ExtractedMesh> ExtractMeshAsync(
        D4MeshId meshId,
        D4MeshUsageId? usageId,
        CancellationToken cancellationToken);

    Task<byte[]> ConvertToRmv2Async(
        D4ExtractedMesh mesh,
        D4Rmv2ConversionOptions options,
        CancellationToken cancellationToken);
}
```

This is a proposed feature-library API, not an existing AssetEditor contract. Adjust naming to the actual implementation, but preserve the separation between source parsing, normalised mesh data and RMV2 serialization.

### 8.2 Parser selection

Evaluate a C# parser first because both the console app and plugin are C#:

1. **AssetsTools.NET** — first candidate for the production C# backend. Verify the exact package/release against actual DOW4 files in the prototype; do not infer compatibility from the Unity engine version alone.
2. **UnityDataTools** — independent reference and diagnostic tool for checking archives, SerializedFiles and object inventories.
3. **AssetStudio maintained fork** — GUI-based independent model-export comparison.
4. **UnityPy** — independent parser/decoder comparison and a useful reference because a DOW4 community tool uses it.

The console prototype should record which backend version was used. Do not ship Python, AssetStudio or UnityDataTools as hidden runtime dependencies of the plugin.

### 8.3 Indexing and extraction responsibilities

The reusable backend must:

- inspect the installed game and available catalogue groups;
- resolve the catalogue location and bundle dependency chain for a selected asset;
- build stable asset identity from source catalogue/bundle, SerializedFile identity and object ID (not the display name alone);
- resolve required object references and any external resource payloads;
- expose candidates by stable ID and display name;
- resolve renderer usage/context when a Mesh is shared;
- decode only the selected mesh payload during extraction;
- return a parser-neutral `D4ExtractedMesh` to the converter;
- report missing/unsupported data explicitly rather than silently substituting geometry or dropping sections.

### 8.4 Tree filter boundary

`TreeViewFilter.txt` controls which asset types are visible in the eventual File Explorer tree. It does **not** constrain what the backend can load internally. Resolving a Mesh may require non-visible Unity objects. The initial filter remains `Mesh` and `Texture2D`.

### 8.5 Texture metadata boundary

The first plugin release only needs to list Texture2D candidates and expose metadata/tooltips. Pixel decoding and preview are later work. See the companion format document for the texture payload and streaming research.

---

## 9. Resolve a Mesh into a usable model context

A selected Mesh may be shared by multiple scene/prefab usages. The extraction pipeline must distinguish the underlying Mesh object from the context in which it is rendered.

When a candidate is extracted:

1. Resolve the exact Mesh identity selected by the user.
2. Find relevant renderer usages and identify whether the candidate is static or skinned.
3. Resolve the owning model/hierarchy context needed by the selected usage.
4. Resolve material-slot associations where they affect RMV2 section construction.
5. Resolve skeleton context only when implementing skinned conversion.
6. Resolve all source dependencies needed to decode the selected asset.
7. Build one normalised `D4ExtractedMesh` per coherent usage.

### 9.1 CLI selection behaviour

The CLI must support a stable identifier, not rely exclusively on mesh names:

- `list-meshes` outputs a stable mesh ID, display name, source location and usage candidates.
- `extract-mesh --mesh-id <id>` is the deterministic path.
- `--usage-id <id>` selects a specific renderer usage where the mesh is shared.
- `--name <text>` may be offered as a convenience query, but if it matches multiple objects the command must list candidates and fail as ambiguous instead of picking the first match.
- The plugin tree descriptor uses the same stable ID and selection rules as the CLI.

### 9.2 Multiple usages and unsupported contexts

- One unambiguous static usage: proceed.
- Multiple materially different usages: require an explicit usage selection or report the candidates.
- No renderer usage: allow a static mesh-only extraction if the Mesh data is independently valid.
- Skinned usage without a proven skeleton conversion: fail clearly or require an explicit geometry-only option that states skinning will be discarded. Do not silently drop skinning.
- Missing dependencies or external data: report the missing source and stop; do not emit a partial RMV2 as if successful.

The detailed source object relationships and Unity-specific resolution strategy are in the companion format document.

---

## 10. DOW4 Mesh → RMV2 conversion contract

The conversion implementation belongs in `DawnOfWar4.AssetPipeline` and must be shared by the CLI and plugin. The companion format document describes the source Mesh payload; this section describes output behaviour and acceptance criteria.

### 10.1 Pipeline

```mermaid
flowchart TD
    A[CLI mesh selector / plugin .d4mesh descriptor] --> B[Resolve source mesh and usage]
    B --> C[Decode source into D4ExtractedMesh]
    C --> D[Validate supported topology and attributes]
    D --> E[Convert every supported section to AssetEditor RMV2 model objects]
    E --> F[Calculate bounds, offsets, LOD and headers]
    F --> G[Serialize with AssetEditor's RMV2 writer]
    G --> H{Caller}
    H -->|CLI| I[Write .rigid_model_v2 output file]
    H -->|Plugin| J[Create memory-backed PackFile]
```

### 10.2 Normalised source model

Do not let the converter depend directly on AssetsTools.NET or another parser's types. The pipeline should expose a parser-neutral model document containing:

- stable source mesh ID and selected usage ID;
- display name and transform/context information;
- positions, normals, tangents, colours and supported UV channels;
- every supported submesh/section, with topology, indices and material slot;
- bind poses, renderer bone order and vertex weights when skinned support is enabled;
- source bounds and conversion diagnostics;
- explicit coordinate-system metadata.

### 10.3 Geometry preservation requirements

- Preserve every supported triangle-list submesh and its material/section association.
- Do not process only the first primitive or submesh.
- Do not silently discard channels, vertices, indices, material sections or skinning data.
- Validate all source indices and output index ranges.
- If the RMV2 target cannot represent a source feature, return a clear unsupported-feature diagnostic.
- For unsupported topology, either implement a separately tested conversion or reject the source explicitly.
- For oversized geometry, split into valid RMV2 sections/chunks only if triangle order, material assignment and vertex attributes can be preserved; otherwise fail with counts and limits.

### 10.4 Coordinate conversion

Do not copy the GLTF importer’s coordinate conversion blindly. Establish the DOW4-to-RMV2 transform using a known model and compare the output with an independent extraction/reference viewer. Validate handedness, winding, normals, tangents, bounds and nested transforms.

### 10.5 Skinning

Static geometry is the first conversion target. Skinned conversion is a separate acceptance gate because the current AssetEditor RMV2 path uses its own skeleton representation. Do not claim skinned support until bone order, bind poses, weights, influence count and bone-index limits have been validated on a real DOW4 sample. Never cast a missing bone lookup to an unsigned index or silently assign a dummy skeleton.

### 10.6 RMV2 serialization

Use AssetEditor's existing RMV2 model classes and writer from the target checkout. Find and call the actual serializer API; do not invent a `SaveToBytes` method name. The CLI must write the resulting bytes to the exact `--output` path. The plugin later uses the same serializer to produce bytes for its memory-backed handoff.

Round-trip every prototype output through AssetEditor's RMV2 reader. Verify whether a single `.rigid_model_v2` file is sufficient for the tested static case; if the format or current loader requires companion files, document and produce the required output set rather than hiding the dependency.

**Source-format details:** see [`DawnOfWarIV_File_Formats_and_Extraction_Research.md`](DawnOfWarIV_File_Formats_and_Extraction_Research.md).

## 11. Kitbash handoff — no Kitbash changes

### 11.1 Chosen route

1. The plugin's `.d4mesh` dispatcher resolves and converts the Unity Mesh to RMV2 bytes.
2. Create a memory-backed file:

   ```csharp
   var rmvFile = PackFile.CreateFromBytes(
       safeName + ".rigid_model_v2",
       rmv2Bytes);
   ```

3. Register this file in a **hidden transient in-memory container** through the generic host factory. The container must provide a stable logical path and allow `IPackFileService.GetFullPath(file)` / `GetPackFileContainer(file)` to resolve it.
4. Create `OpenEditorCommand` from `IUiCommandFactory` and call `Execute(rmvFile, <Kitbash EditorId>)`.
5. AssetEditor opens the file through Kitbash's existing `IFileEditor.LoadFile(PackFile)` method.
6. Kitbash loads the generated RMV2 as the main editable model via its existing `KitbashSceneCreator.CreateFromPackFile` path.

### 11.2 Do not use `IAcceptsImportedFile`

The audited `KitbasherViewModel` does not implement `IAcceptsImportedFile`. Do not add an extension, partial class, reflection path or Kitbash-specific command to emulate it. The documented generic `OpenEditorCommand` route is the correct path for the chosen “open as a Kitbash document” behaviour.

### 11.3 Why the transient container is necessary

The current Kitbash loader calls the pack-file service for logical paths and model asset resolution. `PackFileService.GetFullPath` finds the path by searching registered containers and throws when no container recognises the `PackFile`. Therefore a detached `PackFile.CreateFromBytes` object cannot be assumed to work.

The hidden transient container must:

- exist before `OpenEditorCommand.Execute`,
- hold the RMV2 `PackFile` and any required companion files,
- have a stable logical path that cannot point into the DOW4 installation,
- be non-editable as a game source and not selected as the main editable pack,
- stay alive for as long as Kitbash or the resolver needs the file context,
- be unloaded/disposed at a safe lifecycle point.

The generic factory should support `ShowInFileExplorer=false` for this reason.

### 11.4 Kitbash output/save behaviour

The current `KitbashSceneCreator` derives `_saveSettings.OutputName` from the resolved file path. The exact save/export behaviour for a transient PackFile must be tested. Ensure the generated logical path cannot cause output to be written into the DOW4 installation or plugin binary folder. The user should save/export to an explicit editable destination using existing Kitbash behaviour.

### 11.5 Handoff tests

- `OpenEditorCommand.Execute(file, KitbashEditorId)` resolves the intended editor without a picker.
- Kitbash receives a `.rigid_model_v2` PackFile and loads it as the main editable model.
- The transient PackFile is resolvable through `GetFullPath` and `IModelAssetResolver`.
- The transient container is hidden from the File Explorer.
- Kitbash itself has no source changes.
- No `.rmv2`, `.rigid_model_v2`, `.obj`, `.fbx`, `.gltf` or `.glb` temporary file is written to disk.
- A Kitbash save/export cannot write into the DOW4 game directory.
- On conversion failure, no Kitbash tab is opened and no transient container is leaked.
- On editor close, transient resources are released without invalidating a still-open Kitbash model.

---

## 12. Texture behaviour

MVP:

- Texture2D items appear only when `Texture2D` is in `TreeViewFilter.txt`.
- Use `.d4texture` descriptors and a distinct icon.
- Tooltip includes dimensions, texture format, mip count, source catalogue/bundle and stable object id where known.
- Read metadata during indexing; decode pixel bytes only on demand.
- Do not modify the existing Texture Editor.

A later phase may route a decoded texture to an existing texture viewer via an in-memory PackFile, but that is not required for the mesh-to-Kitbash milestone.

---

## 13. Proposed plugin and host project layout

### 13.1 Feature projects and console prototype

Keep the CLI, reusable parser/converter library and eventual plugin together as one feature. The exact folder names can follow repository conventions, but preserve these project boundaries:

```text
Editors/
  DawnOfWar4Reference/
    DawnOfWar4.AssetPipeline/
      Installation/
      Addressables/
      Archives/
      SerializedAssets/
      AssetResolution/
      Mesh/
      Conversion/
      Rmv2/
      Diagnostics/
      DawnOfWar4.AssetPipeline.csproj

    DawnOfWar4.Extractor.Cli/
      Commands/
        InspectInstallationCommand.cs
        ListMeshesCommand.cs
        ExtractMeshCommand.cs
      Program.cs
      DawnOfWar4.Extractor.Cli.csproj

    Editors.DawnOfWar4Reference/
      DawnOfWar4ReferencePlugin.cs
      Settings/
      Commands/
      Tree/
      Icons/
      Data/
        TreeViewFilter.txt
      Editors.DawnOfWar4Reference.csproj

    Test.DawnOfWar4.AssetPipeline/
    Test.DawnOfWar4Reference/
```

**Project responsibilities:**

- `DawnOfWar4.AssetPipeline`: all non-UI game file reading, asset selection/resolution, source mesh normalisation and RMV2 conversion. No WPF or File Explorer dependencies.
- `DawnOfWar4.Extractor.Cli`: thin command-line interface over the pipeline. It must not contain duplicate parsing or conversion logic.
- `Editors.DawnOfWar4Reference`: plugin UI, settings, descriptors, tree mounting and Kitbash document opening. It calls the same pipeline APIs as the CLI.
- Tests: parser fixtures and deterministic conversion tests belong with the pipeline; host/UI integration tests belong with the plugin/host integration.

The pipeline may reference the minimum AssetEditor assemblies required to construct and serialize RMV2. The console project should not reference the full WPF application unless unavoidable. First prove the project-reference graph and target frameworks with a clean build. If RMV2 serialization is trapped in a WPF-dependent assembly, isolate the smallest reusable RMV2 serialization dependency rather than copying its code.
### 13.2 Generic host changes

Expected Shared.Core / Shared.Ui changes (names may be adapted to existing conventions):

```text
Shared/SharedCore/Shared.Core/PackFiles/
  IPackFileService.cs                         # virtual container factory surface
  PackFileService.cs                          # internal factory + lifecycle
  Models/IPackFileContainer.cs                # ExternalReference kind / show-in-tree metadata
  Models/Containers/PackFileContainer.cs      # internal implementation metadata

Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/
  PackFileBrowserViewModel.cs                 # skip hidden transient containers
  ValueConverters/PackFileToImageValueConverter.cs  # ExternalReference root icon
```

The plugin should not reference internal container types. All DOW4-specific functionality remains inside `Editors.DawnOfWar4Reference`.

### 13.3 Plugin registration

Use the current documented plugin pattern:

- `[assembly: AssetEditorPlugin(typeof(DawnOfWar4ReferencePlugin))]`
- `PluginInfo("dawn-of-war-4-reference", ...)`
- `ConfigureServices` for parser, index, conversion and mount services.
- `Register` for the editor handling `.d4mesh`, commands, file icons and menu entries.

The project should follow the current template and target framework from the live Plugin Developer Guide (`net10.0-windows`, WPF, `Editors/Plugin.props`). Pin its AssetEditor source/submodule dependency to the audited or implementation commit.

---

## 14. Settings and lifecycle

Persist through the current plugin settings system:

- `GameInstallPath`.
- `AutoMountOnStartup` (default false).
- Selected catalogue groups (Base initially; biomes optional after validated).
- Optional `ShowCatalogueGroups`.

Keep `TreeViewFilter.txt` as an editable external user-data file, not only an embedded resource or JSON setting.

### Mount lifecycle

- Validate game root and catalogue files.
- Load filter with safe defaults.
- Build an index in a cancellable background task.
- Mount the external-reference container only after the initial descriptor set is ready; avoid showing a half-populated root.
- On refresh, build the new index before replacing the old mount.
- On unmount, remove container and dispose bundle handles/caches.
- On game path missing, keep the saved path and show a clear “not found / relocate” state.
- On AssetEditor shutdown, dispose all parser and cache resources.

### Cache strategy

- Cache catalogue/dependency/object metadata, keyed by game build/catalogue hashes.
- Do not cache the complete decompressed bundle set.
- Lazy-read Mesh, Texture2D and external resource payloads.
- Bound decompressed bundle cache size and evict least-recently-used entries.
- Descriptor identity must be stable for the same installation/catalogue revision.

---

## 15. Implementation plan — console prototype first

**Do not begin File Explorer or plugin UI work until Phase 0 has produced a valid RMV2 file from a real DOW4 Mesh.** The console prototype is not disposable: its extraction and conversion implementation becomes the backend used by the plugin.

### Phase 0 — Console extraction prototype (first step / hard gate)

Create the reusable pipeline library and the console app first. Keep all work independent of the AssetEditor UI and plugin host.

#### 0A. Create the console application and pipeline skeleton

- Create `DawnOfWar4.AssetPipeline` and `DawnOfWar4.Extractor.Cli` under the feature folder.
- Add the CLI commands `inspect`, `list-meshes` and `extract-mesh` with help, cancellation and structured diagnostics.
- Establish the minimum project-reference graph and target framework needed to use AssetEditor's RMV2 model/writer code.
- Locate the exact RMV2 model classes, serializer/writer and reader in the implementation checkout. A synthetic RMV2 fixture may be used as a focused writer test, but it is not a substitute for reading a real DOW4 asset.
- Build the empty CLI and pipeline projects on a clean checkout.

**Exit 0A:** the console application builds and exposes the required command surface. No Kitbash, File Explorer or host-container changes.

#### 0B. Load and inspect a real DOW4 installation

- Implement `inspect` to validate the game root and report discovered catalogues/build information.
- Implement `list-meshes` to enumerate real Mesh candidates from a small selected catalogue/bundle scope.
- Use the companion format document as research guidance, but treat the installed game files as ground truth.
- Select and record one deterministic sample Mesh identity. Prefer a stable object identity/addressable location over a non-unique display name.
- Record parser package/version, bundle identity, SerializedFile identity, object ID, type metadata availability and dependency list.
- Cross-check the same source Mesh with UnityDataTools and/or AssetStudio/UnityPy.

**Exit 0B:** the console app can locate and describe one known real Mesh, and an independent tool can identify the same object.

#### 0C. Extract and normalise one Mesh

- Implement the selected parser adapter in `DawnOfWar4.AssetPipeline`.
- Resolve all required bundle and object dependencies for the selected Mesh.
- Resolve a renderer usage if necessary; if there are multiple distinct usages, require an explicit usage selector.
- Decode the selected source Mesh into the parser-neutral `D4ExtractedMesh` representation.
- Start with a static triangle-list Mesh. Preserve all supported submeshes and material-slot boundaries.
- Add streamed-resource or compressed-mesh handling only when the selected real sample requires it; do not write speculative code for unobserved variants.
- Log vertex count, submesh count, topology, index range, bounds, supported attributes and any unsupported feature.

**Exit 0C:** extracted geometry agrees with an independent tool on vertex count, index/triangle count, bounds and representative vertex/index samples.

#### 0D. Convert and save RMV2

- Implement `D4ExtractedMesh` → AssetEditor RMV2 conversion in the shared pipeline.
- Reuse AssetEditor's RMV2 classes and writer; do not use the existing GLTF builder blindly.
- Preserve every supported submesh/section; explicitly fail on unsupported topology or unsupported data.
- Establish coordinate conversion and winding from comparison with an independent export/reference.
- Write the result to the exact `--output` path as `.rigid_model_v2`.
- Do not write anything into the DOW4 installation.

**Exit 0D:** a real DOW4 Mesh is extracted, converted and saved as a valid RMV2 output file.

#### 0E. Validate the output end-to-end

- Re-open the generated file using AssetEditor's RMV2 reader.
- Open the result manually in AssetEditor/Kitbash using the normal file-opening path.
- Compare the result against DoW4 Studio and/or an independent AssetStudio/UnityPy export.
- Confirm geometry, winding, normals, bounds, UVs, submesh/material section counts and transforms.
- Record known limitations (for example static-only if skeleton conversion is not yet proven).
- Check that repeated runs are deterministic for the same source selection.

**Phase 0 acceptance criteria:**

1. One command can identify a specific Mesh in a real local DOW4 installation.
2. The app resolves all data required to decode that Mesh.
3. The app saves a `.rigid_model_v2` file to a user-selected output path.
4. AssetEditor's reader successfully reads the saved file.
5. The model opens in Kitbash and is visually credible against an independent reference.
6. No source game files are modified.
7. Unsupported features cause clear errors; no silent geometry loss.
8. The parser and converter live in the reusable pipeline library, not in CLI-only code.

**Stop condition:** if the selected DOW4 bundle cannot be parsed, object references cannot be resolved, or the RMV2 output cannot be loaded, stop and resolve that issue before beginning plugin/File Explorer work.

### Phase 1 — Stabilise the shared pipeline

- Convert prototype code into clean service abstractions with cancellation, diagnostics and deterministic IDs.
- Add fixture-based tests for discovered catalogue, bundle and Mesh samples (respect asset redistribution restrictions; do not commit copyrighted game payloads).
- Add CLI commands/help text and robust ambiguity/error handling.
- Verify dependency licenses and package versions.
- Define the public API consumed by the future plugin.

**Exit criteria:** pipeline APIs are independent of the console command and usable by another front end; tests pass without requiring the full game installation where fixtures are available.

### Phase 2 — Plugin skeleton and fake reference UX

- Create `Editors.DawnOfWar4Reference` and its test project from the current plugin template.
- Add settings and Add/Remove/Refresh commands.
- Add `TreeViewFilter.txt` creation, parsing, diagnostics and reload.
- Register `.d4mesh` / `.d4texture` icons (prove the icon registry path with an E2E test).
- Create fake Mesh and Texture2D descriptors for UI testing.
- Do not yet bind the full DOW4 asset index to the File Explorer.

**Exit criteria:** plugin loads; filter works; fake descriptors can be presented through the chosen host integration without touching game data.

### Phase 3 — Generic host reference/transient containers

- Implement the generic Shared.Core factory for read-only external-reference containers.
- Add a semantically correct `ExternalReference` root kind and icon.
- Add hidden transient container support for in-memory RMV2 files.
- Ensure container contents are populated before the added event is published.
- Ensure hidden containers are excluded from both initial File Explorer enumeration and container-added event handling.
- Verify mutation guards, drag/drop, editable-pack selection and lifecycle.

**Exit criteria:** fake reference root is visibly read-only with its own icon; hidden transient RMV2 is resolvable by the pack-file service but not shown as another tree root.

### Phase 4 — Connect real DOW4 indexing to the plugin tree

- Reuse the same pipeline library/API proven by the CLI.
- Add game installation selection and validation.
- Index catalogues and Mesh/Texture2D descriptors without eagerly decoding all payloads.
- Apply `TreeViewFilter.txt` to visible descriptor types only.
- Add tooltips with stable source IDs and metadata.
- Support refresh, cancellation and mount/unmount lifecycle.

**Exit criteria:** a real DOW4 installation populates the existing File Explorer with correctly identified Mesh/Texture2D items; counts and IDs agree with CLI output.

### Phase 5 — In-memory Kitbash opening

- On `.d4mesh` double-click, call the shared pipeline to extract and convert the selected Mesh.
- Create a memory-backed `.rigid_model_v2` PackFile.
- Register it in a hidden transient container with a stable virtual path.
- Open it via `OpenEditorCommand` using the Kitbash editor ID.
- Verify Kitbash path resolution, output path and transient lifetime.
- Do not modify Kitbash source code.

**Exit criteria:** double-clicking a real Mesh opens its converted model as the main editable model in Kitbash, without a temporary disk file or Kitbash changes.

### Phase 6 — Texture metadata and hardening

- Read Texture2D dimensions/format/mips and display useful tooltips.
- Add cache eviction, cancellation, recovery and diagnostics.
- Validate multiple catalogue groups/biomes where practical.
- Run plugin tests, AssetEditor E2E verification and manual read-only checks.

**Exit criteria:** Mesh and Texture2D reference browsing is stable, filter updates and mount/unmount lifecycle are reliable.

### Phase 7 — Skinned meshes (conditional)

- Use the CLI first to extract a representative skinned DOW4 Mesh.
- Validate the source skeleton/weights and current RMV2 skeleton representation.
- Implement skinning conversion only when there is a proven mapping strategy.
- Add tests for missing/duplicate bone names, bind-pose correctness, influence counts and maximum bone indices.

Do not claim skinned-mesh support until this phase passes. Static mesh support must not silently pretend to be rigged support.
## 16. Test plan

### 16.1 Console prototype and pipeline (highest priority)

- CLI prints help/version and validates required arguments.
- Installation inspection succeeds for a real DOW4 root and fails clearly for an invalid root.
- Mesh listing emits deterministic IDs and does not assume names are unique.
- Ambiguous `--name` query reports candidates and does not select the first match.
- `--mesh-id` selects the exact same object across repeated runs against the same game build.
- Required dependencies resolve across bundles/SerializedFiles.
- Missing dependencies, streamed data or unsupported fields result in explicit diagnostics.
- A known static Mesh decodes to expected vertex/index/submesh counts.
- Every supported submesh survives conversion.
- UInt16/UInt32 source indices and base-vertex handling are correct where present in fixtures.
- Vertex attributes and representative samples agree with an independent extractor.
- Bounds and winding agree with the independent reference.
- RMV2 output is written to the requested path and does not alter the game directory.
- AssetEditor's RMV2 reader can re-open the output.
- The output can be opened manually in Kitbash.
- Running extraction twice yields equivalent RMV2 output or a documented deterministic difference.
- A source sample containing unsupported topology/skin data fails clearly rather than silently losing it.

### 16.2 Shared conversion tests

- Static triangle mesh.
- Multiple submeshes/material sections.
- Missing normals/tangents (documented fallback or explicit rejection).
- Multiple UV channels (preserve what the target RMV2 supports; reject loss where required).
- Negative determinant transform.
- Invalid source index and base-vertex range.
- Unsupported topology.
- Empty mesh / zero triangles.
- Exactly at and just above supported RMV2 vertex/index limits.
- Large-mesh splitting preserves every triangle and section.
- RMV2 serialization round-trip.
- Coordinate/winding test using a known asymmetric sample mesh.
- Skinned input remains unsupported until a skeleton strategy is accepted; no silent weight discard.

### 16.3 Virtual container and File Explorer

- Mount a fake reference container; root appears exactly once.
- Root has `ExternalReference` icon and label `Dawn of War IV — REFERENCE`.
- `IsReadOnly=true` produces the existing `[Read Only]` indicator.
- Root never becomes the editable pack.
- Add/delete/rename/move/replace/save are unavailable or rejected.
- Drag/drop cannot modify the reference source.
- Hidden transient container does not appear in File Explorer.
- Files in the transient container resolve through `GetFullPath` and `GetPackFileContainer`.
- Unmount removes the visible root and disposes resources.

### 16.4 Filter tests

- Defaults to Mesh and Texture2D.
- Blank lines and comments are ignored.
- Case/whitespace normalisation is deterministic.
- Unknown types are reported and ignored.
- Missing/invalid file falls back to safe defaults.
- Empty file does not mean “show all types”.
- Filter controls visibility, not internal dependency loading.

### 16.5 Plugin backend tests

- Same source Mesh ID listed by CLI and plugin resolves to the same source object.
- Plugin metadata/index counts agree with CLI output.
- Addressables/catalogue dependency traversal is cancellable.
- Bundle cache stays within configured memory budget.
- Texture2D metadata is read without decoding all pixels.
- Refresh preserves the old mount until the replacement index is ready.

### 16.6 Kitbash handoff

- Generated PackFile has `.rigid_model_v2` extension and valid RMV2 bytes.
- Kitbash editor ID resolves correctly.
- `OpenEditorCommand` opens the intended Kitbash editor without a picker.
- `KitbashSceneCreator` can get the virtual full path and resolve the generated model/geometry.
- Mesh appears as the main editable model, consistent with current Kitbash implementation.
- No `IAcceptsImportedFile` route is used.
- No temporary file appears in `%TEMP%`, plugin data or game folder.
- Output path cannot point into the game installation.
- Conversion failure does not open a blank Kitbash tab.
- Multiple opens do not reuse/overwrite the wrong transient file.
- Transient container cleanup does not break a still-open Kitbash tab.
- Kitbash source files are unchanged from the implementation target commit.
## 17. Risks and unresolved questions

| Risk / assumption | Current status | Required action |
|---|---|---|
| DOW4 bundles can be read by chosen AssetsTools.NET version | Unverified against actual game bytes | Prove with a real installed bundle in Phase 0 console prototype. |
| TypeTrees are present or can be reconstructed | Unverified | Inspect actual SerializedFile metadata during the console prototype; see companion format research. |
| DOW4 Mesh data fits expected Unity Mesh schema | Likely, not binary-validated | Decode a real sample and compare against independent tools in Phase 0. |
| Custom plugin implementation of `IPackFileContainer` can be mounted | **False at HEAD** | Use a generic host-side factory that creates internal containers. |
| Existing read-only behaviour is available | Verified at HEAD | Use `IsReadOnly`; test context-menu and drag/drop behaviour. |
| Root icon can be registered through plugin `AddFileIcon` | Not supported by documented API; root converter uses `ContainerType` | Add `ExternalReference` container type and converter icon. |
| Child file icons work through `AddFileIcon` | Documented but current converter path needs reconciliation | E2E test the exact icon in current UI. |
| `PackFile.CreateFromBytes` exists | Verified at HEAD | Use for descriptor and RMV2 bytes. |
| Detached memory PackFile is enough for Kitbash | **False as a safe assumption** | Register it in hidden transient container; test resolver/path behaviour. |
| Kitbash implements `IAcceptsImportedFile` | **False at HEAD** | Use `IFileEditor` + `OpenEditorCommand`. |
| RMV2 opened in Kitbash becomes a reference mesh | **False for the observed code path** | It loads as the main editable model. Reference loading is the `.variantmeshdefinition` branch. |
| DOW4 skeleton maps to current RMV2 skeleton | Unverified | Keep the console prototype static-mesh-first; validate skinning separately. |
| Existing GLTF builder handles all Unity submeshes | **False** | New converter must preserve all submeshes. |
| RMV2 converter coordinate flip matches Unity | Unverified | Test a known game mesh. |
| No disk temp needed | Architecturally feasible; runtime not yet proven | Verify in Phase 0/5 and check filesystem. |

### Questions that must be answered during implementation

1. Does a real DOW4 Mesh reference require one renderer usage or several possible contexts?
2. Are the relevant meshes static, skinned or both, and can the existing RMV2 skeleton model represent them?
3. Does the chosen Unity parser correctly read the actual DOW4 build and its Addressables layout?
4. Can the hidden transient container provide all model/geometry path resolution Kitbash needs without becoming the editable pack?
5. Does Kitbash's current save/export workflow work safely when the source PackFile came from a hidden in-memory container?
6. Does the current `AddFileIcon` implementation actually render extension-specific icons with the current File Explorer converter?

---

## 18. Source map for the implementation agent

### 18.1 AssetEditor current HEAD

All source links below are pinned to `3ee43fc7460a8db8e64670d511f46060f3c436cc` to make the audit reproducible.

**Repository and plugin guide**

- [Current audited commit](https://github.com/donkeyProgramming/TheAssetEditor/commit/3ee43fc7460a8db8e64670d511f46060f3c436cc)
- [Live Plugin Developer Guide](https://donkeyprogramming.github.io/TheAssetEditor/Documentation/PluginDeveloperGuide.html)
- [Plugin template / HelloEditor](https://github.com/donkeyProgramming/TheAssetEditor/tree/3ee43fc7460a8db8e64670d511f46060f3c436cc/Editors)

**File Explorer and container plumbing**

- [FileTreeView.xaml](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/AssetEditor/Views/FileTreeView.xaml)
- [PackFileBrowserView.xaml](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/PackFileBrowserView.xaml)
- [PackFileBrowserViewModel.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/PackFileBrowserViewModel.cs)
- [TreeNode.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/TreeNode.cs)
- [PackFileToImageValueConverter.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/ValueConverters/PackFileToImageValueConverter.cs)
- [IPackFileContainer.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/Models/IPackFileContainer.cs)
- [IPackFileContainerInternal.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/Models/IPackFileContainerInternal.cs)
- [PackFileContainer.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/PackFileContainer.cs)
- [IPackFileService.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/IPackFileService.cs)
- [PackFileService.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/PackFileService.cs)
- [PackFile.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/Models/PackFile.cs)
- [MemorySource.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Shared/SharedCore/Shared.Core/PackFiles/Models/FileSources/MemorySource.cs)

**Kitbash and RMV2**

- [KitbasherViewModel.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Editors/Kitbashing/KitbasherEditor/Core/KitbasherViewModel.cs)
- [KitbashSceneCreator.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Editors/Kitbashing/KitbasherEditor/Services/KitbashSceneCreator.cs)
- [RmvMeshBuilder.cs](https://github.com/donkeyprogramming/TheAssetEditor/blob/3ee43fc7460a8db8e64670d511f46060f3c436cc/Editors/ImportExportEditor/Editors.ImportExport/Importing/Importers/GltfToRmv/Helper/RmvMeshBuilder.cs)

### 18.2 Unity tooling

- [AssetsTools.NET](https://github.com/nesrak1/AssetsTools.NET)
- [UnityDataTools](https://github.com/Unity-Technologies/UnityDataTools)
- [UnityDataTools AssetBundle format documentation](https://github.com/Unity-Technologies/UnityDataTools/blob/main/Documentation/assetbundle-format.md)
- [UnityPy](https://github.com/K0lb3/UnityPy)
- [AssetStudio — maintained fork](https://github.com/Razviar/assetstudio)

### 18.3 DOW4 community tools

- [DoW4 Studio](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/133)
- [Cartographia Imperialis](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/111)
- [DoW4 ModKit](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/12)
- [Dawn of War IV Custom Maps](https://github.com/narfman0/dow4-custom-maps)

---

## 19. Final implementation instruction

Start with **Phase 0: the console extraction prototype**. Build the shared `DawnOfWar4.AssetPipeline` and `DawnOfWar4.Extractor.Cli`. Use them to load the user's real DOW4 installation, select one specific Mesh by stable ID, resolve its dependencies, extract its geometry, convert it with AssetEditor's RMV2 model/writer code, and save a `.rigid_model_v2` output file. Re-open that file with AssetEditor's reader and inspect it in Kitbash.

Do not start the plugin tree, generic host-container changes or Kitbash integration until that real-file round trip passes. The CLI and plugin must call the same parser and converter implementation.

After the prototype succeeds, build the new DOW4 plugin to present logical Mesh and Texture2D references in the existing File Explorer, clearly marked as read-only. Double-click converts the selected Mesh to RMV2 in memory and opens the result as a model document in the existing Kitbash editor. A small generic Shared.Core/Shared.Ui extension is required for safe virtual/transient containers and a distinct external-reference root presentation. **Kitbash must remain unchanged.**

Use [`DawnOfWarIV_File_Formats_and_Extraction_Research.md`](DawnOfWarIV_File_Formats_and_Extraction_Research.md) for all DOW4-specific file-format research. Do not duplicate or hard-code version-dependent format assumptions from this plan. Revalidate every source API against the coding agent's exact checkout and every binary assumption against actual game samples.
