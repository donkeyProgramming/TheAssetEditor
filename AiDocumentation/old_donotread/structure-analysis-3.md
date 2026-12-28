# Structure analysis of Asset Editor

Third run, 2026-12-11, on master `3e9d8ee2b`. It was done from scratch, without reading the reports of the first two runs.

Nothing in the app was changed. The graphs and tables marked *generated* come from the code itself (see [Regenerating](#regenerating)); the flow diagrams in layer 3 are written by hand. A dependency in a graph was only treated as a lead: every finding below was checked by reading the code, and those marked **Reproduced** also by a throwaway test that has since been deleted.

<!-- generated:counts -->
37 projects and 24 test projects, 2720 types outside the tests, 12663 type-to-type dependencies.
<!-- /generated:counts -->

## Findings

**High**: ordinary use can silently lose somebody's work. **Medium**: wrong behaviour in less common cases, or a structure that keeps producing such bugs. **Low**: clean-up.

The overall layering is good. No project depends on one above it, plugins are isolated, and closing an editor frees what it owns. The problems are concentrated in two places: **what happens to a pack's files when they are renamed, moved, replaced or fail to change**, and **who asks before unsaved edits are dropped**.

| # | Severity | What | Where | Suggested direction |
|---|---|---|---|---|
| 1 | High | Renaming or moving something onto an existing name silently replaces the other file | Pack containers, pack tree | One conflict rule in `PackFileService` |
| 2 | High | A renamed folder isn't marked as unsaved, so AE quits without asking | Pack tree, `MainViewModel` | Ask the pack, not the tree, whether it has changes |
| 3 | High | Super View drops unsaved META edits when another animation is picked | `SuperViewViewModel` | Set the guard the Keyframe Editor already sets |
| 4 | High | Audio Editor drops the unsaved project on Load or New, and New can empty an existing project | Audio Editor | Ask first, as the other editors do |
| 5 | Medium | Save As can replace a file without asking | `SavePackFileWindow`, `FileSaveService` | Decide the final path first, then check it |
| 6 | Medium | Tree and editors are told a file is gone before it is | `PackFileService` | Publish after the change succeeds |
| 7 | Medium | Seven editors are invisible to closing, deleting, renaming and reloading packs | `EditorManager`, `IFileEditor` | Let an editor report all the files it has open |
| 8 | Medium | Two objects can stand for the same file | `CachedPackFileContainer`, `AddFiles` | Compare files by pack and path |
| 9 | Medium | A folder project can miss changes made by other programs | `SystemFolderContainer` | Rescan on watcher errors; drop the suppress flag |
| 10 | Medium | Each editor writes its own "lose your edits?" check | `ISaveableEditor` | One shared guard |
| 11 | Medium | BMD, CSC and VFX editors each do the same document handling in 900 to 1,050 line view models | Three editors | Extract the shared document part |
| 12 | Low | 22 of Kitbash's namespaces form one cycle | Kitbash | Move two sets of types |
| 13 | Low | An editor whose setup fails is never freed | `EditorManager.Create` | Same clean-up as opening a file |
| 14 | Low | The tree compares names case-sensitively in two places | Pack tree | Ignore case everywhere |
| 15 | Low | A browse dialog that hides game packs shows one that is added later | Pack tree | Apply the filter on add |
| 16 | Low | One failed shader load lasts until restart | `ResourceLibrary` | Mark as initialised at the end |
| 17 | Low | Skeleton Editor's tab keeps the old name after a rename | `EditorHostBase` | Notify when the name changes |
| 18 | Low | Pack tree messages are English only, and one dialog has the wrong title | Context menu commands | Use localization keys |
| 19 | Low | Duplicated code | Several | Merge when next touched |
| 20 | Low | Dead code and unused registrations | Several | Delete |

### 1. Renaming or moving onto an existing name replaces the other file (High, reproduced)

Nothing checks whether the new path is taken.

- In a `.pack`, [RenameFile](../Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/PackFileContainer.cs#L324), [MoveFile](../Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/PackFileContainer.cs#L283) and [RenameDirectory](../Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/PackFileContainer.cs#L292) write over whatever is at the new path. In the test the other file's content was gone, and the tree showed two nodes with the same name, both leading to the surviving file.
- In a folder project it happens on disk straight away. [RenameFile](../Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/SystemFolderContainer.cs#L355) and [MoveFile](../Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/SystemFolderContainer.cs#L287) end in [File.Move with overwrite](../Shared/SharedCore/Shared.Core/Services/FileSystemAccess.cs#L35), so the replaced file can't be brought back by closing without saving.
- A folder project's [RenameDirectory](../Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/SystemFolderContainer.cs#L331) throws instead. So the same action merges in one kind of pack and fails in the other.

The callers, [RenameNodeCommand](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/ContextMenu/Commands/RenameNodeCommand.cs#L31) and [DropHandler.Drop](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/Utility/DropHandler.cs#L33), don't check either. Importing files ([ImportFilesCommand](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/ContextMenu/Commands/ImportFilesCommand.cs#L59), [ImportDirectoryCommand](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/ContextMenu/Commands/ImportDirectoryCommand.cs#L83)) replaces without asking, and [Duplicate](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/ContextMenu/Commands/DuplicateFileCommand.cs#L73) always names the copy `_copy`, so duplicating a file a second time replaces the first copy.

**Direction:** have `PackFileService` refuse a taken path (or take an explicit "replace"), so every container behaves the same, and let the commands ask.

### 2. A renamed folder isn't marked as unsaved (High, reproduced)

[RenameNodeCommand](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/ContextMenu/Commands/RenameNodeCommand.cs#L56) changes the node's name first and then calls the service. The tree's [rename handler](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/PackFileBrowserViewModel.cs#L116) looks the node up by its old path, doesn't find it, and returns before marking anything. The pack itself knows it has changes. The tree doesn't, and [quitting](../AssetEditor/ViewModels/MainViewModel.cs#L91) only asks the tree. If the folder rename was the only change, AE closes without a question and the rename is lost. In the test the pack reported unsaved changes and the tree reported none.

If the service throws (finding 1, folder projects), the tree keeps showing the name that was never applied.

**Direction:** the underlying problem is that "has unsaved changes" is tracked twice, in [UnsavedChangesTracker](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/UnsavedChangesTracker.cs#L60) and in [PackFileContainer](../Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/PackFileContainer.cs#L72). Let quitting ask `IPackFileService.HasUnsavedChanges`, and let the command leave the node's name to the event.

### 3. Super View drops unsaved META edits (High, reproduced)

Picking another slot or animation raises a scene event, and [OnSceneObjectUpdated](../Editors/MetaDataEditor/SuperView/SuperViewViewModel.cs#L334) loads the new META files into both META editors. [LoadFile](../Editors/MetaDataEditor/AnimationMeta/MetaEditor/MetaDataEditorViewModel.cs#L167) replaces the document and clears the undo history without looking at `HasUnsavedChanges`. In the test an edited start time was gone after picking another slot, with no question and nothing to undo.

The guard for this exists: [SceneObject.ConfirmAnimationReplace](../Editors/Shared/Editors.Shared.Core/Common/SceneObject.cs#L24), which [BinAnimationViewModel](../Editors/Shared/Editors.Shared.Core/Common/ReferenceModel/BinAnimationViewModel.cs#L70) asks before changing the slot. Only the [Keyframe Editor](../Editors/KeyframeEditor/AnimationKeyframeEditorViewModel.cs#L307) sets it.

**Direction:** set it in Super View too. The guard covers the slot and "animation from file"; changing the bin or the mesh reaches the same `LoadFile`, so check those paths when fixing it.

### 4. Audio Editor drops the unsaved project (High, from reading)

- [LoadAudioProject](../Editors/AudioEditor/Presentation/AudioEditorViewModel.cs#L213) goes straight to the file dialog and then [replaces the open project](../Editors/AudioEditor/Core/AudioEditorFileService.cs#L114). `HasUnsavedChanges` is there but isn't asked.
- [CreateAudioProject](../Editors/AudioEditor/Presentation/NewAudioProject/NewAudioProjectViewModel.cs#L87) does the same. It also saves with `prompOnConflict: false` ([AudioEditorFileService.Save](../Editors/AudioEditor/Core/AudioEditorFileService.cs#L50)), so typing the name of a project that already exists in the pack replaces it with an empty one.
- [CompileAudioProject](../Editors/AudioEditor/Presentation/AudioEditorViewModel.cs#L215) ignores whether the save before it worked.

The BMD, CSC, META and text editors all ask first, and so does the closest relative, the [Music Project Editor](../Editors/MusicProjectEditor/ViewModels/MusicProjectEditorViewModel.cs#L268).

### 5. Save As can replace a file without asking (Medium)

Two separate holes:

- In the save window, the "replace?" question depends on a file being [selected in the tree](../Shared/SharedUI/Shared.Ui/BaseDialogs/StandardDialog/PackFileWindows/SavePackFileWindow.xaml.cs#L65). Typing in the name box [clears that selection](../Shared/SharedUI/Shared.Ui/BaseDialogs/StandardDialog/PackFileWindows/SavePackFileWindow.xaml.cs#L24), so a typed name that already exists is never questioned. *From reading.*
- [FileSaveService.SaveAs](../Shared/SharedCore/Shared.Core/PackFiles/Utility/FileSaveService.cs#L82) looks for an existing file under the name as typed, but saves under the name with the extension added. Saving as `x` when `x.anim` exists replaces `x.anim`. **Reproduced.**

**Direction:** work out the final path once, in `FileSaveService`, and do the check there for both.

### 6. Files are announced as gone before they are (Medium, reproduced)

[DeleteFile, DeleteFolder and MoveFile](../Shared/SharedCore/Shared.Core/PackFiles/PackFileService.cs#L275) publish the "removed" event first and then do the work. In a folder project the work can fail: another program has the file open, or it is read-only. In the test a locked file stayed on disk and in the pack but was gone from the tree. An open editor for it would also have been [closed](../AssetEditor.Hosting/EditorManager.cs#L269).

The order is deliberate in one way: listeners use the old path, which no longer resolves afterwards.

**Direction:** put the old path in the event, as `PackFileContainerFileRenamedEvent` already does, and publish after the change.

### 7. Editors that don't show one pack file are invisible to the packs (Medium, from reading)

Closing a pack, deleting or renaming a file and reloading changed files all look for editors through [IFileEditor.CurrentFile](../AssetEditor.Hosting/EditorManager.cs#L246). These editors don't implement it:

| Has edits to save | Doesn't |
|---|---|
| [Audio Editor](../Editors/AudioEditor/Presentation/AudioEditorViewModel.cs#L28), [Super View](../Editors/MetaDataEditor/SuperView/SuperViewViewModel.cs#L26), [Keyframe Editor](../Editors/KeyframeEditor/AnimationKeyframeEditorViewModel.cs#L34) | Mount Animation Creator, Animation Retarget, Batch Export, Audio Explorer |

The first three matter. The Audio Editor only keeps its project's path. If the pack is closed, AE doesn't mention the open project, and the next save writes it into whichever pack is then editable. If the `.aproj` is renamed or moved, saving recreates it at the old path. If it changes on disk, saving overwrites the change. Super View has two META files open and can report neither.

**Direction:** replace the single `CurrentFile` in the lifecycle code with something an editor can answer for several files, such as `IEnumerable<PackFile> OpenFiles`.

### 8. Two objects can stand for the same file (Medium, partly reproduced)

Editors, tabs and the reloader compare `PackFile` by reference, but the packs don't promise one object per file.

- Game packs are loaded as a [database](../AssetEditor/App.xaml.cs#L152), and [CachedPackFileContainer](../Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/CachedPackFileContainer.cs#L506) makes a new `PackFile` on every lookup. [FindOpenEditor](../AssetEditor.Hosting/EditorManager.cs#L145) therefore never finds an open vanilla file. In the test, opening the same one twice gave two tabs; with the same pack loaded the normal way, one. **Reproduced.**
- [AddFiles](../Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/PackFileContainer.cs#L229) puts a new object at an existing path, and only an "added" event follows. An editor that has the old one open keeps showing the old content, isn't reloaded, and asks where to save because its file is no longer in any pack. *From reading.*

**Direction:** compare by container and path in the lifecycle code, or have the cached pack remember the objects it hands out. Separately, adding over an existing file should raise an event that reloads open editors.

### 9. A folder project can miss outside changes (Medium, from reading)

- [FileSystemWatcherWrapper](../Shared/SharedCore/Shared.Core/PackFiles/Utility/FileSystemWatcherWrapper.cs#L21) has no `Error` event. When Windows drops events because too many arrive at once, which its own comment says happens with git, nothing finds out and the project stays out of date until it is reopened.
- While AE writes, [a flag drops every event](../Shared/SharedCore/Shared.Core/PackFiles/Models/Containers/SystemFolderContainer.cs#L487), not just AE's own. That includes the whole time it takes to write the output pack.

**Direction:** on `Error`, compare the folder with the file list and report the differences. AE's own writes are already recognised by comparing content, so the flag looks removable.

### 10. Each editor writes its own "lose your edits?" check (Medium)

[ISaveableEditor](../Shared/SharedCore/Shared.Core/ToolCreation/IEditorInterface.cs#L19) only says whether there are changes. Closing a tab is handled centrally, but replacing the document inside a tab isn't. [BMD](../Editors/BmdEditor/ViewModels/BmdEditorViewModel.cs#L466), [CSC](../Editors/CscEditor/Editors.CscEditor/ViewModels/CscEditorViewModel.cs#L386), [META](../Editors/MetaDataEditor/AnimationMeta/MetaEditor/Commands/OpenMetaFileCommand.cs#L24), the [Text Editor](../Editors/Shared/Editors.Shared.Core/Editors/TextEditor/TextEditorViewModel.cs#L73), Music Project, Keyframe and AnimPack each have their own version, some translated and some not. Findings 3 and 4 are the two editors where it was forgotten.

**Direction:** one `ConfirmLosingChanges(editor)` in the shared dialogs service, used by all of them. Doing this first makes 3 and 4 one-line fixes.

### 11. BMD, CSC and VFX repeat the same document handling (Medium)

[BmdEditorViewModel](../Editors/BmdEditor/ViewModels/BmdEditorViewModel.cs#L29) (1,031 lines), [CscEditorViewModel](../Editors/CscEditor/Editors.CscEditor/ViewModels/CscEditorViewModel.cs#L31) (1,048) and [VfxEditorViewModel](../Editors/VfxEditor/Editors.VfxEditor/ViewModels/VfxEditorViewModel.cs#L34) (886) each handle files, undo, the element tree, the 3D view and the side panels in one class.

BMD and CSC are closest. Both have New, Open, Save, snapshot undo with a "couldn't record this edit" path, applying a snapshot, adding elements, and keeping the tree and the 3D selection in step, written separately. The VFX editor has already moved its document part into [VfxFileSession](../Editors/VfxEditor/Editors.VfxEditor/VfxFileSession.cs#L12), with its own undo.

**Direction:** follow the VFX editor: a document class per editor, then see what BMD and CSC can share. As a first cut, [GenerateComponentDetails](../Editors/BmdEditor/ViewModels/BmdEditorViewModel.cs#L699) is 275 lines of text formatting that needs nothing from the view model.

### 12. 22 of Kitbash's namespaces form one cycle (Low)

Commands, services, child editors, the menu and the scene tree all reach each other. No single class is tangled, so this is about where types live, not how they work. Two moves undo it:

- [KitbasherRootScene](../Editors/Kitbashing/KitbasherEditor/Core/KitbasherRootScene.cs#L14) is in `Core` but is used by services, which `Core` uses. In a namespace of its own, the group goes from 22 to 10.
- The menu's [command interfaces](../Editors/Kitbashing/KitbasherEditor/Core/MenuBarViews/KitbasherMenuItem.cs#L6) sit beside the menu's view model, which knows every command, so each command depends on the menu and the menu on each command. With these in `Core.MenuSystem` as well, the largest group left has 3.

Both numbers come from running the cycle search again with the types moved.

The `GameWorld.Core` group of 9 (selection and its undo commands) and the `Shared.Core.PackFiles` group of 9 are tighter, and their types really do work together. I'd leave those.

### 13 to 20. Low

- **13. Leaked editor.** [EditorManager.Create](../AssetEditor.Hosting/EditorManager.cs#L157) runs the caller's setup before the editor has a tab. If that throws, the editor and its services are never freed. Opening a file handles the same case with [LoadFileOrDestroy](../AssetEditor.Hosting/EditorManager.cs#L130). The one caller is [MusicDatEditorViewModel](../Editors/MusicDatEditor/ViewModels/MusicDatEditorViewModel.cs#L118).
- **14. Case.** [RemoveExistingFileNode](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/Utility/PackFileTreeMutationService.cs#L36) and [GetNodeFromPath](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/PackFileBrowserViewModel.cs#L273) compare exactly, while packs ignore case. Importing `Foo.dds` over `foo.dds` gives two nodes for one file.
- **15. Game packs in browse dialogs.** `showCaFiles: false` is applied to the packs that [exist when the tree is made](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/PackFileBrowserViewModel.cs#L80), not to ones [added later](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/PackFileBrowserViewModel.cs#L100).
- **16. Shaders.** [ResourceLibrary.Initialize](../GameWorld/GameWorldCore/GameWorld.Core/Rendering/ResourceLibrary.cs#L52) marks itself done before loading, so after one failure every later 3D editor runs with shaders missing.
- **17. Tab title.** [EditorHostBase.DisplayName](../Editors/Shared/Editors.Shared.Core/Common/BaseControl/EditorHostBase.cs#L23) doesn't notify. `EditorManager` renames the Skeleton Editor's tab, but the tab doesn't redraw.
- **18. Text.** The pack tree's commands open 27 dialogs with hard-coded English text. [Renaming a folder](../Shared/SharedUI/Shared.Ui/BaseDialogs/PackFileTree/ContextMenu/Commands/RenameNodeCommand.cs#L51) opens a dialog titled "Create folder".
- **19. Duplicated code.** The clearest pairs: [GltfMeshBuilder](../Editors/ImportExport/Editors.GltfImportExport/Exporting/Exporters/RmvToGltf/Helpers/GltfMeshBuilder.cs#L14) and [GltfStaticMeshBuilder](../Editors/ImportExport/Editors.GltfImportExport/Exporting/Exporters/RmvToGltf/Helpers/GltfStaticMeshBuilder.cs#L14); [AttachedMountChangeViewModel](../Editors/RiderAnimationEditor/ViewModels/AttachedMountChangeViewModel.cs#L19) and [AttachedRiderConversionViewModel](../Editors/RiderAnimationEditor/ViewModels/AttachedRiderConversionViewModel.cs#L18); the SQLite code in [AudioCache](../Editors/Audio/Shared/Storage/CacheDatabase/AudioCache.cs#L13) and `CachedPackFileContainer`; the "is there a pack, is it read-only" check at the start of each pack tree command. Undo is also built twice: [CommandManager](../Shared/SharedCore/Shared.Core/Events/CommandManager.cs#L10) (Kitbash, Keyframe, gizmo; no redo) and [SnapshotEditHistory](../Shared/SharedCore/Shared.Core/Misc/SnapshotEditHistory.cs#L12) (eight editors).
- **20. Dead code.**
  - In `Shared.Ui`: `GridViewSort`, `TreeViewBehavior`, `BoolToHeightConverter`, `IconToImageSourceConverter` and `SortedCollectionViewSource`.
  - The BMI tool: [the command's body is commented out](../Editors/Kitbashing/KitbasherEditor/ChildEditors/BmiEditor/OpenBmiToolCommand.cs#L26), and so is its button.
  - Six plugins register their view model a second time as `IEditorInterface`, which nothing asks for ([for example](../Editors/BmdEditor/BmdEditorPlugin.cs#L35)).
  - The `Libuv` package in `Shared.Core` and `Shared.ByteParsing`: no code uses it directly.

## Layer 1: projects

Generated. Arrows read "depends on"; a red arrow would be part of a cycle. References that come along with another reference are left out.

<!-- generated:projects -->
```mermaid
flowchart TB
  subgraph gHost["Host"]
    n1["AssetEditor"]
    n2["AssetEditor.Hosting"]
    n3["AssetEditorUpdater"]
  end
  subgraph gPlugins["Plugins"]
    n0["13 more plugins"]
    n5["Editors.AnimationMeta"]
    n6["Editors.Audio"]
    n7["Editors.AudioEditor"]
    n8["Editors.AudioExplorer"]
    n9["Editors.GltfImportExport"]
    n10["Editors.Ipc"]
    n11["Editors.KitbasherEditor"]
    n12["Editors.MusicDatEditor"]
    n13["Editors.MusicProjectEditor"]
    n15["Editors.SuperView"]
    n16["Editors.TextureImportExport"]
  end
  subgraph g3Dandeditorbase["3D and editor base"]
    n4["ContentProject"]
    n14["Editors.Shared.Core"]
    n17["GameWorld.Core"]
    n18["MeshDecimator"]
  end
  subgraph gShared["Shared"]
    n19["Shared.ByteParsing"]
    n20["Shared.Core"]
    n21["Shared.CoreLog"]
    n22["Shared.EmbeddedResources"]
    n23["Shared.GameFormats"]
    n24["Shared.Ui"]
  end
  n0 --> n14
  n0 --> n17
  n0 --> n23
  n0 --> n24
  n1 --> n2
  n1 --> n14
  n2 --> n17
  n2 --> n24
  n5 --> n23
  n5 --> n24
  n6 --> n23
  n6 --> n24
  n7 --> n6
  n8 --> n6
  n9 --> n16
  n10 --> n20
  n11 --> n14
  n11 --> n18
  n12 --> n6
  n13 --> n6
  n14 --> n17
  n14 --> n24
  n15 --> n5
  n15 --> n14
  n16 --> n14
  n17 --> n4
  n17 --> n22
  n17 --> n23
  n20 --> n19
  n20 --> n21
  n22 --> n21
  n23 --> n20
  n24 --> n20
  n24 --> n22
```

The 13: Editor.VisualSkeletonEditor, Editors.AnimatioReTarget, Editors.AnimationFragmentEditor, Editors.BmdEditor, Editors.CampaignAnimationSetEditor, Editors.CscEditor, Editors.HelloEditor, Editors.KeyframeEditor, Editors.Reports, Editors.RiderAnimationEditor, Editors.TextureEditor, Editors.Twui, Editors.VfxEditor.
<!-- /generated:projects -->

- The direction is the same everywhere: host → plugins → editor base → 3D → shared. There are no cycles.
- Plugins that depend on other plugins do so on purpose: the four audio editors on the audio library, Super View on the META editor, glTF on the texture exporter.
- `InternalsVisibleTo` is only given to test projects.

Findings: only the unused package in 20.

## Layer 2: inside the projects

### Cycles

Generated. A cycle means none of its members can be understood, moved or tested without the others. Only groups of more than two namespaces or four types are listed.

<!-- generated:cycles -->
| Project | Namespaces in cycles | Largest groups of types in a cycle |
|---|---|---|
| AssetEditor | 6 | 8 (App, AssetEditorHost, DependencyInjectionContainer, MainViewModel, …) |
| Editors.AnimationMeta | 2 | 7 (CopyPastCommand, DeleteEntryCommand, MetaDataEditorViewModel, MoveEntryCommand, …) |
| Editors.HelloEditor | 3 | – |
| Editors.KeyframeEditor | 2 | 5 (AnimationKeyframeEditorViewModel, CopyPasteFromClipboardPose, CopyPastePose, GizmoToolbox, …) |
| Editors.KitbasherEditor | 22, 3, 2 | – |
| Editors.RiderAnimationEditor | 3, 2 | – |
| Editors.SuperView | 3 | – |
| Editors.TextureImportExport | 7, 2 | – |
| Editors.Twui | 3 | – |
| Editors.VfxEditor | 3 | – |
| GameWorld.Core | 9, 3, 2, 2 | 7 (AnimationClip, AnimationFrame, AnimationPlayer, AnimationSampler, …); 7 (CapabilityMaterial, CommonShaderParametersCapability, ICapability, LoadedWsMaterial, …); 6 (ChildEffect, EmitterRuntime, EmitterSettings, ParticleEvent, …) |
| MeshDecimator | 4 | – |
| Shared.Core | 9 | – |
| Shared.GameFormats | 10, 5, 3, 3, 2 | 26 (CAkAction_V112, CAkAction_V136, CAkActorMixer_V112, CAkActorMixer_V136, …) |
| Shared.Ui | 5 | 13 (DoubleClickCommand, DropHandler, IContextMenuCommand, PackFileBrowserViewModel, …) |
<!-- /generated:cycles -->

The group of 26 in `Shared.GameFormats` is the Wwise item factory and the items it creates. The namespace groups in small plugins come from the plugin class in the root namespace registering everything below it. Neither is a problem.

### GameWorld.Core

<!-- generated:ns:GameWorld.Core -->
```mermaid
flowchart LR
  n0["Animation"]
  n1["Animation.AnimationChange"]
  n2["Commands.Bone"]
  n3["Commands.Face"]
  n4["Commands.Object"]
  n5["Commands.Vertex"]
  n6["Components"]
  n7["Components.Gizmo"]
  n8["Components.Input"]
  n9["Components.Rendering"]
  n10["Components.Selection"]
  n11["Rendering"]
  n12["Rendering.Geometry"]
  n13["Rendering.Materials.Capabilities"]
  n14["Rendering.Materials.Serialization"]
  n15["Rendering.Materials.Shaders"]
  n0 -->|4| n1
  n1 -->|2| n0
  n2 -->|1| n7
  n2 -->|6| n10
  n3 -->|3| n10
  n4 -->|11| n10
  n5 -->|7| n10
  n6 -->|1| n8
  n6 -->|7| n9
  n6 -->|5| n10
  n7 -->|1| n2
  n7 -->|1| n5
  n7 -->|6| n6
  n7 -->|5| n8
  n7 -->|6| n9
  n7 -->|8| n10
  n8 -->|4| n6
  n9 -->|5| n6
  n9 -->|1| n8
  n9 -->|3| n10
  n10 -->|1| n2
  n10 -->|1| n3
  n10 -->|2| n4
  n10 -->|1| n5
  n10 -->|5| n6
  n10 -->|3| n8
  n10 -->|4| n9
  n11 -->|1| n12
  n12 -->|7| n11
  n13 -->|11| n14
  n14 -->|4| n13
  n14 -->|6| n15
  n15 -->|3| n13
  linkStyle 0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30,31,32 stroke:#d33,stroke-width:2px
```

Only the namespaces that are in a cycle, and the arrows between them. The numbers are how many type pairs make up an arrow.
<!-- /generated:ns:GameWorld.Core -->

The large group is selection, the gizmo and their undo commands: selecting makes an undo command, and the command changes the selection. Who owns and frees graphics resources is clear, and it holds up when editors close in any order. Findings: 16.

### Shared.Ui

<!-- generated:ns:Shared.Ui -->
```mermaid
flowchart LR
  n0["(root)"]
  n1["BaseDialogs"]
  n2["BaseDialogs.ErrorListDialog"]
  n3["BaseDialogs.FilterDialog"]
  n4["BaseDialogs.PackFileTree"]
  n5["BaseDialogs.PackFileTree.Commands"]
  n6["BaseDialogs.PackFileTree.ContextMenu"]
  n7["BaseDialogs.PackFileTree.ContextMenu.Commands"]
  n8["BaseDialogs.PackFileTree.Utility"]
  n9["BaseDialogs.PackFileTree.ValueConverters"]
  n10["BaseDialogs.SelectionListDialog"]
  n11["BaseDialogs.StandardDialog"]
  n12["BaseDialogs.StandardDialog.ExceptionHandling"]
  n13["BaseDialogs.StandardDialog.PackFile"]
  n14["BaseDialogs.ToolSelector"]
  n15["Common"]
  n0 -->|1| n4
  n0 -->|5| n6
  n0 -->|21| n7
  n0 -->|3| n11
  n0 -->|1| n14
  n0 -->|2| n15
  n3 -->|2| n15
  n4 -->|1| n5
  n4 -->|5| n6
  n4 -->|5| n8
  n4 -->|4| n15
  n5 -->|3| n4
  n5 -->|1| n8
  n5 -->|1| n15
  n6 -->|1| n4
  n6 -->|2| n7
  n7 -->|45| n4
  n7 -->|18| n8
  n8 -->|11| n4
  n9 -->|3| n4
  n9 -->|1| n8
  n10 -->|1| n15
  n11 -->|1| n1
  n11 -->|1| n2
  n11 -->|3| n4
  n11 -->|1| n12
  n11 -->|2| n13
  n11 -->|1| n15
  n12 -->|1| n15
  n13 -->|9| n4
  n13 -->|2| n6
  n13 -->|1| n15
  linkStyle 7,8,9,11,12,14,15,16,17,18 stroke:#d33,stroke-width:2px
```

The numbers are how many type pairs make up an arrow.
<!-- /generated:ns:Shared.Ui -->

The cycle is the pack tree and its commands. The tree keeps its own copy of state that the packs also have, which is behind findings 2, 14 and 15.

### AssetEditor host

<!-- generated:ns:AssetEditor -->
```mermaid
flowchart LR
  n0["(root)"]
  n1["Services"]
  n2["Themes"]
  n3["UiCommands"]
  n4["ViewModels"]
  n5["Views"]
  n6["Views.About"]
  n7["Views.Settings"]
  n8["Views.Updater"]
  n9["WindowsTitleMenu"]
  n0 -->|6| n1
  n0 -->|1| n2
  n0 -->|15| n3
  n0 -->|6| n4
  n0 -->|2| n5
  n0 -->|1| n6
  n0 -->|1| n7
  n0 -->|1| n8
  n1 -->|1| n0
  n3 -->|3| n4
  n3 -->|1| n6
  n3 -->|1| n7
  n3 -->|1| n8
  n4 -->|4| n1
  n4 -->|13| n3
  n5 -->|1| n0
  n5 -->|3| n4
  n5 -->|2| n9
  n7 -->|1| n2
  n8 -->|1| n4
  linkStyle 0,2,3,4,7,8,9,12,13,14,15,16,19 stroke:#d33,stroke-width:2px
```

The numbers are how many type pairs make up an arrow.
<!-- /generated:ns:AssetEditor -->

Mostly composition. What matters here is `EditorManager` in `AssetEditor.Hosting`: findings 6, 7, 8 and 13.

### Editors.Shared.Core

<!-- generated:ns:Editors.Shared.Core -->
```mermaid
flowchart LR
  n0["(root)"]
  n1["Common"]
  n2["Common.AnimationPlayer"]
  n3["Common.BaseControl"]
  n4["Common.ReferenceModel"]
  n5["Editors.BoneMapping"]
  n6["Editors.BoneMapping.View"]
  n7["Editors.TextEditor"]
  n8["Editors.VariantMeshDefinition"]
  n9["ImportExport"]
  n10["ImportExport.Exporting"]
  n11["ImportExport.Importing"]
  n0 -->|1| n1
  n0 -->|1| n2
  n0 -->|4| n3
  n0 -->|1| n5
  n0 -->|1| n6
  n0 -->|3| n7
  n0 -->|1| n8
  n0 -->|2| n9
  n0 -->|6| n10
  n0 -->|6| n11
  n2 -->|2| n1
  n3 -->|6| n1
  n3 -->|4| n2
  n3 -->|3| n4
  n4 -->|5| n1
  n8 -->|1| n7
  n10 -->|6| n9
  n11 -->|10| n9
  n11 -->|1| n10
```

The numbers are how many type pairs make up an arrow.
<!-- /generated:ns:Editors.Shared.Core -->

No cycles of note. Findings: 3 and 17.

### Shared.GameFormats

<!-- generated:ns:Shared.GameFormats -->
```mermaid
flowchart LR
  n0["AnimationMeta.Definitions"]
  n1["AnimationMeta.Parsing"]
  n2["AnimationPack"]
  n3["AnimationPack.AnimPackFileTypes"]
  n4["AnimationPack.AnimPackFileTypes.Wh3"]
  n5["RigidModel"]
  n6["RigidModel.LodHeader"]
  n7["RigidModel.MaterialHeaders"]
  n8["RigidModel.Vertex"]
  n9["RigidModel.Vertex.Formats"]
  n10["Wwise"]
  n11["Wwise.Bkhd"]
  n12["Wwise.Data"]
  n13["Wwise.Didx"]
  n14["Wwise.Hirc"]
  n15["Wwise.Hirc.V112"]
  n16["Wwise.Hirc.V112.Shared"]
  n17["Wwise.Hirc.V136"]
  n18["Wwise.Hirc.V136.Shared"]
  n19["Wwise.Stid"]
  n20["Wwise.Wem.V132"]
  n21["Wwise.Wem.V132.Decoding"]
  n22["Wwise.Wem.V132.Encoding"]
  n0 -->|491| n1
  n1 -->|1| n0
  n2 -->|13| n3
  n2 -->|1| n4
  n3 -->|12| n2
  n4 -->|6| n2
  n4 -->|1| n3
  n5 -->|4| n6
  n5 -->|4| n7
  n5 -->|6| n8
  n6 -->|1| n5
  n7 -->|32| n5
  n8 -->|5| n5
  n8 -->|15| n9
  n9 -->|32| n5
  n9 -->|32| n8
  n10 -->|2| n11
  n10 -->|1| n12
  n10 -->|2| n13
  n10 -->|2| n14
  n10 -->|1| n19
  n11 -->|1| n10
  n12 -->|1| n10
  n13 -->|1| n10
  n14 -->|1| n10
  n14 -->|8| n15
  n14 -->|15| n17
  n15 -->|16| n14
  n15 -->|15| n16
  n16 -->|2| n14
  n17 -->|24| n14
  n17 -->|41| n18
  n18 -->|2| n14
  n19 -->|1| n10
  n20 -->|1| n21
  n20 -->|6| n22
  n21 -->|6| n20
  n21 -->|5| n22
  n22 -->|9| n20
  linkStyle 0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30,31,32,33,34,35,36,37,38 stroke:#d33,stroke-width:2px
```

Only the namespaces that are in a cycle, and the arrows between them. The numbers are how many type pairs make up an arrow.
<!-- /generated:ns:Shared.GameFormats -->

Each format stands on its own; the cycles stay inside a format. `BmdParser` and `BmdWriter` are long because the format is, and they are flat.

### Shared.Core

<!-- generated:ns:Shared.Core -->
```mermaid
flowchart LR
  n0["PackFiles"]
  n1["PackFiles.ErrorHandling"]
  n2["PackFiles.Events"]
  n3["PackFiles.Models"]
  n4["PackFiles.Models.Containers"]
  n5["PackFiles.Models.FileSources"]
  n6["PackFiles.Serialization"]
  n7["PackFiles.Serialization.CacheDatabase"]
  n8["PackFiles.Utility"]
  n0 -->|18| n2
  n0 -->|11| n3
  n0 -->|4| n4
  n0 -->|2| n5
  n0 -->|1| n6
  n0 -->|1| n8
  n1 -->|1| n0
  n1 -->|2| n3
  n1 -->|1| n4
  n1 -->|1| n5
  n2 -->|23| n3
  n3 -->|1| n0
  n3 -->|3| n5
  n3 -->|1| n6
  n3 -->|1| n8
  n4 -->|2| n0
  n4 -->|1| n1
  n4 -->|12| n3
  n4 -->|9| n5
  n4 -->|5| n6
  n4 -->|3| n7
  n4 -->|12| n8
  n5 -->|2| n1
  n5 -->|2| n8
  n6 -->|7| n3
  n6 -->|2| n4
  n6 -->|7| n5
  n6 -->|8| n8
  n7 -->|4| n4
  n8 -->|10| n0
  n8 -->|4| n1
  n8 -->|20| n3
  n8 -->|3| n4
  n8 -->|3| n5
  n8 -->|1| n6
  n8 -->|1| n7
  linkStyle 0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30,31,32,33,34,35 stroke:#d33,stroke-width:2px
```

Only the namespaces that are in a cycle, and the arrows between them. The numbers are how many type pairs make up an arrow.
<!-- /generated:ns:Shared.Core -->

The pack code is one unit spread over nine namespaces. Findings 1, 5, 6, 8 and 9 are all here, and they share a cause: each container decides for itself what happens when a path is taken or a change fails.

### Kitbash

<!-- generated:ns:Editors.KitbasherEditor -->
```mermaid
flowchart LR
  n0["(root)"]
  n1["ChildEditors.BmiEditor"]
  n2["ChildEditors.MeshFitter"]
  n3["ChildEditors.PhotoStudio"]
  n4["ChildEditors.PinTool"]
  n5["ChildEditors.PinTool.Commands"]
  n6["ChildEditors.PinTool.UiCommands"]
  n7["ChildEditors.ReRiggingTool"]
  n8["ChildEditors.SaveDialog"]
  n9["ChildEditors.VertexDebugger"]
  n10["Commands"]
  n11["Core"]
  n12["Core.Animation"]
  n13["Core.MenuBarViews"]
  n14["Core.MenuBarViews.Helpers"]
  n15["Core.SceneExplorer"]
  n16["Core.SceneNodeEditor"]
  n17["Core.SceneNodeEditor.Nodes.MainEditable"]
  n18["Core.SceneNodeEditor.Nodes.Mesh"]
  n19["Services"]
  n20["Services.SceneSaving"]
  n21["Services.SceneSaving.Geometry"]
  n22["Services.SceneSaving.Lod"]
  n23["Services.SceneSaving.Lod.Strategies"]
  n24["UiCommands"]
  n0 -->|2| n2
  n0 -->|2| n3
  n0 -->|3| n7
  n0 -->|2| n8
  n0 -->|2| n9
  n0 -->|19| n10
  n0 -->|4| n11
  n0 -->|1| n12
  n0 -->|5| n13
  n0 -->|2| n15
  n0 -->|1| n16
  n0 -->|1| n17
  n0 -->|5| n18
  n0 -->|3| n19
  n0 -->|3| n23
  n0 -->|2| n24
  n1 -->|1| n10
  n1 -->|1| n13
  n2 -->|1| n10
  n2 -->|1| n13
  n3 -->|1| n13
  n4 -->|2| n5
  n5 -->|2| n4
  n6 -->|1| n13
  n7 -->|1| n11
  n7 -->|1| n13
  n8 -->|2| n13
  n8 -->|1| n19
  n9 -->|1| n13
  n10 -->|4| n19
  n11 -->|1| n0
  n11 -->|1| n12
  n11 -->|1| n13
  n11 -->|1| n15
  n11 -->|1| n16
  n11 -->|1| n19
  n11 -->|3| n24
  n12 -->|1| n11
  n13 -->|1| n1
  n13 -->|1| n2
  n13 -->|1| n3
  n13 -->|1| n6
  n13 -->|1| n7
  n13 -->|2| n8
  n13 -->|1| n9
  n13 -->|2| n14
  n13 -->|34| n24
  n14 -->|2| n13
  n15 -->|2| n10
  n16 -->|1| n17
  n16 -->|1| n18
  n17 -->|1| n11
  n17 -->|1| n24
  n18 -->|1| n10
  n18 -->|1| n11
  n19 -->|1| n11
  n20 -->|4| n21
  n20 -->|4| n22
  n21 -->|3| n20
  n22 -->|1| n20
  n23 -->|1| n19
  n24 -->|21| n10
  n24 -->|35| n13
  n24 -->|6| n19
  linkStyle 0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30,31,32,33,34,35,36,37,38,39,40,41,42,43,44,45,46,47,48,49,50,51,52,53,54,55,56,57,58,59,60,61,62,63 stroke:#d33,stroke-width:2px
```

Only the namespaces that are in a cycle, and the arrows between them. The numbers are how many type pairs make up an arrow.
<!-- /generated:ns:Editors.KitbasherEditor -->

Finding 12.

### Largest and most connected classes

Generated.

<!-- generated:hotspots -->
| Largest classes | Lines | Public members | Where |
|---|---|---|---|
| FastQuadricMeshSimplification | 2031 | 13 | [FastQuadricMeshSimplification.cs:50](../GameWorld/MeshDecimator/Algorithms/FastQuadricMeshSimplification.cs#L50) |
| BmdParser | 1496 | 3 | [BmdParser.cs:7](../Shared/GameFiles/Bmd/BmdParser.cs#L7) |
| BmdWriter | 1226 | 1 | [BmdWriter.cs:11](../Shared/GameFiles/Bmd/BmdWriter.cs#L11) |
| CscEditorViewModel | 1048 | 71 | [CscEditorViewModel.cs:31](../Editors/CscEditor/Editors.CscEditor/ViewModels/CscEditorViewModel.cs#L31) |
| BmdEditorViewModel | 1031 | 64 | [BmdEditorViewModel.cs:29](../Editors/BmdEditor/ViewModels/BmdEditorViewModel.cs#L29) |
| MusicDatDecompiler | 1024 | 4 | [MusicDatDecompiler.cs:45](../Shared/GameFiles/MusicDat/MusicDatDecompiler.cs#L45) |
| GltfTextureHandler | 923 | 6 | [GltfTextureHandler.cs:47](../Editors/ImportExport/Editors.GltfImportExport/Exporting/Exporters/RmvToGltf/Helpers/GltfTextureHandler.cs#L47) |
| Mesh | 919 | 36 | [Mesh.cs:36](../GameWorld/MeshDecimator/Mesh.cs#L36) |
| VfxEditorViewModel | 886 | 81 | [VfxEditorViewModel.cs:34](../Editors/VfxEditor/Editors.VfxEditor/ViewModels/VfxEditorViewModel.cs#L34) |
| BmdReportGenerator | 828 | 2 | [BmdReportGenerator.cs:21](../Editors/Reports/Bmd/BmdReportGenerator.cs#L21) |
| CscScene | 811 | 29 | [CscScene.cs:33](../Editors/CscEditor/Editors.CscEditor/Data/CscScene.cs#L33) |
| CscAnimationComponent | 809 | 8 | [CscAnimationComponent.cs:23](../Editors/CscEditor/Editors.CscEditor/Services/CscAnimationComponent.cs#L23) |
| AudioRepository | 794 | 28 | [AudioRepository.cs:52](../Editors/Audio/Shared/Storage/AudioRepository.cs#L52) |
| MusicProjectEditorViewModel | 776 | 50 | [MusicProjectEditorViewModel.cs:37](../Editors/MusicProjectEditor/ViewModels/MusicProjectEditorViewModel.cs#L37) |
| AnimationKeyframeEditorViewModel | 765 | 77 | [AnimationKeyframeEditorViewModel.cs:34](../Editors/KeyframeEditor/AnimationKeyframeEditorViewModel.cs#L34) |

| Most constructor dependencies | Count | Lines | Where |
|---|---|---|---|
| CscEditorViewModel | 13 | 1048 | [CscEditorViewModel.cs:31](../Editors/CscEditor/Editors.CscEditor/ViewModels/CscEditorViewModel.cs#L31) |
| BmdEditorViewModel | 13 | 1031 | [BmdEditorViewModel.cs:29](../Editors/BmdEditor/ViewModels/BmdEditorViewModel.cs#L29) |
| VfxEditorViewModel | 13 | 886 | [VfxEditorViewModel.cs:34](../Editors/VfxEditor/Editors.VfxEditor/ViewModels/VfxEditorViewModel.cs#L34) |
| SuperViewViewModel | 13 | 592 | [SuperViewViewModel.cs:26](../Editors/MetaDataEditor/SuperView/SuperViewViewModel.cs#L26) |
| AudioEditorViewModel | 13 | 229 | [AudioEditorViewModel.cs:28](../Editors/AudioEditor/Presentation/AudioEditorViewModel.cs#L28) |
| KitbasherViewModel | 13 | 137 | [KitbasherViewModel.cs:22](../Editors/Kitbashing/KitbasherEditor/Core/KitbasherViewModel.cs#L22) |
| AttachedRiderConversionViewModel | 12 | 182 | [AttachedRiderConversionViewModel.cs:18](../Editors/RiderAnimationEditor/ViewModels/AttachedRiderConversionViewModel.cs#L18) |
| AttachedMountChangeViewModel | 12 | 162 | [AttachedMountChangeViewModel.cs:19](../Editors/RiderAnimationEditor/ViewModels/AttachedMountChangeViewModel.cs#L19) |
| CommonShaderParameters | 12 | 42 | [CommonShaderParameters.cs:6](../GameWorld/GameWorldCore/GameWorld.Core/Rendering/CommonShaderParameters.cs#L6) |
| AnimationKeyframeEditorViewModel | 11 | 765 | [AnimationKeyframeEditorViewModel.cs:34](../Editors/KeyframeEditor/AnimationKeyframeEditorViewModel.cs#L34) |
| ViewportNavigationHost | 11 | 398 | [ViewportNavigationHost.cs:11](../GameWorld/GameWorldCore/GameWorld.Core/Components/Navigation/ViewportNavigationHost.cs#L11) |
| MountAnimationCreatorViewModel | 11 | 343 | [MountAnimationCreatorViewModel.cs:47](../Editors/RiderAnimationEditor/MountAnimationCreatorViewModel.cs#L47) |

| Used by the most types in other projects | Types | Where |
|---|---|---|
| PackFile | 184 | [PackFile.cs:6](../Shared/SharedCore/Shared.Core/PackFiles/Models/PackFile.cs#L6) |
| IPackFileService | 175 | [IPackFileService.cs:6](../Shared/SharedCore/Shared.Core/PackFiles/IPackFileService.cs#L6) |
| LoggerExtensions | 148 | [Logging.cs:8](../Shared/Logging/Shared.Core.Logging/Logging.cs#L8) |
| ByteChunk | 131 | [ByteChunk.cs:5](../Shared/ByteParsing/Shared.ByteParsing/ByteChunk.cs#L5) |
| Logging | 111 | [Logging.cs:22](../Shared/Logging/Shared.Core.Logging/Logging.cs#L22) |
| IStandardDialogs | 110 | [IStandardDialogs.cs:5](../Shared/SharedCore/Shared.Core/Services/IStandardDialogs.cs#L5) |
| IPackFileContainer | 94 | [IPackFileContainer.cs:5](../Shared/SharedCore/Shared.Core/PackFiles/Models/IPackFileContainer.cs#L5) |
| IMessageDialogs | 91 | [IMessageDialogs.cs:4](../Shared/SharedCore/Shared.Core/Services/IMessageDialogs.cs#L4) |
| LocalizationManager | 83 | [LocalizationManager.cs:23](../Shared/SharedCore/Shared.Core/Services/LocalizationManager.cs#L23) |
| ByteParsers | 81 | [ByteParsers.cs:5](../Shared/ByteParsing/Shared.ByteParsing/ByteParsers.cs#L5) |
| IUiCommandFactory | 70 | [UiCommandFactory.cs:17](../Shared/SharedCore/Shared.Core/Events/UiCommandFactory.cs#L17) |
| IEventHub | 70 | [EventHub.cs:7](../Shared/SharedCore/Shared.Core/Events/EventHub.cs#L7) |
<!-- /generated:hotspots -->

`FastQuadricMeshSimplification` and `Mesh` are third-party. Six editors have 13 constructor dependencies, the most of any service. Most of those are the panels they show, so the number follows from the size of the editor and is not a problem in itself.

### Global state and service lookups

Generated.

<!-- generated:global-state -->
| Static that can be reassigned | Type | Where |
|---|---|---|
| ApplicationStateRecorder.s_applicationTimer | `Stopwatch?` | [ApplicationStateRecorder.cs:7](../Shared/SharedCore/Shared.Core/ErrorHandling/ApplicationStateRecorder.cs#L7) |
| ApplicationStateRecorder.s_numberOfEditorsOpened | `uint` | [ApplicationStateRecorder.cs:8](../Shared/SharedCore/Shared.Core/ErrorHandling/ApplicationStateRecorder.cs#L8) |
| ByteParserFactory.s_typeToParserMap | `Dictionary<Type, IByteParser>?` | [ByteParserFactory.cs:8](../Shared/ByteParsing/Shared.ByteParsing/ByteParserFactory.cs#L8) |
| ByteParserFactory.s_enumToParserMap | `Dictionary<DbTypesEnum, IByteParser>?` | [ByteParserFactory.cs:9](../Shared/ByteParsing/Shared.ByteParsing/ByteParserFactory.cs#L9) |
| ByteParsers, 15 fields | `ByteParser`, … | [ByteParsers.cs:7](../Shared/ByteParsing/Shared.ByteParsing/ByteParsers.cs#L7) |
| D3D11Host._graphicsDevice | `GraphicsDevice` | [D3D11Host.cs:31](../GameWorld/GameWorldCore/GameWorld.Core/WpfWindow/D3D11Host.cs#L31) |
| D3D11Host._isInDesignMode | `bool?` | [D3D11Host.cs:32](../GameWorld/GameWorldCore/GameWorld.Core/WpfWindow/D3D11Host.cs#L32) |
| D3D11Image._d3D9 | `D3D9` | [D3D11Image.cs:22](../GameWorld/GameWorldCore/GameWorld.Core/WpfWindow/Internals/D3D11Image.cs#L22) |
| D3D11Image._referenceCount | `int` | [D3D11Image.cs:23](../GameWorld/GameWorldCore/GameWorld.Core/WpfWindow/Internals/D3D11Image.cs#L23) |
| FolderPluginAssemblies.s_hooked | `bool` | [FolderPluginAssemblies.cs:18](../AssetEditor.Hosting/Plugins/FolderPluginAssemblies.cs#L18) |
| GameInformationDatabase.Games | `Dictionary<GameTypeEnum, GameInformation>` | [GameInformationDatabase.cs:74](../Shared/SharedCore/Shared.Core/Games/GameInformationDatabase.cs#L74) |
| Geometry.Rotate | `GizmoModel` | [Geometry.cs:23](../GameWorld/GameWorldCore/GameWorld.Core/Components/Gizmo/Geometry.cs#L23) |
| Geometry.Translate | `GizmoModel` | [Geometry.cs:28](../GameWorld/GameWorldCore/GameWorld.Core/Components/Gizmo/Geometry.cs#L28) |
| Geometry.Scale | `GizmoModel` | [Geometry.cs:33](../GameWorld/GameWorldCore/GameWorld.Core/Components/Gizmo/Geometry.cs#L33) |
| IconLibrary, 43 fields | `BitmapImage`, … | [IconLibrary.cs:11](../Shared/EmbeddedResources/IconLibrary.cs#L11) |
| Logging.IsConfigured | `bool` | [Logging.cs:27](../Shared/Logging/Shared.Core.Logging/Logging.cs#L27) |
| Logging.LogName | `string` | [Logging.cs:28](../Shared/Logging/Shared.Core.Logging/Logging.cs#L28) |
| Logging.CustomSink | `CustomLoggingSink?` | [Logging.cs:30](../Shared/Logging/Shared.Core.Logging/Logging.cs#L30) |
| MetaDataBuilder.s_color | `Color` | [MetaDataBuilder.cs:73](../Editors/MetaDataEditor/SuperView/Visualisation/MetaDataBuilder.cs#L73) |
| MetaDataBuilder.s_selectedColor | `Color` | [MetaDataBuilder.cs:74](../Editors/MetaDataEditor/SuperView/Visualisation/MetaDataBuilder.cs#L74) |
| OggVorbisEncoderFixes.s_applied | `bool` | [OggVorbisEncoderFixes.cs:20](../Shared/GameFiles/Wwise/Wem/V132/Encoding/OggVorbisEncoderFixes.cs#L20) |
| PackFileLog.IsLoggingEnabled | `bool` | [PackFileLog.cs:22](../Shared/SharedCore/Shared.Core/PackFiles/ErrorHandling/PackFileLog.cs#L22) |
| ScopeToken._scopeCounter | `int` | [ScopeToken.cs:5](../Shared/SharedCore/Shared.Core/DependencyInjection/ScopeToken.cs#L5) |
| ThemesController.ThemeDictionary | `ResourceDictionary` | [ThemesController.cs:10](../AssetEditor/Themes/ThemesController.cs#L10) |
| ThemesController.ControlColours | `ResourceDictionary` | [ThemesController.cs:16](../AssetEditor/Themes/ThemesController.cs#L16) |
| WaveformRendererService.DefaultPixelsPerPeak | `int` | [WaveformRendererService.cs:29](../Editors/Audio/WaveformVisualiser/Presentation/WaveformRendererService.cs#L29) |
| WaveformRendererService.DefaultSpacerPixels | `int` | [WaveformRendererService.cs:30](../Editors/Audio/WaveformVisualiser/Presentation/WaveformRendererService.cs#L30) |

| Class that asks the container for services | Calls | Project | First |
|---|---|---|---|
| App | 12 | AssetEditor | [App.xaml.cs:83](../AssetEditor/App.xaml.cs#L83) |
| DependencyInjectionContainer | 8 | GameWorld.Core | [DependencyInjectionContainer.cs:40](../GameWorld/GameWorldCore/GameWorld.Core/DependencyInjectionContainer.cs#L40) |
| ScopeRepository | 7 | Shared.Core | [ScopeRepository.cs:45](../Shared/SharedCore/Shared.Core/ToolCreation/ScopeRepository.cs#L45) |
| MeshEditorViewModel | 4 | Editors.KitbasherEditor | [MeshEditorViewModel.cs:36](../Editors/Kitbashing/KitbasherEditor/Core/SceneNodeEditor/Nodes/Mesh/MeshEditorViewModel.cs#L36) |
| DependencyInjectionConfig | 3 | AssetEditor.Hosting | [DependencyInjectionConfig.cs:78](../AssetEditor.Hosting/DependencyInjectionConfig.cs#L78) |
| OpenAboutWindowCommand | 2 | AssetEditor | [OpenAboutWindowCommand.cs:12](../AssetEditor/UiCommands/OpenAboutWindowCommand.cs#L12) |
| OpenSettingsDialogCommand | 2 | AssetEditor | [OpenSettingsDialogCommand.cs:20](../AssetEditor/UiCommands/OpenSettingsDialogCommand.cs#L20) |
| OpenUpdaterWindowCommand | 2 | AssetEditor | [OpenUpdaterWindowCommand.cs:23](../AssetEditor/UiCommands/OpenUpdaterWindowCommand.cs#L23) |
| ComponentInserter | 2 | GameWorld.Core | [ComponentInserter.cs:31](../GameWorld/GameWorldCore/GameWorld.Core/Components/ComponentInserter.cs#L31) |
| UiCommandFactory | 2 | Shared.Core | [UiCommandFactory.cs:36](../Shared/SharedCore/Shared.Core/Events/UiCommandFactory.cs#L36) |
| StartupTasks | 2 | Shared.Core | [IStartupTask.cs:29](../Shared/SharedCore/Shared.Core/Plugins/IStartupTask.cs#L29) |
| OpenAudioProjectConverterWindowCommand | 2 | Editors.AudioEditor | [OpenAudioProjectConverterWindowCommand.cs:14](../Editors/AudioEditor/Commands/Dialogs/OpenAudioProjectConverterWindowCommand.cs#L14) |
| OpenAudioProjectMergerWindowCommand | 2 | Editors.AudioEditor | [OpenAudioProjectMergerWindowCommand.cs:14](../Editors/AudioEditor/Commands/Dialogs/OpenAudioProjectMergerWindowCommand.cs#L14) |
| OpenDialogueEventMergerWindowCommand | 2 | Editors.AudioEditor | [OpenDialogueEventMergerWindowCommand.cs:14](../Editors/AudioEditor/Commands/Dialogs/OpenDialogueEventMergerWindowCommand.cs#L14) |
| OpenNewAudioProjectWindowCommand | 2 | Editors.AudioEditor | [OpenNewAudioProjectWindowCommand.cs:14](../Editors/AudioEditor/Commands/Dialogs/OpenNewAudioProjectWindowCommand.cs#L14) |
<!-- /generated:global-state -->

None of these caused a finding. `GameInformationDatabase.Games` and `ByteParsers` are set once and never replaced, so they could be read-only. `D3D11Host._graphicsDevice` is shared between 3D views on purpose. Service lookups are limited to startup, commands that open windows, and Kitbash's node panels.

## Layer 3: what happens at runtime

Written by hand. Red marks a step with a finding.

### Starting AE and loading plugins

```mermaid
sequenceDiagram
    participant App
    participant Installer as PluginInstaller
    participant DI as DependencyInjectionConfig
    participant Loader as PluginLoader
    participant Packs as PackFileService
    App->>Installer: ApplyPending (before any plugin's files are in use)
    App->>DI: Build
    DI->>Loader: core, host, then each plugin folder
    loop each plugin, after the ones it needs
        Loader->>Loader: snapshot services, register
        alt it fails
            Loader->>Loader: restore snapshot, record the reason
        end
    end
    DI-->>App: services
    App->>App: settings, language, first-time settings window
    App->>Packs: game packs as a database
    App->>App: StartupTasks, main window, version check
```

This holds up well. One bad plugin can't take the app or another plugin down, and Settings shows why it failed.

### Opening a file

```mermaid
flowchart TD
    A[Double-click in the tree] --> B[EditorManager.CreateFromFile]
    B --> C{Open already?<br/>compares PackFile objects}
    C -- yes --> D[Select that tab]
    C -- no --> E[Make the editor in its own DI scope]
    E --> F[LoadFile]
    F -- throws --> G[Destroy editor and scope, show the error]
    F -- ok --> H[New tab]
    I[Open or New inside an editor] --> J{Does this editor ask<br/>about unsaved edits?}
    J -- most do --> K[Replace the document]
    J -- Audio Editor, Super View --> L[Edits are lost]
    classDef bad stroke:#d33,stroke-width:3px
    class C,J,L bad
```

Findings 3, 4, 8 and 10.

### A pack change reaching the editors

```mermaid
sequenceDiagram
    participant Tree as Pack tree command
    participant Svc as PackFileService
    participant Pack as Container
    participant Hub as Global event hub
    participant Ed as EditorManager and editors
    Tree->>Tree: rename folder sets the node's name first (2)
    Tree->>Svc: delete, move, rename
    rect rgb(255, 225, 225)
    Svc->>Hub: removed (delete and move only, 6)
    Hub->>Tree: node removed
    Hub->>Ed: editor closed, if it implements IFileEditor (7)
    Svc->>Pack: do it, replacing whatever is at the new path (1)
    end
    Svc->>Hub: renamed, added or done
    Hub->>Tree: mark as unsaved
    Note over Pack,Hub: Folder projects also report outside changes, unless AE is writing or Windows dropped them (9)
```

The hub itself is sound: an error in one listener is logged and doesn't stop the others.

### The life of a 3D editor

```mermaid
sequenceDiagram
    participant Man as EditorManager
    participant Scope as DI scope
    participant Ed as Editor
    participant Game as WpfGame (3D view)
    participant Lib as ResourceLibrary (shared)
    Man->>Scope: create
    Scope->>Ed: create, with its own event hub
    Ed->>Game: add components in update order
    Game->>Lib: shaders, loaded once for the app (16)
    Ed->>Scope: textures and buffers, tracked per scope
    Note over Man,Ed: setup callback runs here, with no clean-up if it throws (13)
    Man->>Ed: Close, while its services still work
    Man->>Scope: dispose
    Scope->>Ed: Dispose
    Scope->>Game: components and tracked graphics resources
```

Closing works in the right order, and an error in `Close` doesn't stop the rest.

## What was not covered

- Nothing was tried in the running app. The reproduced findings are from tests against the real services, the pack tree and the editors' view models, not from clicking.
- The dead code list only covers types nothing refers to. The extraction also shows about 70 unused members in `GameWorld.Core`, which were not checked one by one.
- File format correctness, rendering quality and performance are out of scope.

## Regenerating

```
dotnet build AssetEditor.sln
cd AiDocumentation/structure-analysis-tools/run-3
dotnet run extract.cs -- ../../../AssetEditor.sln extracted.json
python -X utf8 graphs.py extracted.json
```

The extraction takes about a minute and a half and writes 20 MB, so don't commit it. `graphs.py` replaces the blocks between `generated` comments in this file and leaves the rest alone.
