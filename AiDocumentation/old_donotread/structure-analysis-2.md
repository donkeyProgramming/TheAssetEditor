# Structure analysis

The structure of Asset Editor at commit 2a94a62a8 (December 2026), and the problems found in it. This is the second
run of the analysis, made from scratch: the diagrams were generated again and the code was read again, without using
the findings of the first run.

It looks at three layers: the projects, the namespaces inside the larger projects, and four flows at run time. A
diagram edge is only a lead. Every finding below was confirmed by reading the code, and the ones marked **tested**
were also reproduced with a throwaway test. Nothing was checked in the running application. No code was changed.

- **High**: a user can lose work, or have it saved in the wrong place.
- **Medium**: the application visibly misbehaves, or the structure makes many ordinary changes harder.
- **Low**: worth fixing when someone is already working there.

## Summary

The project structure is in good shape. No project references a higher layer, internals are shared only with test
projects, and Shared.Core, Shared.Ui, Shared.GameFormats, Editors.Shared.Core and AssetEditor.Hosting have no
namespace cycles. The serious problems are in how an open editor keeps track of its file.

| # | Severity | Finding | Where | Suggested direction |
|---|---|---|---|---|
| [1](#f1) | High | Saving can write to a different file that has the same name | `PackFileService.ResolveFile` | Never use the name to decide where to save |
| [2](#f2) | High | An editor opened in its own window closes without asking about unsaved changes | `EditorManager.CreateWindow` | Track these editors like tabs, or open them read-only |
| [3](#f3) | Medium | Renaming a folder in a folder project disconnects the editors open on its files | `SystemFolderContainer.RenameDirectory` | Keep the `PackFile` objects, as a rename of one file does |
| [4](#f4) | Medium | An error between building the services and showing the main window leaves a process with no window | `App.OnStartup` | Shut down whenever there is no main window |
| [5](#f5) | Medium | Deleted .wav files stay in the Audio Editor's file list | `AudioFilesExplorerViewModel` | Publish an event after the removal, and listen to that |
| [6](#f6) | Medium | A command that fails is only logged, and is still added to the undo stack | `CommandManager` | Push it after it succeeds, and tell the user |
| [7](#f7) | Medium | An animation error opens a message box from the render loop and discards the exception | `AnimationPlayer.Refresh` | Log it, and report it outside the frame |
| [8](#f8) | Medium | About 150 direct `MessageBox.Show` calls bypass the dialog service | 62 of them in KeyframeEditor | Use `IMessageDialogs` and localised text |
| [9](#f9) | Medium | GameWorld.Core contains the Keyframe Editor's commands and much of the Kitbash Editor's model | `GameWorld.Core/Commands/Bone` and others | Move what only one editor uses into that editor |
| [10](#f10) | Medium | Components, Commands, Services and WpfWindow in GameWorld.Core form one cycle | GameWorld.Core | Take Services and WpfWindow out of it |
| [11](#f11) | Medium | BmdEditor's services work on its view models, and the Audio Editor's core on its tree nodes | `Editors/BmdEditor/Services`, `Editors/AudioEditor/Core` | Have services take the data model |
| [12](#f12) | Low | Three editors don't refresh when a pack is reloaded from disk | SuperView, VFX Editor, Mount Animation Creator | Handle `PackFileContainerReloadedEvent` |
| [13](#f13) | Low | A scope is never disposed if creating its editor fails | `ScopeRepository.CreateScope` | Dispose it before rethrowing |
| [14](#f14) | Low | The gizmo only works because of the order in which components are registered | `GameWorld.Core` DI container | Make it tolerate the early event |
| [15](#f15) | Low | `sendEvent: false` is ignored | `SelectionManager` | Honour it or remove it |
| [16](#f16) | Low | The report of leaked graphics resources is commented out | `GraphicsResourceCreator.Dispose` | Log it in debug builds |
| [17](#f17) | Low | `ISaveableEditor.Save` is never called, and the Kitbash Editor's returns true without saving | `IEditorInterface.cs` | Remove it from the interface |
| [18](#f18) | Low | `ShouldBlockCloseCommand` returns true when closing is fine | `EditorManager` | Rename or invert it |
| [19](#f19) | Low | Editors.Audio holds code that only one audio editor uses | `Editors/Audio/Shared` | Move it to the editor that uses it |
| [20](#f20) | Low | Four project references aren't used | See below | Remove them |
| [21](#f21) | Low | Two multi-select tree views, and the same search code in two containers | AudioEditor and Kitbasher, pack containers | Share one of each |
| [22](#f22) | Low | Unused code | See below | Delete it |
| [23](#f23) | Low | The Kitbash Editor's namespaces don't match its folders | `Editors/Kitbashing` | Rename them |
| [24](#f24) | Low | Two test projects use a System.Drawing.Common version with a critical vulnerability warning | Test.Audio, Test.MusicProjectEditor | Update it |

Findings 1 and 3 belong together. Fixing only 3 leaves the deleted file case of 1.

## Layer 1: project graph

<!-- generated:layer1-production -->
```mermaid
flowchart BT
  subgraph L0["Shared"]
    Shared_ByteParsing["Shared.ByteParsing"]
    Shared_Core["Shared.Core"]
    Shared_CoreLog["Shared.CoreLog"]
    Shared_EmbeddedResources["Shared.EmbeddedResources"]
    Shared_GameFormats["Shared.GameFormats"]
    Shared_Ui["Shared.Ui"]
  end
  subgraph L1["GameWorld"]
    ContentProject["ContentProject"]
    GameWorld_Core["GameWorld.Core"]
    MeshDecimator["MeshDecimator"]
  end
  subgraph L2["Editors.Shared"]
    Editors_Shared_Core["Editors.Shared.Core"]
  end
  subgraph L3["Hosting"]
    AssetEditor_Hosting["AssetEditor.Hosting"]
  end
  subgraph L4["Plugins"]
    direction LR
    Editor_VisualSkeletonEditor["Editor.VisualSkeletonEditor"]
    Editors_AnimatioReTarget["Editors.AnimatioReTarget"]
    Editors_AnimationFragmentEditor["Editors.AnimationFragmentEditor"]
    Editors_AnimationMeta["Editors.AnimationMeta"]
    Editors_Audio["Editors.Audio"]
    Editors_AudioEditor["Editors.AudioEditor"]
    Editors_AudioExplorer["Editors.AudioExplorer"]
    Editors_BmdEditor["Editors.BmdEditor"]
    Editors_CampaignAnimationSetEditor["Editors.CampaignAnimationSetEditor"]
    Editors_CscEditor["Editors.CscEditor"]
    Editors_GltfImportExport["Editors.GltfImportExport"]
    Editors_HelloEditor["Editors.HelloEditor"]
    Editors_Ipc["Editors.Ipc"]
    Editors_KeyframeEditor["Editors.KeyframeEditor"]
    Editors_KitbasherEditor["Editors.KitbasherEditor"]
    Editors_MusicDatEditor["Editors.MusicDatEditor"]
    Editors_MusicProjectEditor["Editors.MusicProjectEditor"]
    Editors_Reports["Editors.Reports"]
    Editors_RiderAnimationEditor["Editors.RiderAnimationEditor"]
    Editors_SuperView["Editors.SuperView"]
    Editors_TextureEditor["Editors.TextureEditor"]
    Editors_TextureImportExport["Editors.TextureImportExport"]
    Editors_Twui["Editors.Twui"]
    Editors_VfxEditor["Editors.VfxEditor"]
  end
  subgraph L5["Host"]
    AssetEditor["AssetEditor"]
  end
  AssetEditorUpdater["AssetEditorUpdater"]
  AssetEditor --> AssetEditor_Hosting
  AssetEditor --> Editors_Shared_Core
  AssetEditor_Hosting --> GameWorld_Core
  AssetEditor_Hosting --> Shared_Ui
  ContentProject --> Shared_Core
  Editor_VisualSkeletonEditor --> Editors_Shared_Core
  Editors_AnimatioReTarget --> Editors_Shared_Core
  Editors_AnimationFragmentEditor --> Editors_Shared_Core
  Editors_AnimationMeta --> GameWorld_Core
  Editors_AnimationMeta --> Shared_Ui
  Editors_Audio --> Shared_GameFormats
  Editors_Audio --> Shared_Ui
  Editors_AudioEditor --> Editors_Audio
  Editors_AudioExplorer --> Editors_Audio
  Editors_BmdEditor --> GameWorld_Core
  Editors_BmdEditor --> Shared_Ui
  Editors_CampaignAnimationSetEditor --> Editors_Shared_Core
  Editors_CscEditor --> GameWorld_Core
  Editors_CscEditor --> Shared_Ui
  Editors_GltfImportExport --> Editors_TextureImportExport
  Editors_HelloEditor --> Editors_Shared_Core
  Editors_Ipc --> Shared_Core
  Editors_KeyframeEditor --> Editors_Shared_Core
  Editors_KitbasherEditor --> Editors_Shared_Core
  Editors_KitbasherEditor --> MeshDecimator
  Editors_MusicDatEditor --> Editors_Audio
  Editors_MusicProjectEditor --> Editors_Audio
  Editors_Reports --> Shared_GameFormats
  Editors_Reports --> Shared_Ui
  Editors_RiderAnimationEditor --> Editors_Shared_Core
  Editors_Shared_Core --> GameWorld_Core
  Editors_Shared_Core --> Shared_Ui
  Editors_SuperView --> Editors_AnimationMeta
  Editors_SuperView --> Editors_Shared_Core
  Editors_TextureEditor --> GameWorld_Core
  Editors_TextureEditor --> Shared_Ui
  Editors_TextureImportExport --> Editors_Shared_Core
  Editors_Twui --> GameWorld_Core
  Editors_Twui --> Shared_Ui
  Editors_VfxEditor --> Editors_Shared_Core
  GameWorld_Core --> ContentProject
  GameWorld_Core --> Shared_EmbeddedResources
  GameWorld_Core --> Shared_GameFormats
  Shared_Core --> Shared_ByteParsing
  Shared_Core --> Shared_CoreLog
  Shared_EmbeddedResources --> Shared_CoreLog
  Shared_GameFormats --> Shared_Core
  Shared_Ui --> Shared_Core
  Shared_Ui --> Shared_EmbeddedResources
  linkStyle 12 stroke:#ff7f0e,stroke-width:3px
  linkStyle 13 stroke:#ff7f0e,stroke-width:3px
  linkStyle 19 stroke:#ff7f0e,stroke-width:3px
  linkStyle 25 stroke:#ff7f0e,stroke-width:3px
  linkStyle 26 stroke:#ff7f0e,stroke-width:3px
  linkStyle 32 stroke:#ff7f0e,stroke-width:3px
  classDef bypass fill:#fff3cd,stroke:#b8860b
  class Editors_AnimationMeta,Editors_BmdEditor,Editors_CscEditor,Editors_TextureEditor,Editors_Twui bypass
```

Arrows point from a project to what it references. Transitively reduced: a reference implied by a longer path is left out (114 references, 49 drawn). Orange: plugin → plugin. Red: up-layer, or InternalsVisibleTo to a production assembly (dashed). Yellow: plugin that reaches GameWorld.Core without Editors.Shared.Core. The host also lists every plugin as a PluginReference (build order and shipping only, not a compile reference); those 23 edges aren't drawn.
<!-- /generated:layer1-production -->

### Findings

<a id="f20"></a>**20. Unused project references (Low).** Nothing in the compiled code or the XAML uses these. The other
references without compiled uses are there for a reason, such as the content build or an assembly used only in XAML.

- Editors.AnimationMeta → GameWorld.Core, which should become Shared.GameFormats
- Editors.TextureImportExport → GameWorld.Core
- Editors.CampaignAnimationSetEditor → Editors.Shared.Core
- ContentProject → Shared.Core

The solution builds with all four changes made. AnimationMeta needs the replacement because it uses Shared.GameFormats
and now gets it only through GameWorld.Core.

<a id="f24"></a>**24. Vulnerable test dependency (Low).** Building Test.Audio and Test.MusicProjectEditor gives warning
NU1904 for System.Drawing.Common 5.0.1. The shipped projects don't give this warning.

### Checked and not a problem

- **Plugin to plugin references.** Editors.Audio is a shared library that happens to be a plugin, so the four audio
  editors referencing it is intended. Editors.SuperView uses five types of Editors.AnimationMeta, and
  Editors.GltfImportExport uses four of Editors.TextureImportExport. Both are real uses, and the plugin manifest
  declares what a plugin depends on.
- **Plugins that skip Editors.Shared.Core.** BmdEditor, CscEditor, TextureEditor and Twui draw a scene of their own
  and don't use the shared reference model and animation player. AnimationMeta is on the list only because of the
  unused reference in finding 20.
- **AssetEditor → Editors.Shared.Core** has no compiled use. It is there for the plugin that stays inside the exe.

### What the script reports

<!-- generated:layer1-checks -->
- Plugin -> plugin reference: Editors.AudioEditor -> Editors.Audio
- Plugin -> plugin reference: Editors.AudioExplorer -> Editors.Audio
- Plugin -> plugin reference: Editors.GltfImportExport -> Editors.TextureImportExport
- Plugin -> plugin reference: Editors.SuperView -> Editors.AnimationMeta
- Plugin -> plugin reference: Editors.MusicDatEditor -> Editors.Audio
- Plugin -> plugin reference: Editors.MusicProjectEditor -> Editors.Audio
- Plugin reaches GameWorld.Core without Editors.Shared.Core: Editors.BmdEditor
- Plugin reaches GameWorld.Core without Editors.Shared.Core: Editors.CscEditor
- Plugin reaches GameWorld.Core without Editors.Shared.Core: Editors.AnimationMeta
- Plugin reaches GameWorld.Core without Editors.Shared.Core: Editors.TextureEditor
- Plugin reaches GameWorld.Core without Editors.Shared.Core: Editors.Twui
<!-- /generated:layer1-checks -->

<details>
<summary>Test projects</summary>

<!-- generated:layer1-tests -->
| Test project | References (production) | References (test helpers) |
|---|---|---|
| GameWorld.CoreTest | GameWorld.Core | Test.TestingUtility |
| Shared.ByteParsingTest | Shared.ByteParsing | - |
| Shared.CoreTest | Shared.Core | Test.TestingUtility |
| Shared.UiTest | Shared.Ui | Test.TestingUtility |
| Test.AnimatioReTarget | Editors.AnimatioReTarget | Test.TestingUtility |
| Test.AnimationMeta | Editors.AnimationMeta | Test.TestingUtility |
| Test.Audio | Editors.Audio, Editors.AudioEditor, Editors.AudioExplorer | - |
| Test.BmdEditor | Editors.BmdEditor | Test.TestingUtility |
| Test.CampaignAnimationSetEditor | Editors.CampaignAnimationSetEditor | - |
| Test.CscEditor | Editors.CscEditor | Test.TestingUtility |
| Test.E2EVerification | AssetEditor, Editor.VisualSkeletonEditor, Editors.AnimatioReTarget, Editors.AnimationFragmentEditor, Editors.AnimationMeta, Editors.Audio, Editors.AudioEditor, Editors.AudioExplorer, Editors.BmdEditor, Editors.CampaignAnimationSetEditor, Editors.CscEditor, Editors.GltfImportExport, Editors.HelloEditor, Editors.Ipc, Editors.KeyframeEditor, Editors.KitbasherEditor, Editors.MusicDatEditor, Editors.MusicProjectEditor, Editors.Reports, Editors.RiderAnimationEditor, Editors.SuperView, Editors.TextureEditor, Editors.TextureImportExport, Editors.Twui, Editors.VfxEditor | Test.TestingUtility |
| Test.Editors.Shared.Core | Editors.Shared.Core | Test.TestingUtility |
| Test.GltfImportExport | Editors.GltfImportExport | Test.TestingUtility |
| Test.HelloEditor | AssetEditor, Editors.HelloEditor | Test.TestingUtility |
| Test.Ipc | Editors.Ipc | - |
| Test.KeyframeEditor | Editors.KeyframeEditor | Test.TestingUtility |
| Test.KitbashEditor | Editors.KitbasherEditor | Test.TestingUtility |
| Test.MusicProjectEditor | Editors.Audio, Editors.MusicProjectEditor | - |
| Test.RiderAnimationEditor | Editors.RiderAnimationEditor | Test.TestingUtility |
| Test.SkeletonEditor | Editor.VisualSkeletonEditor | Test.TestingUtility |
| Test.SuperView | Editors.SuperView | Test.TestingUtility |
| Test.TestingUtility | AssetEditor.Hosting, Shared.Core | - |
| Test.TextureImportExport | Editors.TextureImportExport | Test.TestingUtility |
| Test.VfxEditor | Editors.VfxEditor | Test.TestingUtility |
<!-- /generated:layer1-tests -->

Test.E2EVerification references every plugin because it starts the whole application.

</details>

<details>
<summary>InternalsVisibleTo</summary>

<!-- generated:layer1-ivt -->
| Grants internals of | To | Exists | Is a test | Where |
|---|---|---|---|---|
| Editors.Audio | Test.Audio | yes | yes | Editors/Audio/Editors.Audio.csproj |
| Editors.Audio | Test.MusicProjectEditor | yes | yes | Editors/Audio/Editors.Audio.csproj |
| Editors.AudioEditor | Test.Audio | yes | yes | Editors/AudioEditor/Editors.AudioEditor.csproj |
| Editors.AudioExplorer | Test.Audio | yes | yes | Editors/AudioExplorer/Editors.AudioExplorer.csproj |
| Editors.CampaignAnimationSetEditor | Test.CampaignAnimationSetEditor | yes | yes | Editors/CampaignAnimationSetEditor/Editors.CampaignAnimationSetEditor/Editors.CampaignAnimationSetEditor.csproj |
| Editors.CscEditor | Test.CscEditor | yes | yes | Editors/CscEditor/Editors.CscEditor/Editors.CscEditor.csproj |
| Editors.GltfImportExport | Test.GltfImportExport | yes | yes | Editors/ImportExport/Editors.GltfImportExport/Assembly.cs:3 |
| Editors.Ipc | Test.Ipc | yes | yes | Editors/Ipc/IpcEditor/Editors.Ipc.csproj |
| Editors.KeyframeEditor | Test.KeyframeEditor | yes | yes | Editors/KeyframeEditor/Editors.KeyframeEditor.csproj |
| Editors.MusicProjectEditor | Test.MusicProjectEditor | yes | yes | Editors/MusicProjectEditor/Editors.MusicProjectEditor.csproj |
| Editors.RiderAnimationEditor | Test.RiderAnimationEditor | yes | yes | Editors/RiderAnimationEditor/Editors.RiderAnimationEditor.csproj |
| Editors.Shared.Core | Test.Editors.Shared.Core | yes | yes | Editors/Shared/Editors.Shared.Core/Editors.Shared.Core.csproj |
| Editors.TextureImportExport | Test.TextureImportExport | yes | yes | Editors/ImportExport/Editors.TextureImportExport/Editors.TextureImportExport.csproj |
| Editors.VfxEditor | Test.VfxEditor | yes | yes | Editors/VfxEditor/Editors.VfxEditor/Editors.VfxEditor.csproj |
| GameWorld.Core | GameWorld.CoreTest | yes | yes | GameWorld/GameWorldCore/GameWorld.Core/Assembly.cs:2 |
| GameWorld.Core | Test.KeyframeEditor | yes | yes | GameWorld/GameWorldCore/GameWorld.Core/Assembly.cs:3 |
| GameWorld.Core | Test.E2EVerification | yes | yes | GameWorld/GameWorldCore/GameWorld.Core/Assembly.cs:4 |
| Shared.Core | Test.TestingUtility | yes | yes | Shared/SharedCore/Shared.Core/Assembly.cs:2 |
| Shared.Core | GameWorld.CoreTest | yes | yes | Shared/SharedCore/Shared.Core/Assembly.cs:3 |
| Shared.Core | Shared.CoreTest | yes | yes | Shared/SharedCore/Shared.Core/Assembly.cs:4 |
| Shared.Core | Shared.UiTest | yes | yes | Shared/SharedCore/Shared.Core/Assembly.cs:5 |
| Shared.Core | Test.GltfImportExport | yes | yes | Shared/SharedCore/Shared.Core/Assembly.cs:6 |
| Shared.Core | Test.TextureImportExport | yes | yes | Shared/SharedCore/Shared.Core/Assembly.cs:7 |
| Shared.Core | Test.AnimatioReTarget | yes | yes | Shared/SharedCore/Shared.Core/Assembly.cs:8 |
| Shared.Core | Test.KitbashEditor | yes | yes | Shared/SharedCore/Shared.Core/Assembly.cs:9 |
| Shared.Core | Test.VfxEditor | yes | yes | Shared/SharedCore/Shared.Core/Assembly.cs:10 |
| Shared.Core | Test.MusicProjectEditor | yes | yes | Shared/SharedCore/Shared.Core/Assembly.cs:11 |
| Shared.Ui | Shared.UiTest | yes | yes | Shared/SharedUI/Shared.Ui/Shared.Ui.csproj |
| Test.TestingUtility | Shared.CoreTest | yes | yes | Testing/Shared/TestUtility/PackFileSerivceTestHelper.cs:12 |
| Test.TestingUtility | Shared.UiTest | yes | yes | Testing/Shared/TestUtility/PackFileSerivceTestHelper.cs:13 |
| Test.TestingUtility | GameWorld.CoreTest | yes | yes | Testing/Shared/TestUtility/PackFileSerivceTestHelper.cs:14 |
| Test.TestingUtility | Test.GltfImportExport | yes | yes | Testing/Shared/TestUtility/PackFileSerivceTestHelper.cs:15 |
| Test.TestingUtility | Test.KitbashEditor | yes | yes | Testing/Shared/TestUtility/PackFileSerivceTestHelper.cs:16 |
| Test.TestingUtility | Test.VfxEditor | yes | yes | Testing/Shared/TestUtility/PackFileSerivceTestHelper.cs:17 |
<!-- /generated:layer1-ivt -->

</details>

## Layer 2: inside the larger projects

Edges that are part of a namespace cycle are coloured.

### GameWorld.Core

<!-- generated:layer2-GameWorld.Core -->
```mermaid
flowchart LR
  GameWorld_Core["GameWorld.Core"]
  GameWorld_Core_Animation["Animation"]
  GameWorld_Core_Commands["Commands"]
  GameWorld_Core_Components["Components"]
  GameWorld_Core_Rendering["Rendering"]
  GameWorld_Core_SceneNodes["SceneNodes"]
  GameWorld_Core_Services["Services"]
  GameWorld_Core_Utility["Utility"]
  GameWorld_Core_Vfx["Vfx"]
  GameWorld_Core_WpfWindow["WpfWindow"]
  GameWorld_Core -->|18| GameWorld_Core_Commands
  GameWorld_Core -->|29| GameWorld_Core_Components
  GameWorld_Core -->|12| GameWorld_Core_Rendering
  GameWorld_Core -->|9| GameWorld_Core_Services
  GameWorld_Core -->|1| GameWorld_Core_Utility
  GameWorld_Core -->|4| GameWorld_Core_WpfWindow
  GameWorld_Core_Commands -->|60| GameWorld_Core_Animation
  GameWorld_Core_Commands -->|49| GameWorld_Core_Components
  GameWorld_Core_Commands -->|2| GameWorld_Core_Rendering
  GameWorld_Core_Commands -->|8| GameWorld_Core_SceneNodes
  GameWorld_Core_Components -->|9| GameWorld_Core_Animation
  GameWorld_Core_Components -->|24| GameWorld_Core_Commands
  GameWorld_Core_Components -->|132| GameWorld_Core_Rendering
  GameWorld_Core_Components -->|93| GameWorld_Core_SceneNodes
  GameWorld_Core_Components -->|4| GameWorld_Core_Services
  GameWorld_Core_Components -->|8| GameWorld_Core_Utility
  GameWorld_Core_Components -->|11| GameWorld_Core_WpfWindow
  GameWorld_Core_SceneNodes -->|14| GameWorld_Core_Animation
  GameWorld_Core_SceneNodes -->|23| GameWorld_Core_Rendering
  GameWorld_Core_Services -->|10| GameWorld_Core_Animation
  GameWorld_Core_Services -->|20| GameWorld_Core_Components
  GameWorld_Core_Services -->|5| GameWorld_Core_Rendering
  GameWorld_Core_Services -->|41| GameWorld_Core_SceneNodes
  GameWorld_Core_Utility -->|2| GameWorld_Core_Animation
  GameWorld_Core_Utility -->|10| GameWorld_Core_Rendering
  GameWorld_Core_Utility -->|2| GameWorld_Core_SceneNodes
  GameWorld_Core_Vfx -->|7| GameWorld_Core_Animation
  GameWorld_Core_Vfx -->|33| GameWorld_Core_Rendering
  GameWorld_Core_Vfx -->|11| GameWorld_Core_SceneNodes
  GameWorld_Core_WpfWindow -->|34| GameWorld_Core_Components
  GameWorld_Core_WpfWindow -->|6| GameWorld_Core_Rendering
  linkStyle 7 stroke:#d62728,stroke-width:2px
  linkStyle 11 stroke:#d62728,stroke-width:2px
  linkStyle 14 stroke:#d62728,stroke-width:2px
  linkStyle 16 stroke:#d62728,stroke-width:2px
  linkStyle 20 stroke:#d62728,stroke-width:2px
  linkStyle 29 stroke:#d62728,stroke-width:2px
```

Namespaces of GameWorld.Core collapsed to 3 segments, shown without the GameWorld.Core. prefix. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (1 cycle group, 6 edges).
<!-- /generated:layer2-GameWorld.Core -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-GameWorld.Core-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| GameWorld.Core | AssetEditor.Hosting (1) |
| Animation | Editors.KitbasherEditor (10), Editors.RiderAnimationEditor (9), Editors.SuperView (8), Editors.Shared.Core (7), Editors.AnimatioReTarget (4), Editor.VisualSkeletonEditor (3), Editors.CampaignAnimationSetEditor (2), Editors.CscEditor (2), Editors.GltfImportExport (1), Editors.KeyframeEditor (1), Editors.VfxEditor (1) |
| Commands | Editors.KeyframeEditor (5), Editors.KitbasherEditor (1), Editors.RiderAnimationEditor (1) |
| Components | Editors.KitbasherEditor (59), Editors.BmdEditor (4), Editors.CscEditor (4), Editors.Shared.Core (4), Editors.SuperView (3), Editors.KeyframeEditor (2), Editors.VfxEditor (2), Editors.AnimatioReTarget (1), Editors.RiderAnimationEditor (1), Editors.Twui (1), Editors.HelloEditor (1) |
| Rendering | Editors.KitbasherEditor (31), Editors.BmdEditor (3), Editors.SuperView (3), Editors.CscEditor (2), Editors.TextureEditor (2), Editors.Twui (2), Editors.VfxEditor (2), AssetEditor (1), Editors.AnimatioReTarget (1), Editors.Shared.Core (1), Editors.HelloEditor (1) |
| SceneNodes | Editors.KitbasherEditor (77), Editors.SuperView (7), Editors.BmdEditor (4), Editors.CscEditor (3), Editors.RiderAnimationEditor (2), Editors.Shared.Core (2), Editors.AnimatioReTarget (1), Editors.KeyframeEditor (1), Editors.VfxEditor (1) |
| Services | Editors.KitbasherEditor (10), Editors.GltfImportExport (8), Editors.RiderAnimationEditor (6), Editors.Shared.Core (6), Editors.AnimationFragmentEditor (5), Editors.AnimatioReTarget (4), Editors.BmdEditor (1), Editors.CscEditor (1), Editors.SuperView (1), Editors.VfxEditor (1) |
| Utility | - |
| Vfx | Editors.VfxEditor (3), Editors.SuperView (2) |
| WpfWindow | Editors.Shared.Core (3), Editors.Twui (3), Editors.KitbasherEditor (2), Editors.BmdEditor (1), Editors.CscEditor (1), Editors.TextureEditor (1), Editors.VfxEditor (1) |
<!-- /generated:layer2-GameWorld.Core-consumers -->

</details>

<a id="f9"></a>**9. Code of one editor in GameWorld.Core (Medium).** The compiled assemblies show which shared types only
one editor uses:

- **Keyframe Editor, 16 types.** Eleven of the thirteen bone commands in `Commands/Bone` are created only there. All
  of them are registered for every editor in `DependencyInjectionContainer.cs:116-128`.
- **Kitbash Editor, 30 types.** Among them are the scene nodes `MainEditableNode`, `SlotsNode`, `SlotNode`,
  `VariantMeshNode` and `WsModelGroup`, the code that writes materials (`MaterialToRmvSerializer`,
  `MaterialToWsMaterialFactory`) and `PrimitiveConstructor`.

Someone changing the renderer has to work around both. Start with the eleven bone commands, as nothing else in
GameWorld.Core uses them apart from their registration. Some Kitbash types have to stay because the model loader or
the renderer uses them, such as the material capabilities.

<a id="f10"></a>**10. One cycle through most of GameWorld.Core (Medium).** Components, Commands, Services and WpfWindow
all reach each other, so none can be understood or moved alone. The six edges differ a lot:

| Edge | Uses | Cause |
|---|---|---|
| Components → Services | 4 | `ViewportNavigationHost` and `ViewportSelector` use `FocusSelectableObjectService` |
| Components → WpfWindow | 11 | `KeyboardComponent` and others use `WpfKeyboard` and `IWpfGame` |
| Services → Components | 20 | Among others, `FocusSelectableObjectService` uses the camera, scene and selection |
| Components → Commands | 24 | The gizmo and `SelectionComponent` create commands |
| WpfWindow → Components | 34 | Input types such as `ViewportModifiers` |
| Commands → Components | 49 | Commands change the selection |

Moving `FocusSelectableObjectService` into Components removes Services from the cycle. Moving the input types next to
`WpfKeyboard` does most of the work for WpfWindow. Commands and Components are one subject and can stay together.

<a id="f15"></a>**15. An ignored parameter (Low).** `SelectionManager_SelectionChanged`
(`Components/Selection/SelectionManager.cs:115`) takes `sendEvent` and publishes the event whatever its value.
`Initialize` passes false and gets an event anyway. See finding 14.

The largest classes are `Gizmo` (738 lines), `BloomFilter` (586), `ParticleRenderItem` (555) and
`SkeletonAnimationLookUpHelper` (520). `GizmoComponent` and `ViewportNavigationHost` take 11 constructor parameters.
Each still does one job, so these aren't findings.

### Shared.Ui

<!-- generated:layer2-Shared.Ui -->
```mermaid
flowchart LR
  _global_["(global)"]
  Shared_Ui["Shared.Ui"]
  Shared_Ui_BaseDialogs["Shared.Ui.BaseDialogs"]
  Shared_Ui_BaseDialogs_ColourPickerButton["Shared.Ui.BaseDialogs.ColourPickerButton"]
  Shared_Ui_BaseDialogs_ErrorListDialog["Shared.Ui.BaseDialogs.ErrorListDialog"]
  Shared_Ui_BaseDialogs_FilterDialog["Shared.Ui.BaseDialogs.FilterDialog"]
  Shared_Ui_BaseDialogs_MathViews["Shared.Ui.BaseDialogs.MathViews"]
  Shared_Ui_BaseDialogs_PackFileTree["Shared.Ui.BaseDialogs.PackFileTree"]
  Shared_Ui_BaseDialogs_SelectionListDialog["Shared.Ui.BaseDialogs.SelectionListDialog"]
  Shared_Ui_BaseDialogs_StandardDialog["Shared.Ui.BaseDialogs.StandardDialog"]
  Shared_Ui_BaseDialogs_ToolSelector["Shared.Ui.BaseDialogs.ToolSelector"]
  Shared_Ui_Common["Shared.Ui.Common"]
  Shared_Ui_Common_Behaviors["Shared.Ui.Common.Behaviors"]
  Shared_Ui_Common_DataTemplates["Shared.Ui.Common.DataTemplates"]
  Shared_Ui_Common_Timeline["Shared.Ui.Common.Timeline"]
  Shared_Ui_Common_ValueConverters["Shared.Ui.Common.ValueConverters"]
  WindowHandling["WindowHandling"]
  _global_ -->|1| Shared_Ui_BaseDialogs
  _global_ -->|1| Shared_Ui_Common_DataTemplates
  _global_ -->|10| Shared_Ui_Common_ValueConverters
  Shared_Ui -->|105| Shared_Ui_BaseDialogs_PackFileTree
  Shared_Ui -->|3| Shared_Ui_BaseDialogs_StandardDialog
  Shared_Ui -->|1| Shared_Ui_BaseDialogs_ToolSelector
  Shared_Ui -->|2| Shared_Ui_Common
  Shared_Ui_BaseDialogs -->|1| Shared_Ui_BaseDialogs_MathViews
  Shared_Ui_BaseDialogs -->|4| Shared_Ui_Common_Behaviors
  Shared_Ui_BaseDialogs_FilterDialog -->|5| Shared_Ui_Common
  Shared_Ui_BaseDialogs_FilterDialog -->|1| Shared_Ui_Common_Behaviors
  Shared_Ui_BaseDialogs_MathViews -->|9| Shared_Ui_Common_Behaviors
  Shared_Ui_BaseDialogs_PackFileTree -->|6| Shared_Ui_Common
  Shared_Ui_BaseDialogs_PackFileTree -->|2| Shared_Ui_Common_Behaviors
  Shared_Ui_BaseDialogs_SelectionListDialog -->|1| Shared_Ui_Common
  Shared_Ui_BaseDialogs_SelectionListDialog -->|1| Shared_Ui_Common_Behaviors
  Shared_Ui_BaseDialogs_StandardDialog -->|2| Shared_Ui_BaseDialogs
  Shared_Ui_BaseDialogs_StandardDialog -->|1| Shared_Ui_BaseDialogs_ErrorListDialog
  Shared_Ui_BaseDialogs_StandardDialog -->|22| Shared_Ui_BaseDialogs_PackFileTree
  Shared_Ui_BaseDialogs_StandardDialog -->|2| Shared_Ui_Common
```

Namespaces of Shared.Ui collapsed to 4 segments. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (0 cycle groups, 0 edges).
<!-- /generated:layer2-Shared.Ui -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-Shared.Ui-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| (global) | - |
| Shared.Ui | AssetEditor.Hosting (1) |
| Shared.Ui.BaseDialogs | Editors.KitbasherEditor (5), Editors.AnimationFragmentEditor (3), AssetEditor (2), Editors.Reports (1), Editors.TextureEditor (1), Editors.Shared.Core (1), Editors.Twui (1) |
| Shared.Ui.BaseDialogs.ColourPickerButton | Editors.KitbasherEditor (6), Editors.Shared.Core (3), AssetEditor (2) |
| Shared.Ui.BaseDialogs.ErrorListDialog | Editors.AnimationFragmentEditor (3), Editors.CampaignAnimationSetEditor (1), Editors.KitbasherEditor (1) |
| Shared.Ui.BaseDialogs.FilterDialog | Editors.KitbasherEditor (2) |
| Shared.Ui.BaseDialogs.MathViews | Editors.KitbasherEditor (17), Editors.AnimatioReTarget (3), Editors.RiderAnimationEditor (3), Editors.AnimationMeta (2), Editor.VisualSkeletonEditor (2), Editors.Twui (1), Editors.Shared.Core (1) |
| Shared.Ui.BaseDialogs.PackFileTree | Editors.Shared.Core (5), AssetEditor (3), Editors.Audio (3), Editors.BmdEditor (2), Editors.Reports (2), Editors.KitbasherEditor (1) |
| Shared.Ui.BaseDialogs.SelectionListDialog | Editors.AnimatioReTarget (1), Editors.KitbasherEditor (1) |
| Shared.Ui.BaseDialogs.StandardDialog | - |
| Shared.Ui.BaseDialogs.ToolSelector | - |
| Shared.Ui.Common | Editors.AudioEditor (8), Editors.KitbasherEditor (7), AssetEditor (5), Editors.AnimationFragmentEditor (2), Editors.AudioExplorer (2), Editors.CampaignAnimationSetEditor (2), Editors.RiderAnimationEditor (2), Editors.Shared.Core (2), Editors.BmdEditor (1), Editors.CscEditor (1), Editors.KeyframeEditor (1), Editors.AnimationMeta (1), Editor.VisualSkeletonEditor (1) |
| Shared.Ui.Common.Behaviors | Editors.AnimatioReTarget (4), Editors.KitbasherEditor (4), Editors.Shared.Core (3), Editors.AudioEditor (2), Editors.RiderAnimationEditor (2), AssetEditor (1), Editors.AnimationFragmentEditor (1), Editors.AudioExplorer (1), Editor.VisualSkeletonEditor (1), Editors.Twui (1) |
| Shared.Ui.Common.DataTemplates | Editors.TextureImportExport (4), Editors.KitbasherEditor (4), Editors.GltfImportExport (3), AssetEditor (1) |
| Shared.Ui.Common.Timeline | Editors.CscEditor (4), Editors.SuperView (2), Editors.Shared.Core (2) |
| Shared.Ui.Common.ValueConverters | Editors.CampaignAnimationSetEditor (1) |
| WindowHandling | Editors.KitbasherEditor (12), Editors.AnimatioReTarget (2), AssetEditor (1) |
<!-- /generated:layer2-Shared.Ui-consumers -->

</details>

No cycles. `PackFileBrowserViewModel` (362 lines, 9 constructor parameters) is the only large view model.

`LocExtension` finds the localisation service through `Application.Current`. It has to, as XAML creates it, and its
comment limits that route to code that XAML creates.

### Shared.Core

<!-- generated:layer2-Shared.Core -->
```mermaid
flowchart LR
  Shared_Core["Shared.Core"]
  Shared_Core_Commands["Commands"]
  Shared_Core_DependencyInjection["DependencyInjection"]
  Shared_Core_DevConfig["DevConfig"]
  Shared_Core_ErrorHandling["ErrorHandling"]
  Shared_Core_Events["Events"]
  Shared_Core_Games["Games"]
  Shared_Core_Misc["Misc"]
  Shared_Core_PackFiles["PackFiles"]
  Shared_Core_Plugins["Plugins"]
  Shared_Core_Services["Services"]
  Shared_Core_Settings["Settings"]
  Shared_Core_ToolCreation["ToolCreation"]
  Shared_Core -->|2| Shared_Core_DependencyInjection
  Shared_Core -->|2| Shared_Core_DevConfig
  Shared_Core -->|7| Shared_Core_ErrorHandling
  Shared_Core -->|8| Shared_Core_Events
  Shared_Core -->|1| Shared_Core_Misc
  Shared_Core -->|18| Shared_Core_PackFiles
  Shared_Core -->|1| Shared_Core_Plugins
  Shared_Core -->|5| Shared_Core_Services
  Shared_Core -->|1| Shared_Core_Settings
  Shared_Core -->|8| Shared_Core_ToolCreation
  Shared_Core_Commands -->|2| Shared_Core_Events
  Shared_Core_Commands -->|4| Shared_Core_PackFiles
  Shared_Core_Commands -->|10| Shared_Core_ToolCreation
  Shared_Core_DependencyInjection -->|2| Shared_Core_Misc
  Shared_Core_DevConfig -->|1| Shared_Core_ErrorHandling
  Shared_Core_DevConfig -->|1| Shared_Core_Games
  Shared_Core_DevConfig -->|3| Shared_Core_PackFiles
  Shared_Core_DevConfig -->|3| Shared_Core_Settings
  Shared_Core_ErrorHandling -->|1| Shared_Core_DependencyInjection
  Shared_Core_ErrorHandling -->|1| Shared_Core_Games
  Shared_Core_ErrorHandling -->|1| Shared_Core_Settings
  Shared_Core_Events -->|2| Shared_Core_ErrorHandling
  Shared_Core_PackFiles -->|5| Shared_Core_ErrorHandling
  Shared_Core_PackFiles -->|2| Shared_Core_Events
  Shared_Core_PackFiles -->|152| Shared_Core_Games
  Shared_Core_PackFiles -->|5| Shared_Core_Misc
  Shared_Core_PackFiles -->|27| Shared_Core_Services
  Shared_Core_PackFiles -->|4| Shared_Core_Settings
  Shared_Core_Plugins -->|1| Shared_Core_DependencyInjection
  Shared_Core_Plugins -->|2| Shared_Core_Events
  Shared_Core_Plugins -->|1| Shared_Core_Settings
  Shared_Core_Plugins -->|15| Shared_Core_ToolCreation
  Shared_Core_Services -->|12| Shared_Core_ErrorHandling
  Shared_Core_Services -->|2| Shared_Core_Settings
  Shared_Core_Settings -->|9| Shared_Core_Games
  Shared_Core_Settings -->|1| Shared_Core_Misc
  Shared_Core_ToolCreation -->|4| Shared_Core_DependencyInjection
  Shared_Core_ToolCreation -->|1| Shared_Core_ErrorHandling
  Shared_Core_ToolCreation -->|5| Shared_Core_Events
  Shared_Core_ToolCreation -->|6| Shared_Core_PackFiles
  Shared_Core_ToolCreation -->|1| Shared_Core_Services
```

Namespaces of Shared.Core collapsed to 3 segments, shown without the Shared.Core. prefix. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (0 cycle groups, 0 edges).
<!-- /generated:layer2-Shared.Core -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-Shared.Core-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| Shared.Core | AssetEditor.Hosting (1) |
| Commands | Editors.KitbasherEditor (8), AssetEditor (2), Editors.AudioExplorer (2), AssetEditor.Hosting (1), Editors.AnimationFragmentEditor (1), Editors.AudioEditor (1), Editors.BmdEditor (1), Editors.Ipc (1), Editors.Shared.Core (1), Editors.TextureEditor (1), Editors.VfxEditor (1) |
| DependencyInjection | Shared.Ui (3), AssetEditor.Hosting (2), AssetEditor (1), GameWorld.Core (1), Shared.GameFormats (1) |
| DevConfig | Editors.KitbasherEditor (7), Editors.AudioExplorer (3), Editors.GltfImportExport (3), AssetEditor (2), Editors.AnimationFragmentEditor (2), Editors.AnimatioReTarget (2), Editors.AudioEditor (2), Editors.AnimationMeta (2), Editors.SuperView (2), Editors.RiderAnimationEditor (2), Editor.VisualSkeletonEditor (2), Editors.TextureEditor (2), Editors.Twui (2), Editors.BmdEditor (1) |
| ErrorHandling | Shared.Ui (23), Editors.KitbasherEditor (21), GameWorld.Core (15), AssetEditor (3), Editors.AnimationFragmentEditor (3), Editors.Reports (2), Editors.Shared.Core (2), Editors.AnimatioReTarget (1), Editors.CampaignAnimationSetEditor (1), Editors.RiderAnimationEditor (1), Shared.GameFormats (1) |
| Events | Editors.KitbasherEditor (64), Editors.AudioEditor (30), GameWorld.Core (30), AssetEditor (20), Editors.AnimationMeta (9), Editors.AnimationFragmentEditor (8), Editors.Shared.Core (8), Editors.Reports (7), Shared.Ui (6), Editors.Audio (4), Editors.Twui (3), AssetEditor.Hosting (2), Editors.AudioExplorer (2), Editors.AnimatioReTarget (1), Editors.BmdEditor (1), Editors.CscEditor (1), Editors.Ipc (1), Editors.KeyframeEditor (1), Editors.SuperView (1), Editors.RiderAnimationEditor (1), Editors.TextureEditor (1), Editors.VfxEditor (1), Editors.HelloEditor (1) |
| Games | AssetEditor (13), Editors.KitbasherEditor (11), Editors.AnimationFragmentEditor (6), Editors.GltfImportExport (6), Editors.Reports (6), Shared.Ui (6), Editors.Audio (5), GameWorld.Core (5), Editors.AudioEditor (4), Shared.GameFormats (4), Editors.TextureImportExport (3), Editors.AudioExplorer (2), Editors.RiderAnimationEditor (2), AssetEditor.Hosting (1), Editors.AnimatioReTarget (1), Editors.Ipc (1), Editors.AnimationMeta (1), Editors.SuperView (1), Editors.MusicProjectEditor (1), Editors.Shared.Core (1), Editor.VisualSkeletonEditor (1), Editors.TextureEditor (1), Editors.Twui (1) |
| Misc | Editors.KitbasherEditor (17), Shared.GameFormats (14), Editors.Shared.Core (8), Editors.CscEditor (7), Editors.Reports (7), Editors.RiderAnimationEditor (7), GameWorld.Core (7), Shared.Ui (6), Editors.Audio (5), AssetEditor (4), AssetEditor.Hosting (4), Editors.AnimatioReTarget (4), Editors.AnimationMeta (4), Editors.AnimationFragmentEditor (3), Editor.VisualSkeletonEditor (3), Editors.BmdEditor (2), Editors.MusicProjectEditor (2), Editors.TextureEditor (2), Editors.AudioEditor (1), Editors.CampaignAnimationSetEditor (1), Editors.KeyframeEditor (1), Editors.SuperView (1), Editors.VfxEditor (1) |
| PackFiles | Shared.Ui (29), Editors.KitbasherEditor (28), Editors.Shared.Core (25), Editors.Audio (16), Editors.GltfImportExport (16), GameWorld.Core (16), AssetEditor (14), Editors.AnimationFragmentEditor (12), Editors.TextureImportExport (10), Editors.RiderAnimationEditor (9), Shared.GameFormats (9), Editors.Reports (8), Editors.AudioEditor (7), Editors.BmdEditor (5), Editors.CampaignAnimationSetEditor (5), Editors.Ipc (5), Editors.AnimatioReTarget (4), Editors.AnimationMeta (4), Editors.VfxEditor (4), Editors.SuperView (3), Editors.MusicProjectEditor (3), Editors.TextureEditor (3), Editors.Twui (3), AssetEditor.Hosting (2), Editors.CscEditor (2), Editor.VisualSkeletonEditor (2), Editors.KeyframeEditor (1), Editors.MusicDatEditor (1), Editors.HelloEditor (1) |
| Plugins | AssetEditor (9), AssetEditor.Hosting (6), Editors.Audio (2), Editors.Ipc (2), Editors.HelloEditor (2), Editors.AnimationFragmentEditor (1), Editors.AnimatioReTarget (1), Editors.AudioEditor (1), Editors.AudioExplorer (1), Editors.BmdEditor (1), Editors.CampaignAnimationSetEditor (1), Editors.CscEditor (1), Editors.GltfImportExport (1), Editors.TextureImportExport (1), Editors.KeyframeEditor (1), Editors.KitbasherEditor (1), Editors.AnimationMeta (1), Editors.SuperView (1), Editors.MusicDatEditor (1), Editors.MusicProjectEditor (1), Editors.Reports (1), Editors.RiderAnimationEditor (1), Editors.Shared.Core (1), Editor.VisualSkeletonEditor (1), Editors.TextureEditor (1), Editors.Twui (1), Editors.VfxEditor (1) |
| Services | Shared.Ui (26), AssetEditor (16), Editors.KitbasherEditor (15), Editors.Shared.Core (7), Editors.AnimatioReTarget (4), Editors.RiderAnimationEditor (4), AssetEditor.Hosting (3), Editors.Audio (3), Editors.AnimationMeta (3), GameWorld.Core (3), Editors.HelloEditor (3), Editors.BmdEditor (2), Editors.CampaignAnimationSetEditor (2), Editors.GltfImportExport (2), Editors.SuperView (2), Editors.AudioEditor (1), Editors.CscEditor (1), Editors.Ipc (1), Editors.KeyframeEditor (1), Editors.MusicDatEditor (1), Editors.MusicProjectEditor (1), Editor.VisualSkeletonEditor (1), Editors.VfxEditor (1) |
| Settings | AssetEditor (16), Editors.KitbasherEditor (11), Editors.Reports (5), Editors.Audio (4), Editors.AudioEditor (4), Editors.AnimationFragmentEditor (3), GameWorld.Core (3), Shared.Ui (3), Editors.AudioExplorer (2), Editors.GltfImportExport (2), AssetEditor.Hosting (1), Editors.AnimatioReTarget (1), Editors.AnimationMeta (1), Editors.SuperView (1), Editors.MusicProjectEditor (1), Editors.RiderAnimationEditor (1), Editors.Shared.Core (1), Editor.VisualSkeletonEditor (1), Editors.TextureEditor (1), Editors.Twui (1) |
| ToolCreation | AssetEditor (9), GameWorld.Core (7), Editors.KitbasherEditor (5), Shared.Ui (5), AssetEditor.Hosting (4), Editors.AnimationMeta (4), Editors.AnimationFragmentEditor (3), Editors.SuperView (3), Editors.RiderAnimationEditor (3), Editors.Shared.Core (3), Editor.VisualSkeletonEditor (3), Editors.Twui (3), Editors.HelloEditor (3), Editors.AnimatioReTarget (2), Editors.Audio (2), Editors.AudioEditor (2), Editors.AudioExplorer (2), Editors.BmdEditor (2), Editors.CampaignAnimationSetEditor (2), Editors.CscEditor (2), Editors.KeyframeEditor (2), Editors.MusicDatEditor (2), Editors.MusicProjectEditor (2), Editors.TextureEditor (2), Editors.VfxEditor (2), Editors.Ipc (1), Editors.Reports (1) |
<!-- /generated:layer2-Shared.Core-consumers -->

</details>

<a id="f21"></a>**21. The same code twice (Low).**

- `FindAllWithExtention`, `SearchFiles` and `GetDirectoryContent` are written out in both `PackFileContainer` and
  `SystemFolderContainer`, over the same kind of dictionary. They have already drifted apart in how they sort.
- `PackFileServiceUtility.FindAllWithExtention` repeats what `IPackFileService.FindAllWithExtention` does.
- `MultiSelectTreeView` exists in both `Editors/AudioEditor/Presentation/Shared/Controls` and
  `Editors/Kitbashing/KitbasherEditor/Core/SceneExplorer`, about 390 lines each. The two were written separately, so
  this means designing one control, not merging two files.

### Shared.GameFormats

<!-- generated:layer2-Shared.GameFormats -->
```mermaid
flowchart LR
  Shared_GameFormats["Shared.GameFormats"]
  Shared_GameFormats_Animation["Animation"]
  Shared_GameFormats_AnimationMeta["AnimationMeta"]
  Shared_GameFormats_AnimationPack["AnimationPack"]
  Shared_GameFormats_Audio["Audio"]
  Shared_GameFormats_Bmd["Bmd"]
  Shared_GameFormats_Csc["Csc"]
  Shared_GameFormats_Dat["Dat"]
  Shared_GameFormats_Esf["Esf"]
  Shared_GameFormats_MusicDat["MusicDat"]
  Shared_GameFormats_RigidModel["RigidModel"]
  Shared_GameFormats_Twui["Twui"]
  Shared_GameFormats_Vfx["Vfx"]
  Shared_GameFormats_Video["Video"]
  Shared_GameFormats_Vmd["Vmd"]
  Shared_GameFormats_WsModel["WsModel"]
  Shared_GameFormats_Wwise["Wwise"]
  Shared_GameFormats -->|3| Shared_GameFormats_AnimationMeta
  Shared_GameFormats_Animation -->|38| Shared_GameFormats_RigidModel
  Shared_GameFormats_AnimationPack -->|1| Shared_GameFormats
  Shared_GameFormats_Bmd -->|67| Shared_GameFormats_RigidModel
  Shared_GameFormats_Csc -->|69| Shared_GameFormats_Esf
  Shared_GameFormats_Video -->|1| Shared_GameFormats_Audio
  Shared_GameFormats_WsModel -->|25| Shared_GameFormats_RigidModel
  Shared_GameFormats_Wwise -->|1| Shared_GameFormats
  Shared_GameFormats_Wwise -->|16| Shared_GameFormats_Audio
```

Namespaces of Shared.GameFormats collapsed to 3 segments, shown without the Shared.GameFormats. prefix. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (0 cycle groups, 0 edges).
<!-- /generated:layer2-Shared.GameFormats -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-Shared.GameFormats-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| Shared.GameFormats | AssetEditor.Hosting (1) |
| Animation | Editors.GltfImportExport (10), Editors.AnimationFragmentEditor (5), GameWorld.Core (5), Editors.AnimatioReTarget (3), Editors.KitbasherEditor (3), Editors.RiderAnimationEditor (3), Editors.Shared.Core (2), Editors.CampaignAnimationSetEditor (1), Editors.CscEditor (1), Editors.KeyframeEditor (1), Editors.SuperView (1), Editor.VisualSkeletonEditor (1) |
| AnimationMeta | Editors.SuperView (13), Editors.AnimationMeta (6), Editors.AnimationFragmentEditor (3), Editors.Reports (1) |
| AnimationPack | Editors.AnimationFragmentEditor (9), Editors.CampaignAnimationSetEditor (5), Editors.RiderAnimationEditor (3), Editors.SuperView (2), Editors.Shared.Core (2), Editors.KeyframeEditor (1) |
| Audio | Editors.AudioEditor (1) |
| Bmd | Editors.BmdEditor (9), Editors.Reports (1) |
| Csc | Editors.CscEditor (2) |
| Dat | Editors.Audio (2), Editors.Reports (1) |
| Esf | Editors.CscEditor (6) |
| MusicDat | Editors.MusicProjectEditor (5), Editors.MusicDatEditor (3) |
| RigidModel | GameWorld.Core (29), Editors.KitbasherEditor (22), Editors.GltfImportExport (15), Editors.TextureImportExport (6), Editors.BmdEditor (4), Editors.Reports (2) |
| Twui | Editors.Twui (4) |
| Vfx | GameWorld.Core (3), Editors.VfxEditor (1) |
| Video | Editors.Audio (1) |
| Vmd | GameWorld.Core (2), Editors.Shared.Core (1) |
| WsModel | GameWorld.Core (17), Editors.Reports (1) |
| Wwise | Editors.Audio (46), Editors.MusicProjectEditor (14), Editors.AudioExplorer (3), Editors.AudioEditor (1) |
<!-- /generated:layer2-Shared.GameFormats-consumers -->

</details>

No cycles and no dependency on Shared.Ui. It uses MonoGame's vector types. The long files (`BmdParser` with 1,496
lines, `BmdWriter` with 1,226 and `MusicDatDecompiler` with 1,024) follow long formats.

### Editors.Shared.Core

<!-- generated:layer2-Editors.Shared.Core -->
```mermaid
flowchart LR
  _global_["(global)"]
  Editors_Shared_Core["Editors.Shared.Core"]
  Editors_Shared_Core_Common["Common"]
  Editors_Shared_Core_Common_AnimationPlayer["Common.AnimationPlayer"]
  Editors_Shared_Core_Common_BaseControl["Common.BaseControl"]
  Editors_Shared_Core_Common_ReferenceModel["Common.ReferenceModel"]
  Editors_Shared_Core_Common_RenderSettingsDialog["Common.RenderSettingsDialog"]
  Editors_Shared_Core_Editors_BoneMapping["Editors.BoneMapping"]
  Editors_Shared_Core_Editors_TextEditor["Editors.TextEditor"]
  Editors_Shared_Core_Editors_VariantMeshDefinition["Editors.VariantMeshDefinition"]
  Editors_Shared_Core_ImportExport["ImportExport"]
  Editors_Shared_Core_ImportExport_Exporting["ImportExport.Exporting"]
  Editors_Shared_Core_ImportExport_Importing["ImportExport.Importing"]
  _global_ -->|1| Editors_Shared_Core
  Editors_Shared_Core -->|1| Editors_Shared_Core_Common
  Editors_Shared_Core -->|1| Editors_Shared_Core_Common_AnimationPlayer
  Editors_Shared_Core -->|4| Editors_Shared_Core_Common_BaseControl
  Editors_Shared_Core -->|2| Editors_Shared_Core_Editors_BoneMapping
  Editors_Shared_Core -->|11| Editors_Shared_Core_Editors_TextEditor
  Editors_Shared_Core -->|3| Editors_Shared_Core_Editors_VariantMeshDefinition
  Editors_Shared_Core -->|2| Editors_Shared_Core_ImportExport
  Editors_Shared_Core -->|6| Editors_Shared_Core_ImportExport_Exporting
  Editors_Shared_Core -->|6| Editors_Shared_Core_ImportExport_Importing
  Editors_Shared_Core_Common_AnimationPlayer -->|14| Editors_Shared_Core_Common
  Editors_Shared_Core_Common_BaseControl -->|11| Editors_Shared_Core_Common
  Editors_Shared_Core_Common_BaseControl -->|10| Editors_Shared_Core_Common_AnimationPlayer
  Editors_Shared_Core_Common_BaseControl -->|5| Editors_Shared_Core_Common_ReferenceModel
  Editors_Shared_Core_Common_ReferenceModel -->|10| Editors_Shared_Core_Common
  Editors_Shared_Core_Editors_VariantMeshDefinition -->|7| Editors_Shared_Core_Editors_TextEditor
  Editors_Shared_Core_ImportExport_Exporting -->|12| Editors_Shared_Core_ImportExport
  Editors_Shared_Core_ImportExport_Importing -->|16| Editors_Shared_Core_ImportExport
  Editors_Shared_Core_ImportExport_Importing -->|1| Editors_Shared_Core_ImportExport_Exporting
```

Namespaces of Editors.Shared.Core collapsed to 5 segments, shown without the Editors.Shared.Core. prefix. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (0 cycle groups, 0 edges).
<!-- /generated:layer2-Editors.Shared.Core -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-Editors.Shared.Core-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| (global) | - |
| Editors.Shared.Core | - |
| Common | Editors.AnimatioReTarget (5), Editors.SuperView (5), Editors.RiderAnimationEditor (5), Editors.KeyframeEditor (1), Editor.VisualSkeletonEditor (1) |
| Common.AnimationPlayer | Editors.AnimatioReTarget (1), Editors.KeyframeEditor (1), Editors.RiderAnimationEditor (1) |
| Common.BaseControl | Editors.AnimatioReTarget (3), Editors.SuperView (3), Editors.RiderAnimationEditor (3), Editors.KeyframeEditor (2), Editor.VisualSkeletonEditor (2), Editors.HelloEditor (2) |
| Common.ReferenceModel | Editor.VisualSkeletonEditor (3), Editors.RiderAnimationEditor (2), Editors.KeyframeEditor (1), Editors.SuperView (1) |
| Common.RenderSettingsDialog | Editors.KitbasherEditor (1), Editors.VfxEditor (1) |
| Editors.BoneMapping | Editors.KitbasherEditor (7), Editors.AnimatioReTarget (5) |
| Editors.TextEditor | Editors.AnimationFragmentEditor (9) |
| Editors.VariantMeshDefinition | - |
| ImportExport | Editors.GltfImportExport (11), Editors.TextureImportExport (8), Editors.KitbasherEditor (1) |
| ImportExport.Exporting | - |
| ImportExport.Importing | - |
<!-- /generated:layer2-Editors.Shared.Core-consumers -->

</details>

No cycles. Two plugins reference this project for little: VfxEditor for `RenderSettingsWindow`, and KitbasherEditor
for six types.

### AssetEditor.Hosting

<!-- generated:layer2-AssetEditor.Hosting -->
```mermaid
flowchart LR
  AssetEditor_Hosting["AssetEditor.Hosting"]
  AssetEditor_Hosting_Plugins["Plugins"]
  AssetEditor_Hosting -->|6| AssetEditor_Hosting_Plugins
```

Namespaces of AssetEditor.Hosting collapsed to 3 segments, shown without the AssetEditor.Hosting. prefix. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (0 cycle groups, 0 edges).
<!-- /generated:layer2-AssetEditor.Hosting -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-AssetEditor.Hosting-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| AssetEditor.Hosting | AssetEditor (2) |
| Plugins | AssetEditor (6) |
<!-- /generated:layer2-AssetEditor.Hosting-consumers -->

</details>

A small project that builds the services and owns the editors. Its `EditorManager` is involved in findings 1 to 3.

<a id="f18"></a>**18. An inverted name (Low).** `ShouldBlockCloseCommand` (`EditorManager.cs:383`) returns true when
nothing is unsaved, and `MainViewModel.Closing` then closes without asking. The behaviour is right, but the name
invites someone to "fix" it. Its `editor` parameter isn't used.

### AssetEditor

<!-- generated:layer2-AssetEditor -->
```mermaid
flowchart LR
  AssetEditor["AssetEditor"]
  AssetEditor_Services["Services"]
  AssetEditor_Themes["Themes"]
  AssetEditor_Themes_Attached["Themes.Attached"]
  AssetEditor_UiCommands["UiCommands"]
  AssetEditor_ViewModels["ViewModels"]
  AssetEditor_Views["Views"]
  AssetEditor_Views_About["Views.About"]
  AssetEditor_Views_Settings["Views.Settings"]
  AssetEditor_Views_Updater["Views.Updater"]
  AssetEditor_WindowsTitleMenu["WindowsTitleMenu"]
  AssetEditor -->|8| AssetEditor_Services
  AssetEditor -->|1| AssetEditor_Themes
  AssetEditor -->|15| AssetEditor_UiCommands
  AssetEditor -->|6| AssetEditor_ViewModels
  AssetEditor -->|3| AssetEditor_Views
  AssetEditor -->|1| AssetEditor_Views_About
  AssetEditor -->|1| AssetEditor_Views_Settings
  AssetEditor -->|1| AssetEditor_Views_Updater
  AssetEditor_Services -->|1| AssetEditor
  AssetEditor_Themes -->|10| AssetEditor_Themes_Attached
  AssetEditor_Themes -->|3| AssetEditor_WindowsTitleMenu
  AssetEditor_UiCommands -->|3| AssetEditor_ViewModels
  AssetEditor_UiCommands -->|1| AssetEditor_Views_About
  AssetEditor_UiCommands -->|1| AssetEditor_Views_Settings
  AssetEditor_UiCommands -->|1| AssetEditor_Views_Updater
  AssetEditor_ViewModels -->|6| AssetEditor_Services
  AssetEditor_ViewModels -->|31| AssetEditor_UiCommands
  AssetEditor_Views -->|8| AssetEditor
  AssetEditor_Views -->|4| AssetEditor_ViewModels
  AssetEditor_Views -->|9| AssetEditor_WindowsTitleMenu
  AssetEditor_Views_Updater -->|2| AssetEditor_ViewModels
  linkStyle 0 stroke:#d62728,stroke-width:2px
  linkStyle 2 stroke:#d62728,stroke-width:2px
  linkStyle 3 stroke:#d62728,stroke-width:2px
  linkStyle 4 stroke:#d62728,stroke-width:2px
  linkStyle 7 stroke:#d62728,stroke-width:2px
  linkStyle 8 stroke:#d62728,stroke-width:2px
  linkStyle 11 stroke:#d62728,stroke-width:2px
  linkStyle 14 stroke:#d62728,stroke-width:2px
  linkStyle 15 stroke:#d62728,stroke-width:2px
  linkStyle 16 stroke:#d62728,stroke-width:2px
  linkStyle 17 stroke:#d62728,stroke-width:2px
  linkStyle 18 stroke:#d62728,stroke-width:2px
  linkStyle 20 stroke:#d62728,stroke-width:2px
```

Namespaces of AssetEditor collapsed to 3 segments, shown without the AssetEditor. prefix. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (1 cycle group, 13 edges).
<!-- /generated:layer2-AssetEditor -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-AssetEditor-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| AssetEditor | - |
| Services | - |
| Themes | - |
| Themes.Attached | - |
| UiCommands | - |
| ViewModels | - |
| Views | - |
| Views.About | - |
| Views.Settings | - |
| Views.Updater | - |
| WindowsTitleMenu | - |
<!-- /generated:layer2-AssetEditor-consumers -->

</details>

The cycle is the ordinary one of a WPF application: the composition root knows everything, and `MainWindow` uses
`App`. It isn't worth breaking.

### Editors.KitbasherEditor

<!-- generated:layer2-Editors.KitbasherEditor -->
```mermaid
flowchart LR
  _global_["(global)"]
  Editors_KitbasherEditor["Editors.KitbasherEditor"]
  Editors_KitbasherEditor_ChildEditors_MeshFitter["Editors.KitbasherEditor.ChildEditors.MeshFitter"]
  Editors_KitbasherEditor_ChildEditors_PhotoStudio["Editors.KitbasherEditor.ChildEditors.PhotoStudio"]
  Editors_KitbasherEditor_ChildEditors_PinTool["Editors.KitbasherEditor.ChildEditors.PinTool"]
  Editors_KitbasherEditor_ChildEditors_ReRiggingTool["Editors.KitbasherEditor.ChildEditors.ReRiggingTool"]
  Editors_KitbasherEditor_ChildEditors_SaveDialog["Editors.KitbasherEditor.ChildEditors.SaveDialog"]
  Editors_KitbasherEditor_ChildEditors_VertexDebugger["Editors.KitbasherEditor.ChildEditors.VertexDebugger"]
  Editors_KitbasherEditor_Commands["Editors.KitbasherEditor.Commands"]
  Editors_KitbasherEditor_Core["Editors.KitbasherEditor.Core"]
  Editors_KitbasherEditor_Core_MenuBarViews["Editors.KitbasherEditor.Core.MenuBarViews"]
  Editors_KitbasherEditor_Core_MenuSystem["Editors.KitbasherEditor.Core.MenuSystem"]
  Editors_KitbasherEditor_Core_SceneExplorer["Editors.KitbasherEditor.Core.SceneExplorer"]
  Editors_KitbasherEditor_DevConfig["Editors.KitbasherEditor.DevConfig"]
  Editors_KitbasherEditor_EventHandlers["Editors.KitbasherEditor.EventHandlers"]
  Editors_KitbasherEditor_Events["Editors.KitbasherEditor.Events"]
  Editors_KitbasherEditor_Services["Editors.KitbasherEditor.Services"]
  Editors_KitbasherEditor_Services_SceneSaving["Editors.KitbasherEditor.Services.SceneSaving"]
  Editors_KitbasherEditor_UiCommands["Editors.KitbasherEditor.UiCommands"]
  Editors_KitbasherEditor_ValueConverters["Editors.KitbasherEditor.ValueConverters"]
  Editors_KitbasherEditor_ViewModels["Editors.KitbasherEditor.ViewModels"]
  Editors_KitbasherEditor_ViewModels_PinTool["Editors.KitbasherEditor.ViewModels.PinTool"]
  Editors_KitbasherEditor_ViewModels_SaveDialog["Editors.KitbasherEditor.ViewModels.SaveDialog"]
  Editors_KitbasherEditor_ViewModels_SceneExplorer["Editors.KitbasherEditor.ViewModels.SceneExplorer"]
  Editors_KitbasherEditor_ViewModels_SceneNodeEditor["Editors.KitbasherEditor.ViewModels.SceneNodeEditor"]
  KitbasherEditor_ValueConverters["KitbasherEditor.ValueConverters"]
  KitbasherEditor_ViewModels_BmiEditor["KitbasherEditor.ViewModels.BmiEditor"]
  KitbasherEditor_ViewModels_MenuBarViews["KitbasherEditor.ViewModels.MenuBarViews"]
  KitbasherEditor_ViewModels_MenuBarViews_Helpers["KitbasherEditor.ViewModels.MenuBarViews.Helpers"]
  KitbasherEditor_ViewModels_SaveDialog["KitbasherEditor.ViewModels.SaveDialog"]
  KitbasherEditor_ViewModels_SceneExplorerNodeViews["KitbasherEditor.ViewModels.SceneExplorerNodeViews"]
  KitbasherEditor_Views["KitbasherEditor.Views"]
  KitbasherEditor_Views_EditorViews["KitbasherEditor.Views.EditorViews"]
  KitbasherEditor_Views_EditorViews_Rmv2["KitbasherEditor.Views.EditorViews.Rmv2"]
  _global_ -->|1| Editors_KitbasherEditor
  Editors_KitbasherEditor -->|3| Editors_KitbasherEditor_ChildEditors_MeshFitter
  Editors_KitbasherEditor -->|2| Editors_KitbasherEditor_ChildEditors_PhotoStudio
  Editors_KitbasherEditor -->|3| Editors_KitbasherEditor_ChildEditors_PinTool
  Editors_KitbasherEditor -->|2| Editors_KitbasherEditor_ChildEditors_ReRiggingTool
  Editors_KitbasherEditor -->|2| Editors_KitbasherEditor_ChildEditors_VertexDebugger
  Editors_KitbasherEditor -->|14| Editors_KitbasherEditor_Commands
  Editors_KitbasherEditor -->|1| Editors_KitbasherEditor_Core
  Editors_KitbasherEditor -->|2| Editors_KitbasherEditor_Core_MenuBarViews
  Editors_KitbasherEditor -->|1| Editors_KitbasherEditor_EventHandlers
  Editors_KitbasherEditor -->|5| Editors_KitbasherEditor_Services
  Editors_KitbasherEditor -->|29| Editors_KitbasherEditor_Services_SceneSaving
  Editors_KitbasherEditor -->|2| Editors_KitbasherEditor_UiCommands
  Editors_KitbasherEditor -->|5| Editors_KitbasherEditor_ViewModels
  Editors_KitbasherEditor -->|1| Editors_KitbasherEditor_ViewModels_PinTool
  Editors_KitbasherEditor -->|1| Editors_KitbasherEditor_ViewModels_SaveDialog
  Editors_KitbasherEditor -->|9| Editors_KitbasherEditor_ViewModels_SceneExplorer
  Editors_KitbasherEditor -->|1| Editors_KitbasherEditor_ViewModels_SceneNodeEditor
  Editors_KitbasherEditor -->|3| KitbasherEditor_ViewModels_MenuBarViews
  Editors_KitbasherEditor -->|1| KitbasherEditor_ViewModels_SaveDialog
  Editors_KitbasherEditor -->|1| KitbasherEditor_ViewModels_SceneExplorerNodeViews
  Editors_KitbasherEditor -->|2| KitbasherEditor_Views
  Editors_KitbasherEditor_ChildEditors_MeshFitter -->|2| Editors_KitbasherEditor_ChildEditors_ReRiggingTool
  Editors_KitbasherEditor_ChildEditors_MeshFitter -->|1| Editors_KitbasherEditor_Commands
  Editors_KitbasherEditor_ChildEditors_MeshFitter -->|1| Editors_KitbasherEditor_Core_MenuBarViews
  Editors_KitbasherEditor_ChildEditors_MeshFitter -->|3| Editors_KitbasherEditor_Core_MenuSystem
  Editors_KitbasherEditor_ChildEditors_PhotoStudio -->|1| Editors_KitbasherEditor_Core_MenuBarViews
  Editors_KitbasherEditor_ChildEditors_PhotoStudio -->|3| Editors_KitbasherEditor_Core_MenuSystem
  Editors_KitbasherEditor_ChildEditors_PinTool -->|1| Editors_KitbasherEditor_Core_MenuBarViews
  Editors_KitbasherEditor_ChildEditors_PinTool -->|3| Editors_KitbasherEditor_Core_MenuSystem
  Editors_KitbasherEditor_ChildEditors_PinTool -->|3| Editors_KitbasherEditor_ViewModels_PinTool
  Editors_KitbasherEditor_ChildEditors_ReRiggingTool -->|3| Editors_KitbasherEditor_ChildEditors_MeshFitter
  Editors_KitbasherEditor_ChildEditors_ReRiggingTool -->|2| Editors_KitbasherEditor_Core
  Editors_KitbasherEditor_ChildEditors_ReRiggingTool -->|1| Editors_KitbasherEditor_Core_MenuBarViews
  Editors_KitbasherEditor_ChildEditors_ReRiggingTool -->|3| Editors_KitbasherEditor_Core_MenuSystem
  Editors_KitbasherEditor_ChildEditors_SaveDialog -->|2| Editors_KitbasherEditor_Core_MenuBarViews
  Editors_KitbasherEditor_ChildEditors_SaveDialog -->|6| Editors_KitbasherEditor_Core_MenuSystem
  Editors_KitbasherEditor_ChildEditors_SaveDialog -->|10| Editors_KitbasherEditor_Services_SceneSaving
  Editors_KitbasherEditor_ChildEditors_SaveDialog -->|4| Editors_KitbasherEditor_ViewModels_SaveDialog
  Editors_KitbasherEditor_ChildEditors_VertexDebugger -->|1| Editors_KitbasherEditor_Core_MenuBarViews
  Editors_KitbasherEditor_ChildEditors_VertexDebugger -->|3| Editors_KitbasherEditor_Core_MenuSystem
  Editors_KitbasherEditor_Commands -->|2| Editors_KitbasherEditor_Services
  Editors_KitbasherEditor_Commands -->|1| Editors_KitbasherEditor_Services_SceneSaving
  Editors_KitbasherEditor_Core -->|1| Editors_KitbasherEditor_Events
  Editors_KitbasherEditor_Core_MenuBarViews -->|8| Editors_KitbasherEditor_Core_MenuSystem
  Editors_KitbasherEditor_Core_SceneExplorer -->|6| KitbasherEditor_Views
  Editors_KitbasherEditor_DevConfig -->|2| Editors_KitbasherEditor
  Editors_KitbasherEditor_DevConfig -->|5| Editors_KitbasherEditor_UiCommands
  Editors_KitbasherEditor_EventHandlers -->|2| Editors_KitbasherEditor_Events
  Editors_KitbasherEditor_Services -->|12| Editors_KitbasherEditor_Commands
  Editors_KitbasherEditor_Services -->|2| Editors_KitbasherEditor_Core
  Editors_KitbasherEditor_Services -->|19| Editors_KitbasherEditor_Services_SceneSaving
  Editors_KitbasherEditor_Services_SceneSaving -->|2| Editors_KitbasherEditor_Services
  Editors_KitbasherEditor_UiCommands -->|9| Editors_KitbasherEditor_Commands
  Editors_KitbasherEditor_UiCommands -->|32| Editors_KitbasherEditor_Core_MenuBarViews
  Editors_KitbasherEditor_UiCommands -->|117| Editors_KitbasherEditor_Core_MenuSystem
  Editors_KitbasherEditor_UiCommands -->|34| Editors_KitbasherEditor_Services
  Editors_KitbasherEditor_UiCommands -->|4| Editors_KitbasherEditor_Services_SceneSaving
  Editors_KitbasherEditor_UiCommands -->|8| KitbasherEditor_ViewModels_MenuBarViews
  Editors_KitbasherEditor_ValueConverters -->|1| KitbasherEditor_Views
  Editors_KitbasherEditor_ViewModels -->|1| Editors_KitbasherEditor
  Editors_KitbasherEditor_ViewModels -->|2| Editors_KitbasherEditor_Core
  Editors_KitbasherEditor_ViewModels -->|2| Editors_KitbasherEditor_EventHandlers
  Editors_KitbasherEditor_ViewModels -->|2| Editors_KitbasherEditor_Events
  Editors_KitbasherEditor_ViewModels -->|2| Editors_KitbasherEditor_Services
  Editors_KitbasherEditor_ViewModels -->|2| Editors_KitbasherEditor_UiCommands
  Editors_KitbasherEditor_ViewModels -->|2| Editors_KitbasherEditor_ViewModels_SceneExplorer
  Editors_KitbasherEditor_ViewModels -->|2| Editors_KitbasherEditor_ViewModels_SceneNodeEditor
  Editors_KitbasherEditor_ViewModels -->|2| KitbasherEditor_ViewModels_MenuBarViews
  Editors_KitbasherEditor_ViewModels_PinTool -->|2| Editors_KitbasherEditor_ChildEditors_PinTool
  Editors_KitbasherEditor_ViewModels_SaveDialog -->|1| Editors_KitbasherEditor_Services_SceneSaving
  Editors_KitbasherEditor_ViewModels_SaveDialog -->|2| KitbasherEditor_ViewModels_SaveDialog
  Editors_KitbasherEditor_ViewModels_SceneExplorer -->|1| Editors_KitbasherEditor_Commands
  Editors_KitbasherEditor_ViewModels_SceneExplorer -->|4| Editors_KitbasherEditor_Core
  Editors_KitbasherEditor_ViewModels_SceneExplorer -->|1| Editors_KitbasherEditor_UiCommands
  Editors_KitbasherEditor_ViewModels_SceneExplorer -->|28| Editors_KitbasherEditor_ViewModels_SceneNodeEditor
  Editors_KitbasherEditor_ViewModels_SceneExplorer -->|2| KitbasherEditor_ViewModels_SceneExplorerNodeViews
  Editors_KitbasherEditor_ViewModels_SceneExplorer -->|3| KitbasherEditor_Views_EditorViews
  Editors_KitbasherEditor_ViewModels_SceneExplorer -->|1| KitbasherEditor_Views_EditorViews_Rmv2
  Editors_KitbasherEditor_ViewModels_SceneNodeEditor -->|2| Editors_KitbasherEditor_Events
  Editors_KitbasherEditor_ViewModels_SceneNodeEditor -->|7| Editors_KitbasherEditor_ViewModels_SceneExplorer
  KitbasherEditor_ValueConverters -->|2| KitbasherEditor_Views
  KitbasherEditor_ViewModels_BmiEditor -->|1| Editors_KitbasherEditor_Commands
  KitbasherEditor_ViewModels_MenuBarViews -->|2| Editors_KitbasherEditor_ChildEditors_MeshFitter
  KitbasherEditor_ViewModels_MenuBarViews -->|2| Editors_KitbasherEditor_ChildEditors_PhotoStudio
  KitbasherEditor_ViewModels_MenuBarViews -->|2| Editors_KitbasherEditor_ChildEditors_PinTool
  KitbasherEditor_ViewModels_MenuBarViews -->|2| Editors_KitbasherEditor_ChildEditors_ReRiggingTool
  KitbasherEditor_ViewModels_MenuBarViews -->|5| Editors_KitbasherEditor_ChildEditors_SaveDialog
  KitbasherEditor_ViewModels_MenuBarViews -->|2| Editors_KitbasherEditor_ChildEditors_VertexDebugger
  KitbasherEditor_ViewModels_MenuBarViews -->|3| Editors_KitbasherEditor_Core_MenuBarViews
  KitbasherEditor_ViewModels_MenuBarViews -->|55| Editors_KitbasherEditor_Core_MenuSystem
  KitbasherEditor_ViewModels_MenuBarViews -->|76| Editors_KitbasherEditor_UiCommands
  KitbasherEditor_ViewModels_MenuBarViews -->|3| KitbasherEditor_ViewModels_MenuBarViews_Helpers
  KitbasherEditor_ViewModels_MenuBarViews_Helpers -->|5| Editors_KitbasherEditor_Core_MenuBarViews
  KitbasherEditor_ViewModels_MenuBarViews_Helpers -->|22| Editors_KitbasherEditor_Core_MenuSystem
  KitbasherEditor_ViewModels_SaveDialog -->|2| Editors_KitbasherEditor_Services
  KitbasherEditor_ViewModels_SaveDialog -->|16| Editors_KitbasherEditor_Services_SceneSaving
  KitbasherEditor_ViewModels_SceneExplorerNodeViews -->|3| Editors_KitbasherEditor_Commands
  KitbasherEditor_ViewModels_SceneExplorerNodeViews -->|2| Editors_KitbasherEditor_Events
  KitbasherEditor_Views -->|2| Editors_KitbasherEditor_Core_MenuBarViews
  KitbasherEditor_Views -->|4| Editors_KitbasherEditor_Core_MenuSystem
  KitbasherEditor_Views -->|1| Editors_KitbasherEditor_Core_SceneExplorer
  KitbasherEditor_Views -->|1| Editors_KitbasherEditor_Events
  KitbasherEditor_Views -->|1| Editors_KitbasherEditor_ValueConverters
  KitbasherEditor_Views -->|2| KitbasherEditor_ValueConverters
  KitbasherEditor_Views -->|1| KitbasherEditor_ViewModels_MenuBarViews
  KitbasherEditor_Views -->|1| KitbasherEditor_Views_EditorViews
  KitbasherEditor_Views_EditorViews_Rmv2 -->|1| Editors_KitbasherEditor_ViewModels_SceneExplorer
  linkStyle 13 stroke:#d62728,stroke-width:2px
  linkStyle 22 stroke:#d62728,stroke-width:2px
  linkStyle 30 stroke:#d62728,stroke-width:2px
  linkStyle 31 stroke:#d62728,stroke-width:2px
  linkStyle 41 stroke:#d62728,stroke-width:2px
  linkStyle 42 stroke:#d62728,stroke-width:2px
  linkStyle 45 stroke:#d62728,stroke-width:2px
  linkStyle 49 stroke:#d62728,stroke-width:2px
  linkStyle 51 stroke:#d62728,stroke-width:2px
  linkStyle 52 stroke:#d62728,stroke-width:2px
  linkStyle 58 stroke:#d62728,stroke-width:2px
  linkStyle 59 stroke:#d62728,stroke-width:2px
  linkStyle 60 stroke:#d62728,stroke-width:2px
  linkStyle 69 stroke:#d62728,stroke-width:2px
  linkStyle 75 stroke:#d62728,stroke-width:2px
  linkStyle 78 stroke:#d62728,stroke-width:2px
  linkStyle 80 stroke:#d62728,stroke-width:2px
  linkStyle 81 stroke:#d62728,stroke-width:2px
  linkStyle 91 stroke:#d62728,stroke-width:2px
  linkStyle 101 stroke:#d62728,stroke-width:2px
  linkStyle 103 stroke:#d62728,stroke-width:2px
  linkStyle 104 stroke:#d62728,stroke-width:2px
  linkStyle 107 stroke:#d62728,stroke-width:2px
```

Namespaces of Editors.KitbasherEditor collapsed to 4 segments. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (7 cycle groups, 23 edges).
<!-- /generated:layer2-Editors.KitbasherEditor -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-Editors.KitbasherEditor-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| (global) | - |
| Editors.KitbasherEditor | - |
| Editors.KitbasherEditor.ChildEditors.MeshFitter | - |
| Editors.KitbasherEditor.ChildEditors.PhotoStudio | - |
| Editors.KitbasherEditor.ChildEditors.PinTool | - |
| Editors.KitbasherEditor.ChildEditors.ReRiggingTool | - |
| Editors.KitbasherEditor.ChildEditors.SaveDialog | - |
| Editors.KitbasherEditor.ChildEditors.VertexDebugger | - |
| Editors.KitbasherEditor.Commands | - |
| Editors.KitbasherEditor.Core | - |
| Editors.KitbasherEditor.Core.MenuBarViews | - |
| Editors.KitbasherEditor.Core.MenuSystem | - |
| Editors.KitbasherEditor.Core.SceneExplorer | - |
| Editors.KitbasherEditor.DevConfig | - |
| Editors.KitbasherEditor.EventHandlers | - |
| Editors.KitbasherEditor.Events | - |
| Editors.KitbasherEditor.Services | - |
| Editors.KitbasherEditor.Services.SceneSaving | - |
| Editors.KitbasherEditor.UiCommands | - |
| Editors.KitbasherEditor.ValueConverters | - |
| Editors.KitbasherEditor.ViewModels | - |
| Editors.KitbasherEditor.ViewModels.PinTool | - |
| Editors.KitbasherEditor.ViewModels.SaveDialog | - |
| Editors.KitbasherEditor.ViewModels.SceneExplorer | - |
| Editors.KitbasherEditor.ViewModels.SceneNodeEditor | - |
| KitbasherEditor.ValueConverters | - |
| KitbasherEditor.ViewModels.BmiEditor | - |
| KitbasherEditor.ViewModels.MenuBarViews | - |
| KitbasherEditor.ViewModels.MenuBarViews.Helpers | - |
| KitbasherEditor.ViewModels.SaveDialog | - |
| KitbasherEditor.ViewModels.SceneExplorerNodeViews | - |
| KitbasherEditor.Views | - |
| KitbasherEditor.Views.EditorViews | - |
| KitbasherEditor.Views.EditorViews.Rmv2 | - |
<!-- /generated:layer2-Editors.KitbasherEditor-consumers -->

</details>

<a id="f23"></a>**23. Namespaces that don't match folders (Low).** The project has seven cycles, the most of any, and many
are only names. Files in `Core` use `KitbasherEditor.Views`, `KitbasherEditor.ViewModels.*` and
`Editors.KitbasherEditor.ViewModels.SceneExplorer`, and `ReRiggingWindow.xaml.cs` is in the MeshFitter namespace.
Aligning the names with the folders shows which cycles are real. At least one is: `FaceEditor` and `ObjectEditor` in
Services create commands, and commands use `ModelCombiner` and `MeshSplitterService` from Services.

### Editors.Audio

<!-- generated:layer2-Editors.Audio -->
```mermaid
flowchart LR
  _global_["(global)"]
  Editors_Audio["Editors.Audio"]
  Editors_Audio_ContextMenu["ContextMenu"]
  Editors_Audio_Reports["Reports"]
  Editors_Audio_Shared_AudioProject["Shared.AudioProject"]
  Editors_Audio_Shared_Dat["Shared.Dat"]
  Editors_Audio_Shared_Events["Shared.Events"]
  Editors_Audio_Shared_Explorer["Shared.Explorer"]
  Editors_Audio_Shared_GameInformation["Shared.GameInformation"]
  Editors_Audio_Shared_Storage["Shared.Storage"]
  Editors_Audio_Shared_UI["Shared.UI"]
  Editors_Audio_Shared_Utilities["Shared.Utilities"]
  Editors_Audio_Shared_Wwise["Shared.Wwise"]
  Editors_Audio_WaveformVisualiser_Events["WaveformVisualiser.Events"]
  Editors_Audio_WaveformVisualiser_Presentation["WaveformVisualiser.Presentation"]
  _global_ -->|1| Editors_Audio
  Editors_Audio -->|4| Editors_Audio_ContextMenu
  Editors_Audio -->|6| Editors_Audio_Reports
  Editors_Audio -->|14| Editors_Audio_Shared_AudioProject
  Editors_Audio -->|2| Editors_Audio_Shared_Dat
  Editors_Audio -->|7| Editors_Audio_Shared_Storage
  Editors_Audio -->|2| Editors_Audio_Shared_Utilities
  Editors_Audio -->|6| Editors_Audio_Shared_Wwise
  Editors_Audio -->|5| Editors_Audio_WaveformVisualiser_Presentation
  Editors_Audio_ContextMenu -->|1| Editors_Audio_Shared_GameInformation
  Editors_Audio_ContextMenu -->|2| Editors_Audio_Shared_Storage
  Editors_Audio_ContextMenu -->|4| Editors_Audio_Shared_Utilities
  Editors_Audio_Reports -->|2| Editors_Audio_Shared_GameInformation
  Editors_Audio_Reports -->|4| Editors_Audio_Shared_Storage
  Editors_Audio_Shared_AudioProject -->|2| Editors_Audio_Shared_Dat
  Editors_Audio_Shared_AudioProject -->|43| Editors_Audio_Shared_GameInformation
  Editors_Audio_Shared_AudioProject -->|6| Editors_Audio_Shared_Storage
  Editors_Audio_Shared_AudioProject -->|37| Editors_Audio_Shared_Wwise
  Editors_Audio_Shared_Dat -->|5| Editors_Audio_Shared_AudioProject
  Editors_Audio_Shared_Events -->|1| Editors_Audio_Shared_AudioProject
  Editors_Audio_Shared_Storage -->|2| Editors_Audio_Shared_GameInformation
  Editors_Audio_Shared_UI -->|6| Editors_Audio_Shared_GameInformation
  Editors_Audio_Shared_UI -->|12| Editors_Audio_Shared_Wwise
  Editors_Audio_Shared_Utilities -->|1| Editors_Audio_Shared_GameInformation
  Editors_Audio_Shared_Utilities -->|2| Editors_Audio_Shared_Storage
  Editors_Audio_Shared_Utilities -->|1| Editors_Audio_Shared_Wwise
  Editors_Audio_Shared_Wwise -->|60| Editors_Audio_Shared_AudioProject
  Editors_Audio_Shared_Wwise -->|10| Editors_Audio_Shared_GameInformation
  Editors_Audio_Shared_Wwise -->|28| Editors_Audio_Shared_Storage
  Editors_Audio_WaveformVisualiser_Presentation -->|4| Editors_Audio_Shared_Events
  Editors_Audio_WaveformVisualiser_Presentation -->|2| Editors_Audio_Shared_Wwise
  Editors_Audio_WaveformVisualiser_Presentation -->|6| Editors_Audio_WaveformVisualiser_Events
  linkStyle 14 stroke:#d62728,stroke-width:2px
  linkStyle 17 stroke:#d62728,stroke-width:2px
  linkStyle 18 stroke:#d62728,stroke-width:2px
  linkStyle 26 stroke:#d62728,stroke-width:2px
```

Namespaces of Editors.Audio collapsed to 4 segments, shown without the Editors.Audio. prefix. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (1 cycle group, 4 edges).
<!-- /generated:layer2-Editors.Audio -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-Editors.Audio-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| (global) | - |
| Editors.Audio | - |
| ContextMenu | - |
| Reports | - |
| Shared.AudioProject | Editors.AudioEditor (19), Editors.MusicProjectEditor (12) |
| Shared.Dat | Editors.MusicProjectEditor (1) |
| Shared.Events | Editors.AudioEditor (4) |
| Shared.Explorer | Editors.AudioExplorer (2), Editors.MusicDatEditor (1) |
| Shared.GameInformation | Editors.AudioEditor (14), Editors.MusicProjectEditor (5), Editors.AudioExplorer (1) |
| Shared.Storage | Editors.AudioEditor (15), Editors.MusicProjectEditor (6), Editors.AudioExplorer (2) |
| Shared.UI | Editors.AudioEditor (3), Editors.AudioExplorer (1) |
| Shared.Utilities | - |
| Shared.Wwise | Editors.MusicProjectEditor (6), Editors.AudioEditor (3), Editors.AudioExplorer (2) |
| WaveformVisualiser.Events | Editors.AudioEditor (2) |
| WaveformVisualiser.Presentation | Editors.AudioEditor (3), Editors.AudioExplorer (2), Editors.MusicProjectEditor (2) |
<!-- /generated:layer2-Editors.Audio-consumers -->

</details>

<a id="f19"></a>**19. A shared library with unshared code (Low).** Four editors use the library, but parts of it have one
user:

- **Audio Editor:** `AudioProjectCompilerService`, the 648-line `AudioEditorIntegrityService`,
  `AudioProjectFileMerger`, the state path factory and the `Wh3DialogueEvent*` tables.
- **Audio Explorer:** most of the parsers in `Wwise/HircExploration`.

The three-way cycle between AudioProject, Dat and Wwise has the same source: the compiler calls the generators, and the
generators read the project model. Moving the compiler out, and the enums `HircSettings` uses next to it, leaves one
direction.

### Editors.AudioEditor

<!-- generated:layer2-Editors.AudioEditor -->
```mermaid
flowchart LR
  _global_["(global)"]
  Editors_Audio["Editors.Audio"]
  Editors_Audio_AudioEditor_Commands["AudioEditor.Commands"]
  Editors_Audio_AudioEditor_Core["AudioEditor.Core"]
  Editors_Audio_AudioEditor_Events["AudioEditor.Events"]
  Editors_Audio_AudioEditor_Presentation["AudioEditor.Presentation"]
  Editors_Audio_AudioProjectConverter["AudioProjectConverter"]
  Editors_Audio_AudioProjectMerger["AudioProjectMerger"]
  Editors_Audio_DevConfig["DevConfig"]
  Editors_Audio_DialogueEventMerger["DialogueEventMerger"]
  _global_ -->|1| Editors_Audio
  Editors_Audio -->|13| Editors_Audio_AudioEditor_Commands
  Editors_Audio -->|12| Editors_Audio_AudioEditor_Core
  Editors_Audio -->|34| Editors_Audio_AudioEditor_Presentation
  Editors_Audio -->|2| Editors_Audio_AudioProjectConverter
  Editors_Audio -->|2| Editors_Audio_AudioProjectMerger
  Editors_Audio -->|2| Editors_Audio_DialogueEventMerger
  Editors_Audio_AudioEditor_Commands -->|38| Editors_Audio_AudioEditor_Core
  Editors_Audio_AudioEditor_Commands -->|11| Editors_Audio_AudioEditor_Events
  Editors_Audio_AudioEditor_Commands -->|32| Editors_Audio_AudioEditor_Presentation
  Editors_Audio_AudioEditor_Commands -->|2| Editors_Audio_AudioProjectConverter
  Editors_Audio_AudioEditor_Commands -->|2| Editors_Audio_AudioProjectMerger
  Editors_Audio_AudioEditor_Commands -->|2| Editors_Audio_DialogueEventMerger
  Editors_Audio_AudioEditor_Core -->|8| Editors_Audio_AudioEditor_Events
  Editors_Audio_AudioEditor_Core -->|11| Editors_Audio_AudioEditor_Presentation
  Editors_Audio_AudioEditor_Events -->|1| Editors_Audio_AudioEditor_Presentation
  Editors_Audio_AudioEditor_Presentation -->|11| Editors_Audio_AudioEditor_Commands
  Editors_Audio_AudioEditor_Presentation -->|39| Editors_Audio_AudioEditor_Core
  Editors_Audio_AudioEditor_Presentation -->|93| Editors_Audio_AudioEditor_Events
  Editors_Audio_AudioProjectConverter -->|2| Editors_Audio_AudioEditor_Core
  Editors_Audio_AudioProjectMerger -->|2| Editors_Audio_AudioEditor_Core
  Editors_Audio_DevConfig -->|1| Editors_Audio
  linkStyle 7 stroke:#d62728,stroke-width:2px
  linkStyle 8 stroke:#d62728,stroke-width:2px
  linkStyle 9 stroke:#d62728,stroke-width:2px
  linkStyle 10 stroke:#d62728,stroke-width:2px
  linkStyle 11 stroke:#d62728,stroke-width:2px
  linkStyle 13 stroke:#d62728,stroke-width:2px
  linkStyle 14 stroke:#d62728,stroke-width:2px
  linkStyle 15 stroke:#d62728,stroke-width:2px
  linkStyle 16 stroke:#d62728,stroke-width:2px
  linkStyle 17 stroke:#d62728,stroke-width:2px
  linkStyle 18 stroke:#d62728,stroke-width:2px
  linkStyle 19 stroke:#d62728,stroke-width:2px
  linkStyle 20 stroke:#d62728,stroke-width:2px
```

Namespaces of Editors.AudioEditor collapsed to 4 segments, shown without the Editors.Audio. prefix. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (1 cycle group, 13 edges).
<!-- /generated:layer2-Editors.AudioEditor -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-Editors.AudioEditor-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| (global) | - |
| Editors.Audio | - |
| AudioEditor.Commands | - |
| AudioEditor.Core | - |
| AudioEditor.Events | - |
| AudioEditor.Presentation | - |
| AudioProjectConverter | - |
| AudioProjectMerger | - |
| DevConfig | - |
| DialogueEventMerger | - |
<!-- /generated:layer2-Editors.AudioEditor-consumers -->

</details>

<a id="f11"></a>**11. Services that depend on the user interface (Medium).**

- `Editors/BmdEditor/Services` refers to view models 139 times. `BmdElementLoader` fills about ten kinds of view model,
  so those services can't work on a BMD file without them. `BmdEditorViewModel` has grown to 1,032 lines and 13
  constructor parameters.
- `Editors/AudioEditor/Core` holds the editor's logic, but `AudioEditorStateService.cs:16` keeps an
  `AudioProjectTreeNode` from Presentation, and `ActionEventService.cs:88` uses the table's `TableHelpers`.

The second is small. For BmdEditor, take the next new feature as the occasion to have one service read `BmdFile`
directly.

### Editors.BmdEditor

<!-- generated:layer2-Editors.BmdEditor -->
```mermaid
flowchart LR
  _global_["(global)"]
  Editors_BmdEditor["Editors.BmdEditor"]
  Editors_BmdEditor_ContextMenu["ContextMenu"]
  Editors_BmdEditor_Exporting["Exporting"]
  Editors_BmdEditor_Services["Services"]
  Editors_BmdEditor_ViewModels["ViewModels"]
  Editors_BmdEditor_Views["Views"]
  _global_ -->|1| Editors_BmdEditor
  Editors_BmdEditor -->|2| Editors_BmdEditor_ContextMenu
  Editors_BmdEditor -->|4| Editors_BmdEditor_Services
  Editors_BmdEditor -->|3| Editors_BmdEditor_ViewModels
  Editors_BmdEditor -->|2| Editors_BmdEditor_Views
  Editors_BmdEditor_ContextMenu -->|2| Editors_BmdEditor_Exporting
  Editors_BmdEditor_Services -->|1| Editors_BmdEditor_Exporting
  Editors_BmdEditor_Services -->|139| Editors_BmdEditor_ViewModels
  Editors_BmdEditor_ViewModels -->|56| Editors_BmdEditor_Exporting
  Editors_BmdEditor_ViewModels -->|17| Editors_BmdEditor_Services
  Editors_BmdEditor_Views -->|26| Editors_BmdEditor_ViewModels
  linkStyle 7 stroke:#d62728,stroke-width:2px
  linkStyle 9 stroke:#d62728,stroke-width:2px
```

Namespaces of Editors.BmdEditor collapsed to 4 segments, shown without the Editors.BmdEditor. prefix. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (1 cycle group, 2 edges).
<!-- /generated:layer2-Editors.BmdEditor -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-Editors.BmdEditor-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| (global) | - |
| Editors.BmdEditor | - |
| ContextMenu | - |
| Exporting | - |
| Services | - |
| ViewModels | - |
| Views | - |
<!-- /generated:layer2-Editors.BmdEditor-consumers -->

</details>

See finding 11.

### Editors.CscEditor

<!-- generated:layer2-Editors.CscEditor -->
```mermaid
flowchart LR
  _global_["(global)"]
  Editors_CscEditor["Editors.CscEditor"]
  Editors_CscEditor_Data["Data"]
  Editors_CscEditor_Services["Services"]
  Editors_CscEditor_ViewModels["ViewModels"]
  Editors_CscEditor_Views["Views"]
  _global_ -->|1| Editors_CscEditor
  Editors_CscEditor -->|4| Editors_CscEditor_Services
  Editors_CscEditor -->|3| Editors_CscEditor_ViewModels
  Editors_CscEditor -->|2| Editors_CscEditor_Views
  Editors_CscEditor_Services -->|68| Editors_CscEditor_Data
  Editors_CscEditor_ViewModels -->|70| Editors_CscEditor_Data
  Editors_CscEditor_ViewModels -->|21| Editors_CscEditor_Services
  Editors_CscEditor_ViewModels -->|4| Editors_CscEditor_Views
  Editors_CscEditor_Views -->|5| Editors_CscEditor_Data
  Editors_CscEditor_Views -->|12| Editors_CscEditor_ViewModels
  linkStyle 7 stroke:#d62728,stroke-width:2px
  linkStyle 9 stroke:#d62728,stroke-width:2px
```

Namespaces of Editors.CscEditor collapsed to 4 segments, shown without the Editors.CscEditor. prefix. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (1 cycle group, 2 edges).
<!-- /generated:layer2-Editors.CscEditor -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-Editors.CscEditor-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| (global) | - |
| Editors.CscEditor | - |
| Data | - |
| Services | - |
| ViewModels | - |
| Views | - |
<!-- /generated:layer2-Editors.CscEditor-consumers -->

</details>

The cycle is one type: `CscEditorViewModel` uses `CurveSeries`, which is in Views. Moving it removes the cycle.
`CscEditorViewModel` is 1,050 lines long with 13 constructor parameters, but undo, gizmo, playback and the scene graph
already have classes of their own.

### Editors.MusicProjectEditor

<!-- generated:layer2-Editors.MusicProjectEditor -->
```mermaid
flowchart LR
  _global_["(global)"]
  Editors_MusicProjectEditor["Editors.MusicProjectEditor"]
  Editors_MusicProjectEditor_GameInformation["GameInformation"]
  Editors_MusicProjectEditor_MusicProject["MusicProject"]
  Editors_MusicProjectEditor_MusicProject_Compiler["MusicProject.Compiler"]
  Editors_MusicProjectEditor_MusicProject_Factories["MusicProject.Factories"]
  Editors_MusicProjectEditor_MusicProject_Models["MusicProject.Models"]
  Editors_MusicProjectEditor_MusicProject_Script["MusicProject.Script"]
  Editors_MusicProjectEditor_ViewModels["ViewModels"]
  Editors_MusicProjectEditor_Views["Views"]
  Editors_MusicProjectEditor_Wwise_Generators["Wwise.Generators"]
  _global_ -->|1| Editors_MusicProjectEditor
  Editors_MusicProjectEditor -->|7| Editors_MusicProjectEditor_MusicProject
  Editors_MusicProjectEditor -->|4| Editors_MusicProjectEditor_MusicProject_Compiler
  Editors_MusicProjectEditor -->|2| Editors_MusicProjectEditor_MusicProject_Factories
  Editors_MusicProjectEditor -->|2| Editors_MusicProjectEditor_ViewModels
  Editors_MusicProjectEditor -->|2| Editors_MusicProjectEditor_Views
  Editors_MusicProjectEditor -->|8| Editors_MusicProjectEditor_Wwise_Generators
  Editors_MusicProjectEditor_MusicProject -->|21| Editors_MusicProjectEditor_GameInformation
  Editors_MusicProjectEditor_MusicProject -->|2| Editors_MusicProjectEditor_MusicProject_Factories
  Editors_MusicProjectEditor_MusicProject -->|71| Editors_MusicProjectEditor_MusicProject_Models
  Editors_MusicProjectEditor_MusicProject_Compiler -->|12| Editors_MusicProjectEditor_MusicProject_Models
  Editors_MusicProjectEditor_MusicProject_Compiler -->|4| Editors_MusicProjectEditor_MusicProject_Script
  Editors_MusicProjectEditor_MusicProject_Compiler -->|2| Editors_MusicProjectEditor_Wwise_Generators
  Editors_MusicProjectEditor_MusicProject_Factories -->|1| Editors_MusicProjectEditor_GameInformation
  Editors_MusicProjectEditor_MusicProject_Factories -->|7| Editors_MusicProjectEditor_MusicProject_Models
  Editors_MusicProjectEditor_ViewModels -->|11| Editors_MusicProjectEditor_GameInformation
  Editors_MusicProjectEditor_ViewModels -->|18| Editors_MusicProjectEditor_MusicProject
  Editors_MusicProjectEditor_ViewModels -->|4| Editors_MusicProjectEditor_MusicProject_Compiler
  Editors_MusicProjectEditor_ViewModels -->|25| Editors_MusicProjectEditor_MusicProject_Models
  Editors_MusicProjectEditor_ViewModels -->|16| Editors_MusicProjectEditor_MusicProject_Script
  Editors_MusicProjectEditor_ViewModels -->|1| Editors_MusicProjectEditor_Views
  Editors_MusicProjectEditor_Views -->|1| Editors_MusicProjectEditor_MusicProject_Models
  Editors_MusicProjectEditor_Views -->|6| Editors_MusicProjectEditor_ViewModels
  Editors_MusicProjectEditor_Wwise_Generators -->|36| Editors_MusicProjectEditor_GameInformation
  Editors_MusicProjectEditor_Wwise_Generators -->|3| Editors_MusicProjectEditor_MusicProject
  Editors_MusicProjectEditor_Wwise_Generators -->|27| Editors_MusicProjectEditor_MusicProject_Models
  linkStyle 20 stroke:#d62728,stroke-width:2px
  linkStyle 22 stroke:#d62728,stroke-width:2px
```

Namespaces of Editors.MusicProjectEditor collapsed to 4 segments, shown without the Editors.MusicProjectEditor. prefix. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (1 cycle group, 2 edges).
<!-- /generated:layer2-Editors.MusicProjectEditor -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-Editors.MusicProjectEditor-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| (global) | - |
| Editors.MusicProjectEditor | - |
| GameInformation | - |
| MusicProject | - |
| MusicProject.Compiler | - |
| MusicProject.Factories | - |
| MusicProject.Models | - |
| MusicProject.Script | - |
| ViewModels | - |
| Views | - |
| Wwise.Generators | - |
<!-- /generated:layer2-Editors.MusicProjectEditor-consumers -->

</details>

The cycle is one line: `MusicProjectEditorViewModel.cs:336` opens `AddCultureWizardWindow` itself.

### Editors.GltfImportExport

<!-- generated:layer2-Editors.GltfImportExport -->
```mermaid
flowchart LR
  _global_["(global)"]
  Editors_GltfImportExport["Editors.GltfImportExport"]
  Editors_GltfImportExport_Common["Common"]
  Editors_GltfImportExport_DevConfig["DevConfig"]
  Editors_GltfImportExport_Exporting_Exporters["Exporting.Exporters"]
  Editors_GltfImportExport_Exporting_Presentation["Exporting.Presentation"]
  Editors_GltfImportExport_Importing["Importing"]
  Editors_GltfImportExport_Importing_Importers["Importing.Importers"]
  Editors_GltfImportExport_Importing_Presentation["Importing.Presentation"]
  _global_ -->|1| Editors_GltfImportExport
  Editors_GltfImportExport -->|14| Editors_GltfImportExport_Exporting_Exporters
  Editors_GltfImportExport -->|2| Editors_GltfImportExport_Exporting_Presentation
  Editors_GltfImportExport -->|4| Editors_GltfImportExport_Importing_Importers
  Editors_GltfImportExport -->|1| Editors_GltfImportExport_Importing_Presentation
  Editors_GltfImportExport_DevConfig -->|3| Editors_GltfImportExport_Exporting_Exporters
  Editors_GltfImportExport_DevConfig -->|2| Editors_GltfImportExport_Importing_Importers
  Editors_GltfImportExport_Exporting_Exporters -->|34| Editors_GltfImportExport_Common
  Editors_GltfImportExport_Exporting_Presentation -->|9| Editors_GltfImportExport_Exporting_Exporters
  Editors_GltfImportExport_Importing_Importers -->|3| Editors_GltfImportExport_Common
  Editors_GltfImportExport_Importing_Importers -->|2| Editors_GltfImportExport_Exporting_Exporters
  Editors_GltfImportExport_Importing_Importers -->|23| Editors_GltfImportExport_Importing
  Editors_GltfImportExport_Importing_Presentation -->|11| Editors_GltfImportExport_Importing_Importers
```

Namespaces of Editors.GltfImportExport collapsed to 4 segments, shown without the Editors.GltfImportExport. prefix. Edge label: type references (file, line, type) from one to the other. Red: part of a cycle (0 cycle groups, 0 edges).
<!-- /generated:layer2-Editors.GltfImportExport -->

<details>
<summary>Who uses each namespace</summary>

<!-- generated:layer2-Editors.GltfImportExport-consumers -->
| Namespace | Production projects using it (files) |
|---|---|
| (global) | - |
| Editors.GltfImportExport | - |
| Common | - |
| DevConfig | - |
| Exporting.Exporters | - |
| Exporting.Presentation | - |
| Importing | - |
| Importing.Importers | - |
| Importing.Presentation | - |
<!-- /generated:layer2-Editors.GltfImportExport-consumers -->

</details>

No cycles. `GltfTextureHandler` (923 lines) is the largest class.

### Across the projects

<a id="f8"></a>**8. Direct message boxes (Medium).** The application has `IMessageDialogs` and `IStandardDialogs`, but
about 150 calls go straight to `MessageBox.Show`: 62 in KeyframeEditor, 14 in AnimationFragmentEditor, and 13 each in
Kitbashing, Shared.Ui and Editors.Shared.Core. Most have fixed English text, so they ignore the chosen language. A test
that reaches one stops and waits for a click. The prompt on exit in `MainViewModel.Closing` is one of them.

<a id="f22"></a>**22. Unused code (Low).** No production code or XAML uses these types. Search for the name once more
before deleting one, in case of use by reflection.

| Project | Types |
|---|---|
| AssetEditor | `TabItemContentBackground`, `TextBoxAutoSelect`, `MenuHelper` |
| GameWorld.Core | `CapabilityMaterialDatabase`, `ICapabilityMaterialFactory`, `MaterialVersion`; also `SelectionComponent.SelectFromIndex` and `SceneManager.GetByIndex`, which would fail for an index one past the end |
| Shared.Core | `SingleOrArrayConverter` |
| Shared.GameFormats | `IMatchedCombatBin`, `AnimationCampaignBinHelper`, `ByteVector3` |
| Editors.Shared.Core | `BoneNodeValueConverter` |
| Editors.GltfImportExport | `AlphaMaskCombiner`, `MaskTextureResult`, `MeshOptimizerStaticPose` |
| Editors.TextureImportExport | `PngToNormalDdsImporter`, `PngToMaterialDdsImporter`, `ColorChannels` |
| Other plugins | `ExportHelper` (AnimatioReTarget), `MountLinkViewModel` (RiderAnimationEditor), `RedrawTwuiEvent` (Twui), `ViewerDialogueEventDataGridContextMenuSetEvent` (AudioEditor) |

**Global state (no finding).** Most static state is a constant table or a logger. This can change at run time:

| State | Project | Comment |
|---|---|---|
| `D3D11Host._graphicsDevice` | GameWorld.Core | One device for every 3D view, by design |
| `D3D11Image._d3D9` and its reference count | GameWorld.Core | Shared by all views |
| `GameInformationDatabase.Games` | Shared.Core | A public `Dictionary` that any code could change; a read-only one would do |
| `ByteParsers.*` | Shared.ByteParsing | Public setters |
| `PackFileLog.IsLoggingEnabled` | Shared.Core | Turned off at startup |
| `ApplicationStateRecorder` | Shared.Core | Run time and editor count for error reports |
| `WaveformRendererService` defaults | Editors.Audio | Public setters |

## Layer 3: run time flows

### Startup and plugin loading

```mermaid
sequenceDiagram
  participant App
  participant Installer as PluginInstaller
  participant Config as DependencyInjectionConfig
  participant Loader as PluginLoader
  participant Scopes as ScopeRepository
  App->>App: Subscribe to unhandled exceptions, OnExplicitShutdown
  App->>Installer: ApplyPending (before any plugin is loaded)
  App->>Config: Build
  Config->>Config: Register Shared.*, GameWorld.Core, EditorManager, host
  Config->>Loader: Built-in plugins, then folder plugins
  Note over Loader: A plugin that fails is rolled back and the rest go on
  Config->>Scopes: Create the main scope
  Config-->>App: Provider of the main scope
  rect rgb(255, 225, 225)
    Note over App: Finding 4: an error in this part<br/>leaves a process with no window
    App->>App: Load settings and language
    App->>App: Load the game's packs, if set
    App->>App: Development configuration
    App->>App: Create MainWindow and MainViewModel
  end
  App->>App: Show the main window
  App->>App: StartupTasks.RunAll (a task that fails is logged)
  App->>App: Check for a new version, not awaited
```

<a id="f4"></a>**4. A failed start can leave an invisible process (Medium).** `ShutdownMode` is `OnExplicitShutdown`, so
the process ends only when `Shutdown` is called. The exception handler calls it when `_serviceProvider` is null
(`App.xaml.cs:227`), and its comment explains why. But the provider is set long before `ShowMainWindow` on line 101. An
exception in between, for example while reading the game's packs or creating the main window, shows the error window,
is marked as handled, and leaves the process running with nothing to close. Testing whether the main window has been
shown covers both cases.

Checked and not a problem: one bad plugin or startup task doesn't stop the others, a damaged settings file is
replaced by the defaults, and a missing game folder gives a message.

### Opening a file

```mermaid
flowchart TD
  A["OpenEditorCommand"] -->|Execute| B["EditorManager.CreateFromFile"]
  A -->|ExecuteAsWindow| W["EditorManager.CreateWindow"]
  B --> C{"Open in a tab?"}
  C -->|yes| D["Select that tab"]
  C -->|no| E["EditorDatabase picks the editor"]
  W --> E2["EditorDatabase picks the editor"]
  E --> F["ScopeRepository.CreateScope<br/>resolves the editor"]
  E2 --> F2["ScopeRepository.CreateScope<br/>resolves the editor"]
  F --> G["LoadFile"]
  F2 --> G2["LoadFile"]
  G -->|throws| X["DestroyEditor"]
  G2 -->|throws| X
  F -.->|throws| L["Scope never disposed (13)"]
  F2 -.->|throws| L
  G --> T["Tab in CurrentEditorsList<br/>pack and content remembered"]
  G2 --> N["Window shown as a dialog,<br/>not in CurrentEditorsList (2)"]
  T -->|"CloseTool asks if unsaved"| X
  N -->|"Closed, nothing asked"| X
  X --> Y["Close, unregister, dispose the scope"]
  classDef problem fill:#fdd,stroke:#d62728,color:#000
  class L,N problem
```

<a id="f2"></a>**2. Unsaved changes lost in an editor window (High).** Everything `EditorManager` does for an open editor
works on `CurrentEditorsList`, and `CreateWindow` (`EditorManager.cs:155`) never adds its editor to that list. When the
window closes, the editor is destroyed without the question that a tab asks in `CloseTool`.

A user gets there from the button that shows the selected animation set in the shared reference model panel
(`BinAnimationViewModel.cs:61`). It opens the whole .animpack in the normal, editable AnimPack editor. Editing it and
closing the window drops the changes. The Kitbash Editor's texture preview (`ShaderTextureViewModel.cs:54`) uses the
same path, but has nothing to save. This was found by reading the code and hasn't been tried in the application.

<a id="f13"></a>**13. A leaked scope (Low).** `ScopeRepository.CreateScope(Type)` (`ScopeRepository.cs:77`) creates a
scope and then resolves the editor. If the constructor throws, nothing refers to the scope any more, so it is never
disposed. For a 3D editor that includes its components and any graphics resources made so far. `LoadFileOrDestroy`
already handles the same case for `LoadFile`.

<a id="f17"></a>**17. An interface method nobody calls (Low).** `ISaveableEditor.Save` suggests that the host can save an
editor, but every use of the interface only reads `HasUnsavedChanges`. `KitbasherViewModel.cs:107` implements it as
`=> true`, so a future "save and close" would lose the model and report success.

### Pack file changes reaching editors

```mermaid
flowchart LR
  S["PackFileService"] --> G["GlobalEventHub"]
  W["Folder watcher and<br/>reload from disk"] --> S
  G -->|"1. application services"| EM["EditorManager"]
  G --> CR["ChangedFileReloader"]
  G --> SK["SkeletonAnimationLookUpHelper"]
  G -->|"2. the main scope's hub"| PT["Pack file tree"]
  G -->|"3. each open editor's hub"| H["LocalScopeEventHub"]
  H --> RL["ScopedResourceLibrary"]
  H --> AF["Audio Editor's file list (5)"]
  H --> SV["SuperView, VFX Editor,<br/>Mount Animation Creator (12)"]
  classDef problem fill:#fdd,stroke:#d62728,color:#000
  class AF,SV problem
```

The events differ in when they are raised, which matters to a subscriber that reads the pack:

| Event | Raised |
|---|---|
| `FilesRemoved`, `FolderRemoved` | **Before** the pack changes, when something is deleted or moved in Asset Editor |
| `FilesAdded`, `FilesUpdated`, `FileRenamed`, `FolderRenamed`, `Reloaded` | After |
| `PackFileContainerRemoving` / `PackFileContainerRemoved` | Before / after |

<a id="f1"></a>**1. Saving to the wrong file (High, tested).** Most editors save with
`Save(_packFileService.GetFullPath(CurrentFile), ...)`. `GetFullPath` first looks for the file object itself. If no
pack has it, `ResolveFile` (`PackFileService.cs:358`) returns the path of **a file with the same name in any pack**,
starting with the first one loaded, normally the game's. Mods often reuse the names of vanilla files, so a match is
likely.

An open editor holds a file that no pack has in two cases:

- **The folder was renamed in a folder project** (finding 3).
- **The file was deleted while it had unsaved changes.** `EditorManager.cs:214` deliberately keeps that editor open,
  "as it may hold the only copy".

The test opened `mymod\unit.txt`, with and without a `vanilla\unit.txt` in the game's pack:

| Action before saving | Same name in the game's pack? | Result |
|---|---|---|
| Rename `mymod` to `renamed` | yes | Writes `vanilla\unit.txt` in the project; `renamed\unit.txt` keeps the old content |
| Rename `mymod` to `renamed` | no | Saves correctly |
| Delete the file | yes | Writes `vanilla\unit.txt` in the mod |
| Delete the file | no | Throws "Unknown path for unit.txt" |

In the first and third rows the save succeeds, so the editor shows no problem, and the mod now overrides a vanilla file
by accident. If the mod already has its own file at that path, it is overwritten. The test called the service the way
the editors do. Those are the text, AnimPack, BMD, Campaign Animation Set, CSC, metadata and VFX editors.

A save needs either the exact path or a question to the user. For a deleted file, offering Save As would let the editor
do what it was kept open for. Check what else relies on the match by name before removing it from `GetFullPath`.

<a id="f3"></a>**3. Renaming a folder disconnects its editors (Medium, tested).** `SystemFolderContainer.RenameDirectory`
(lines 392-403) creates a new `PackFile` for every file. Renaming or moving a single file keeps the object, and so does
`PackFileContainer.RenameDirectory`. `EditorManager` and `ChangedFileReloader` compare file objects, so after the
rename:

- changes made on disk no longer reach the open editor;
- opening the file again gives a second tab, and deleting it doesn't close the first;
- saving depends on the match by name of finding 1.

<a id="f5"></a>**5. Deleted audio files stay listed (Medium, timing tested).** `AudioFilesExplorerViewModel.cs:77` and `:79`
rebuild the whole tree from the pack on `FilesRemoved` and `FolderRemoved`. At that moment the pack still has the
files, as the test confirmed, so they are put back in the list until something else refreshes it. The same class
ignores folder renames and reloads. When the editable pack is closed, it keeps showing that pack's files (line 153).

Mount Animation Creator reloads its animation sets on the same early event (`MountAnimationCreatorViewModel.cs:131`).
`PackFileSavedEvent.cs` documents the timing, but two subscribers still got it wrong. An event after the removal would
be safer for everything except the few that need the old paths.

<a id="f12"></a>**12. Reloads that some editors miss (Low).** SuperView (`SuperViewViewModel.cs:148`), the VFX Editor
(`VfxEditorViewModel.cs:62`) and Mount Animation Creator (`:129`) refresh when files are added or updated, but not on
`PackFileContainerReloadedEvent`. That event is raised alone when a .pack edited in place changes on disk. Their own
file is reloaded, but the models, textures and animations they show stay as they were.

Checked and not a problem: one subscriber that throws doesn't stop the rest, and subscribers may register or
unregister while an event is delivered. `ScopedEventHubs.GetAll` would throw if a subscriber inside an editor's scope
closed another editor, but nothing does that. `EditorManager` closes them from the global hub, before the scopes are
visited.

### 3D editor lifecycle

```mermaid
sequenceDiagram
  participant EM as EditorManager
  participant Scope as Editor scope
  participant Editor
  participant Ins as ComponentInserter
  participant Game as WpfGame
  participant Comp as Components
  EM->>Scope: Create
  Scope->>Editor: Construct
  Editor->>Ins: Execute
  Ins->>Game: ForceEnsureCreated
  Game->>Game: Shared graphics device, ResourceLibrary.Initialize
  loop In the order of registration (14)
    Ins->>Game: AddComponent
    Game->>Comp: Initialize
  end
  EM->>Editor: LoadFile
  loop Each frame while visible
    Game->>Comp: Update by UpdateOrder
    Game->>Comp: Draw by DrawOrder
    Note over Game: If a frame throws, rendering stops and the<br/>error is shown. A click starts it again.
  end
  EM->>Editor: Close
  EM->>EM: Unregister from the global hub
  EM->>Scope: Dispose
  Scope->>Comp: Dispose
  Scope->>Game: Dispose
  Scope->>Scope: GraphicsResourceCreator disposes what is left
```

Ownership is clear: the scope owns the game, the components and the graphics resources, and `WpfGame` only lets go of
its components. The graphics device and the shared effects in `ResourceLibrary` belong to the application.

<a id="f6"></a>**6. Commands that fail (Medium).** `CommandManager.ExecuteCommand` (`CommandManager.cs:20`) pushes the
command on the undo stack, runs it, and only logs an exception. It then publishes `CommandStackChangedEvent`, so the
viewport says "Command added" and the editor is marked as changed. The user isn't told, and the next undo runs the
`Undo` of a command that may have stopped half way. `Undo` discards exceptions in the same way. Pushing after a
successful run and showing the error would fix both.

<a id="f7"></a>**7. A message box in the render loop (Medium).** `AnimationPlayer.Refresh` (`AnimationPlayer.cs:167`)
catches everything, shows "Error playing animation" and then removes the animation. The exception isn't logged, so a
bug report has nothing to go on. `Update` calls this for every frame. An open message box still lets WPF raise frames,
and the animation is only removed once it is closed, so more boxes may open on top of it. That last part wasn't tried.

<a id="f14"></a>**14. Order of registration (Low).** `GizmoComponent` creates its gizmo in `Initialize`, and
`SelectionManager` publishes a selection event in its own. `GizmoComponent` uses the gizmo in response without checking
it, so this works only because line 86 of the DI container comes before line 87. Swapping them gives a null reference
that the event hub catches and logs. Fixing finding 15 removes this event.

<a id="f16"></a>**16. Leaks go unreported (Low).** `GraphicsResourceCreator` records where each resource was created, and
disposes what is left when the scope closes. The part that would report those leftovers is commented out
(`GraphicsResourceCreator.cs:272`), so a missing `Dispose` shows up only as memory use while the editor is open. Log
it; throwing, as the commented code does, would interrupt closing the editor.

Checked and not a problem: a component's subscriptions end with its scope, a closing editor's scope is disposed even
if `Close` throws, and hidden tabs don't draw. On exit the scopes are disposed without calling `Close`, and no editor
has cleanup in `Close` alone that matters at that point.

## Regenerating the diagrams

```
python AiDocumentation/structure-analysis-tools/run-2/regenerate.py
```

It needs Python 3 only, and rewrites the blocks between `<!-- generated:... -->` markers in this file. The findings,
the flow diagrams and the numbers in the text are written by hand, so check them again when the code changes.

For the evidence behind the edges of one project, with file and line:

```
python AiDocumentation/structure-analysis-tools/run-2/namespace_graph.py GameWorld.Core --depth 3 --evidence evidence.md
```

The unused references, the unused types and the types with a single user come from the compiled assemblies. Build
`AssetEditor.sln` in Debug, then run:

```
dotnet run AiDocumentation/structure-analysis-tools/run-2/compiled_references.cs -- <repo folder> references.txt
```
