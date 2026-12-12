# Editor Plugins Plan

## Goal

Make each editor a plugin: a project that registers everything it needs (editors, menu items, settings, strings,
3D components, startup work) itself, so adding or changing an editor never means editing the host app or
Shared.Core.

Most editors will keep being developed on branches of this repo and merged upstream, so the main win is removing
the shared files every editor has to edit today. A plugin that doesn't belong upstream can be built from its
branch and dropped into a Plugins folder.

Done means:
- Adding an editor in the repo touches only its own folder, the .sln and one `ProjectReference`.
- An editor that isn't merged upstream needs no change to the repo at all.
- Eventually every editor, including the ones in this repo, ships as a plugin loaded from a Plugins folder.

## Decisions (2026-12-03)

| # | Question | Decision |
|---|---|---|
| 1 | When do built-in editors become separate plugin files? | Eventually all of them (Phase 5). First get the system working with them bundled in the exe, as today. |
| 2 | Language strings | One set of `Language_*.json` files per plugin. |
| 3 | SDK for building plugins outside the repo | Not now. Plugins are expected to be built on branches of this repo, so they compile against the projects directly. Revisit if people start building outside the repo, and never ship it as a second release asset (see Constraints). |
| 4 | Plugins built for another AE version | Load them anyway, contain failures, and show which version each was built for. Don't refuse them. |
| 5 | Projects that had dropped out of the solution | Delete them (Phase 0). |

## Current state

The layering is mostly right. Shared.Core, Shared.Ui, Shared.GameFormats and GameWorld.Core never reference an
editor. Editors already add pack-tree context-menu items (`IPackFileContextMenuRegistration`) and dev configs
(`IDeveloperConfiguration`) through DI.

The problem is a set of central files that every editor has to edit. The VFX editor's commit (4d2e32b5) lists
its own wiring: "the Vfx_Editor entry in EditorEnums, Test.VfxEditor in Shared.Core's InternalsVisibleTo, the
project in the solution and DI, and a theme rule". CSC, Campaign Animation Set and Music Project touched the same
core files.

### Central files a new editor has to edit

Phase 1 removed the first two items below: `EditorEnums` (23 identities, 89 references) and the "which
editor?" dialog's raw enum values gave way to plugin `EditorId` fields and display names, and the 19 hard-coded
containers in `DependencyInjectionConfig.cs` to a list generated from the host's references. Phase 2 moved
the Reports menu, New AnimPack, the IPC server and audio cache startup, Kitbash's settings and the
`ToolsMenuSection` enum out of the host, so `AssetEditor.dll` now references no editor assembly (a test checks
this). What remains:

- `AssetEditor/AssetEditor.csproj` lists the built-in editors as `PluginReference`s (Phase 5), one per plugin, in
  registration order. They're build-order-only references, so nothing of theirs goes into the exe, but adding a
  built-in editor still means adding a line there.
- Phase 2 split the language files. Each plugin keeps its strings in `Language_{En,Cn,Fr}.json` beside its csproj,
  which `Directory.Build.props` embeds, and `LocalizationManager` merges them with the host's, falling back to
  English per key. The host kept 188 of 1,524 keys. After merging a branch that added keys to the host files, run
  `python Tools/split_language_files.py` to move them to their plugin (`--check` only reports).
- Editor XAML gets its converters from Shared.Ui's `CommonConverters.xaml` (moved out of `App.xaml` in Phase 2),
  but its brushes and named styles still come from the host's theme files, and theme fixes for editors land in
  `AssetEditor/Themes/Controls.xaml`. [plugin-theme-keys.md](plugin-theme-keys.md) lists the keys plugins may use.
- `Shared.Core/Assembly.cs` grants `InternalsVisibleTo` to editor test projects, because `PackFileContainer` is
  internal.
- `Testing/Shared/Test.TestingUtility.csproj` references the host exe. Since Phase 5 its `AssetEditorTestRunner`
  boots the editors whose assemblies are beside the test (those the test project references), and records the
  rest as failed built-ins.

### Editors leaked 3D components into each other (fixed in Phase 0)

Editors registered their 3D components as scoped `IGameComponent` (`DependencyContainer.RegisterGameComponent`)
in the one shared container, and `GameWorld.Core/Components/ComponentInserter.cs` added every `IGameComponent` it
resolved.

A test opened Kitbash, SuperView and the Skeleton Tool in `AssetEditorTestRunner` and resolved
`IEnumerable<IGameComponent>` in each editor's scope (2026-12-02). Each had 21 components, including
`BmdGizmoComponent`, `CscAnimationComponent`, `CscGizmoComponent` and `VfxPreviewComponent`. Kitbash and the
Skeleton Tool each built three `Gizmo` objects with their GPU effects, and two of those were BMD's and CSC's.

Now an editor registers its own components with `.AddGameComponent<TComponent>()` on its `AddEditor` entry
(Phase 0 called it `RegisterEditorGameComponent`), keyed by its view model, and `ComponentInserter` adds the
shared ones plus those of the editor that owns the scope. The helper that adds a component to every editor is
private to GameWorld.Core's container, so plugins can't reach it.
`EditorGameComponentsTests` (E2E) checks every Tools menu editor. With the old registrations it fails for all
nine 3D editors.

### Registration helper bugs (fixed in Phase 0)

In `Shared.Core/DependencyInjection/DependencyContainer.cs`, `RegisterAllAsInterface` and
`RegisterAllAsOriginalType` ignored their lifetime argument, and found types with `Assembly.GetCallingAssembly()`.
They now use the lifetime given and the container's own assembly. Only Kitbash's five `IScopedKitbasherUiCommand`s
changed, from transient to scoped, so each Kitbash tab has at most one each of the Photo Studio, Mesh Fitter,
Re-rigging and Vertex Debugger windows. The recheck also found that Photo Studio's window outlived its Kitbash tab.
It now closes with the tab, like the other three.

### Editors that reference other editors

Before the plan, Kitbash referenced the old Editors.ImportExport for one command (`QuickExportPosedMeshCommand`),
the music editors and Reports referenced Editors.Audio, whose `Shared/` folder was really a library, and Reports
referenced Editors.AnimationFragmentEditor for one converter. After Phase 5 and the review splits (2026-12-04),
these are the references left, each one a `dependsOn` in the plugin's manifest:

| From | To | Why |
|---|---|---|
| Editors.AudioEditor, Editors.AudioExplorer, Editors.MusicProjectEditor | Editors.Audio | The shared audio library. |
| Editors.MusicDatEditor | Editors.AudioExplorer | "Find in Audio Explorer" opens an Audio Explorer tab. |
| Editors.GltfImportExport | Editors.TextureImportExport | The models' textures. |
| Editors.SuperView | Editors.AnimationMeta | The META Editor's tag editor. |

Kitbash no longer depends on glTF: Quick Export finds an exporter through Editors.Shared.Core and shows a message
when none is turned on.

### Constraints

- Releases are single-file and self-contained (`AssetEditor/Properties/PublishProfiles/FolderProfile.pubxml`), so
  Shared.Core.dll and the rest live inside AssetEditor.exe.
- The installed updater throws unless a release has exactly one asset (`AssetEditorUpdater.cs`), and
  `VersionChecker.ParseReleaseVersion` throws on a tag that isn't a version. Nothing plugin-related may be added
  as a second release asset or published as its own release.
- On update, the updater moves everything in the install folder into `UpdateBackup` and deletes the previous
  backup, so user-installed plugins can't live in the install folder.
- File > Clear AssetEditor folder deletes all of `%USERPROFILE%\AssetEditor`.

## Target design

A plugin is an assembly with one attribute and one class. Built-in editors and plugins loaded from a folder use
the same contract. Phase 1 built the attribute, the class, `AddEditor` and the builder calls below, and Phase 2
the rest (`AddMenuItem`, `AddSettings`, `AddStartupTask`):

```csharp
[assembly: AssetEditorPlugin(typeof(HelloPlugin))]

public class HelloPlugin : AssetEditorPlugin
{
    public static readonly EditorId HelloEditor = new("Hello_Editor");

    public override PluginInfo Info => new("hello", "Hello Editor");

    public override void ConfigureServices(IServiceCollection services) { }

    public override void Register(IPluginRegistrar r)                        // runs before the provider is built
    {
        r.AddEditor<HelloViewModel, HelloView>(HelloEditor, "Hello Editor")  // registers the VM as scoped if needed
            .AddExtension(".hello", EditorPriority.Default)
            .AddToToolsMenu("Hello Tools")                                    // a new section, after the known ones
            .AddGameComponent<HelloGizmoComponent>();                         // this editor's scope only
        r.AddMenuItem<HelloReportCommand>(MainMenu.Reports, "Hello.Menu.Report");
        r.AddSettings<HelloSettings>();                                      // inject HelloSettings to use it
        r.AddStartupTask<WarmHelloCache>();
    }
}
```

The English name passed to `AddEditor` is a fallback. The menu and the "which editor?" dialog use the
`MenuBar.Tools.<id>` language key.

### Editor identity

`EditorId` (`readonly record struct EditorId(string Value)`) replaces `EditorEnums`.
- It's a struct, not a plain string, because `OpenEditorCommand.Execute(string file, …)` already takes a string.
- Built-in editors keep their enum names as IDs (`"Kitbash_Editor"`), so the `MenuBar.Tools.<id>` keys and test
  expectations don't change.
- Each plugin exposes its IDs as static fields.
- A duplicate ID fails the second plugin, which is rolled back, instead of stopping startup (Phase 4).

### What a plugin registers

- Editors and their file rules, through the existing `EditorInfoBuilder` reached via the registrar. `AddEditor`
  also registers the view model if the plugin didn't.
- Tools menu entries. A section is a string: `ToolsMenuSection`'s constants (Top, Audio, Animation, Misc) come
  first in that order, then any new section by name, titled by `MenuBar.Tools.Section.<name>` or the name itself.
- Menu bar items, through `AddMenuItem<TCommand>(menu, languageKey, execute, group)` and `MainMenuRegistry`. Each
  registration is a singleton service, so rolling back a plugin's descriptors removes its items too. File, View,
  Reports and Help each have a slot in `MenuBarView`. Any other menu name becomes a new menu before Debug, titled by
  `MenuBar.<name>`. Items keep registration order, with a rule between groups.
- Pack-tree context-menu items, unchanged (`IPackFileContextMenuRegistration`).
- Settings: a typed section per plugin in `ApplicationSettings.json`, plus an optional page in the Settings window
  (not built yet).
- Startup tasks (`IStartupTask`, run after the main window shows). Shutdown happens through container disposal.
- 3D components for its own editors only. They are keyed by editor type, and `ComponentInserter` reads the scope
  owner that `ScopeRepository` already passes to `IScopeOwnerAware` services.
- Dev configs, unchanged (`IDeveloperConfiguration`).
- Strings: `Language_*.json` files embedded in the plugin and merged by `LocalizationManager`, falling back to
  English per key.
- A help page URL. The plugin's name and version appear in the exception report.

### How editors talk to each other

Where one editor needs another, it goes through an interface in core instead of a project reference. For
example, `IAcceptsImportedFile` lets IPC import into an open Kitbash tab without referencing Kitbasher.

Where a plugin really needs another plugin's code, it declares the dependency in `PluginInfo.DependsOn`. Disabling
a plugin also disables the plugins that depend on it.

### Loading

- Built-in editors stay `ProjectReference`s bundled in the exe until Phase 5.
  - A small MSBuild target writes the host's own `ProjectReference`s, in the order the csproj lists them, into a
    generated list of assembly names (`BuiltInPlugins.AssemblyNames`). The host loads each by name and registers
    those whose `[assembly: AssetEditorPlugin]` names a plugin, in that order.
  - The host's compiled assembly then references no editor assembly, because the compiler drops unused
    references. A test enforces this.
- Plugins loaded from a folder live in `%USERPROFILE%\AssetEditor\Plugins\<Name>\`.
  - Each has a generated `plugin.json`: id, name, version, the AE version it was built against, entry DLL and
    dependencies.
  - `ASSETEDITOR_PLUGIN_PATHS` adds folders of dev builds.
  - They load into the default load context, because WPF's XAML loading is unreliable in custom ones. Nothing
    unloads, so enabling or disabling a plugin takes effect on restart.
  - Private dependencies are resolved with `AssemblyDependencyResolver`.
- Each plugin registers inside its own try/catch. A failure rolls back only that plugin (its service descriptors
  and registrations), and it shows as failed in Settings > Plugins.
- Settings > Plugins lists each plugin's name, version, built-for version, source (built-in or folder), status and
  an enable checkbox. It has one plain line saying plugins run with the same access as AE, and no confirmation
  popup.

## Phases

Each phase gets its own branch, started from the previous phase's branch. Commit each piece as it builds.

### Phase 0 — Groundwork (branch `editor-plugins-phase0`)

- [x] Per-editor 3D components: keyed registration, and the scope owner in `ComponentInserter`. Add a regression
      test that a 3D editor's scope contains no other editor's components.
- [x] Registration helpers honour the lifetime argument and use the container's own assembly. Then recheck
      Kitbash's one-window commands: Photo Studio, Mesh Fitter, Rerigging and Vertex Debugger.
- [x] Remove the unused Twui → TextureEditor reference and the dead `OpenWh2AnimpackUpdater` command.
- [x] Delete the projects that had dropped out of the solution: `Editors/AssetManagment` (the old native FBX
      importer, out of the .sln since 2024, and with it its 26 `Fbx*` language keys), `Testing/TestCommon`,
      `BaseTests`, `FileTypesTests`, `KitbasherTests`, and the stray empty csproj in
      `Editors.AnimatioReTarget/Editor/`.

### Phase 1 — Contract and identity

- [x] Add `Shared.Core.Plugins`: `AssetEditorPluginAttribute`, the plugin base class, `PluginInfo`,
      `IPluginRegistrar` and `EditorId`. Convert the 19 containers (`Register` → `ConfigureServices`,
      `RegisterTools` → `Register`). `EditorId` went into `Shared.Core.ToolCreation` beside `EditorInfo`, and
      `AssetEditorPlugin` derives from `DependencyContainer`, so core containers and plugins share the
      registration helpers and the `ConfigureServices` name. `Register` runs before the service provider is
      built, so `AddEditor` can register the view model and `AddGameComponent` replaces
      `RegisterEditorGameComponent`.
- [x] Replace `EditorEnums` mechanically (89 references). Keep an `[Obsolete]` enum → id mapping for one release.
      It keeps call sites such as `Execute(EditorEnums.X)` compiling, with a warning, but not whole editor
      branches: a branch that adds an editor with its own `DependencyInjectionContainer` must turn that
      container into a plugin class.
- [x] The "which editor?" dialog shows display names. Every editor, not only the Tools menu ones, is named by
      a `MenuBar.Tools.<id>` key (`EditorNames.GetEditorName`), and the choice that opens none is
      `Dialog.ToolSelector.None`.
- [x] Fix the API name typos while nothing outside the repo depends on them (`AddExtention`, `EditorPriorites`).
- [x] The host finds built-in editors through the generated list instead of the array in
      `DependencyInjectionConfig`. The editor `ProjectReference`s are in registration order, and
      `Editors.Shared.Core`, which was only a transitive reference, is now listed first.

### Phase 2 — Editor wiring out of the host

- [x] The Reports menu and New AnimPack become menu registrations, and Tools sections become strings. The
      Touched Files submenu stays in the host's Reports menu, under the plugins' items.
- [x] The IPC server and the audio cache build become startup tasks. IPC reaches Kitbash through a capability
      interface, which removes the Ipc → Kitbasher reference. `AddStartupTask<T>()` registers an `IStartupTask`,
      and the host runs each on its own after the main window shows, so one that fails is logged and the rest
      still run. The host disposes the service provider on exit, which stops the IPC server. The capability is
      `IAcceptsImportedFile` in `Shared.Core.ToolCreation`: IPC imports into the last open editor that accepts
      the file, and opens a .wsmodel or .variantmeshdefinition in the editor that accepts imports of it.
- [x] Per-plugin settings. Move `ModelSaveDefaultsPerGame` into Kitbash's, with a one-time migration from the old
      field. `r.AddSettings<T>()` gives a plugin one settings type, stored under `Plugins.<plugin id>` and injected
      as `T`. Sections of plugins that aren't loaded, and top-level fields this version doesn't know, survive a
      save, and a section that fails to read is left as it is on disk. A settings type that implements
      `IMigratesRetiredSettings` takes over retired core fields the first time its section is created, which drops
      the old field on the next save. `KitbashSettings` stores the strategies as enums, by name.
- [x] Split the language files per plugin by key prefix with a script, keeping the CN translations. Add a test
      that every plugin has the same keys in every language. `Tools/split_language_files.py` goes by where the
      source uses each key rather than by prefix alone: one plugin's keys go to it, keys the host or several plugins
      use stay in the host, and only keys no source names in full follow their prefix. `LanguageFilesTests` checks
      the key sets, duplicates, that every key resolves once merged, and that every `{loc:Loc}` key exists.
- [x] Move the `App.xaml` converters into a Shared.Ui resource dictionary, and document which theme keys plugins
      may use. The converters are in `Shared.Ui/Common/ValueConverters/CommonConverters.xaml`, which `App.xaml`
      merges last, and the keys are listed in [plugin-theme-keys.md](plugin-theme-keys.md). The theme itself stays
      in the host.
- [x] Add an architecture test: `AssetEditor.dll` references no `Editors.*` assembly.
      `BuiltInPluginsTests.The_host_assembly_references_no_editor_assembly` fails on any reference to an assembly
      that declares a plugin or is named `Editors.*`/`Editor.*`. It caught a planted `typeof` of a Reports type.

### Phase 3 — Developer experience

- [x] Add `Samples/HelloEditor` to the .sln so CI builds it and contract breaks show up. It has a plugin class, a
      file editor, a 3D editor built on `EditorHostBase`, a language file and tests. It also uses `AddMenuItem`
      (a new Hello menu), `AddSettings` and `AddStartupTask`. The host doesn't reference it, so it isn't in the app,
      and its tests check its own language files because `LanguageFilesTests` only covers built-in plugins. Adding
      it showed that `split_language_files.py` gave the core Tools section keys to any plugin that names its own
      section key, which is now fixed.
- [x] `AssetEditorTestRunner` takes the plugins to load and boots core plus those only.
      `new AssetEditorTestRunner([new CscEditorPlugin()])` also boots any plugin whose assembly the given ones
      reference (such as Editors.Shared.Core's), dependencies first. The parameterless constructor still boots every
      built-in plugin, and the E2E tests keep it. The ten editor and core test projects now boot only their own
      plugin, or core alone. Nothing broke, so no editor needed a service from a plugin it doesn't reference. One VFX
      test also boots the shared editors plugin, because it opens a `.xml.material` in the Text Editor.
- [x] Write a developer guide in AiDocumentation, covering the contract, registration points, theme keys, testing
      and versioning: [the plugin developer guide](../docs/Documentation/PluginDeveloperGuide.html). Writing it found two items in this
      plan that aren't built: the help page URL, and the plugin's name and version in the exception report
      (`PluginInfo` has only `Id` and `Name`). The guide lists both as not built.

### Phase 4 — Loading plugins from a folder

- [x] Start with a spike, which can be done any time earlier. Drop a sample plugin with a XAML view, a DI service
      and a 3D component beside a published single-file build. Confirm it binds to the core assemblies inside the
      exe and its XAML loads. The rest of this phase and Phase 5 depend on this.
      Done 2026-12-03 with throwaway code: a host hook that `Assembly.LoadFrom`s one DLL, and a dev config in
      HelloEditor that opened both of its editors and reported what loaded. The published single-file exe loaded
      `Editors.HelloEditor.dll` from another folder into the default load context. Its references to Shared.Core,
      Editors.Shared.Core and the rest bound to the copies inside the exe (`Location` is empty), and a later
      `Assembly.Load("Editors.HelloEditor")` by name returned the loaded copy. Both editors opened, the 3D tab's XAML
      panel was in the visual tree, `HelloCubeComponent` drew (154 frames in 8 s), and the Hello menu and the tab
      names came from the plugin's own language file. With the plugin's whole bin folder dropped in, its own copies
      of the core DLLs were ignored, because the bundled ones are found first. So the loader only loads the
      entry DLL, and copies of core assemblies beside it are harmless dead weight.
- [x] `Editors/Plugin.props`: plugin projects reference core projects without copying them, generate
      `plugin.json`, and copy their build to the dev plugins folder. A plugin csproj sets `PluginId` (and optionally
      `PluginName`, `Version`, `PluginDependsOn`) and imports it. `ProjectReference`s default to `Private=false`.
      NuGet packages are copied (a class library copies none by default) except those named in the host's
      `obj/project.assets.json`, so the folder holds only the plugin's private packages. `plugin.json` takes the AE
      version from `<Version>` in `AssetEditor.csproj`. The build is copied to `DevPlugins/<PluginId>/` (gitignored),
      which the `AssetEditor (dev plugins)` launch profile puts in `ASSETEDITOR_PLUGIN_PATHS`. HelloEditor is built
      with it, and its folder holds only `Editors.HelloEditor.dll`, `.pdb`, `.deps.json` and `plugin.json`, which
      `HelloPluginManifestTests` checks.
- [x] Loader: plugin folders, `plugin.json`, dependency order, the built-for version, failure isolation, and a
      warning when a plugin replaces a core service. `AssetEditor/Services/Plugins`: `PluginDiscovery` finds the
      folders (`ASSETEDITOR_PLUGIN_PATHS` first, a relative entry being relative to the exe's folder, then
      `%USERPROFILE%\AssetEditor\Plugins`) and reads `DisabledPlugins` from the settings file before the services
      are built. `PluginLoader` registers every plugin, built-in ones too, on its own: it snapshots the service
      collection, and if the plugin throws, or reuses a plugin id or an editor id, it restores the snapshot exactly
      and records the plugin as Failed. Folder plugins come after the built-in ones, each after its `dependsOn`; a
      missing, failed or turned-off dependency, or a cycle, keeps a plugin out. A folder plugin whose DLL name is
      already loaded fails, since the default load context holds one assembly per name.
      `FolderPluginAssemblies` loads the entry DLL into the default context, with an `AssemblyDependencyResolver`
      per plugin for its private and native dependencies. The `PluginCatalog` singleton lists every plugin and what
      became of it. A plugin that registers a service core registers once, other than core's own registration of
      it, or removes one of core's, loads with a warning; adding to the lists core reads (3D components, dev
      configs, context menus, menu items, startup tasks and so on) doesn't count. The first run of that check
      flagged the BMD editor's `AddScoped<SelectionManager>()`, which repeats core's own registration, so identical
      registrations aren't flagged. `AssetEditorTestRunner` loads no folder plugin unless asked
      (`WithFolderPlugins`) and throws if any plugin fails. `FolderPluginTests` (E2E) loads the HelloEditor build
      from a temporary Plugins folder.
- [x] Settings > Plugins, with each plugin's enabled state saved in settings. A Plugins section at the end of the
      Settings window lists every `PluginRecord` in the `PluginCatalog`: name, version, built-for version, source
      (Built-in, or the last two folders with the full path as tooltip), and status with its message and warnings
      under it. Folder plugins have a checkbox that writes `ApplicationSettings.DisabledPlugins` on Save. Built-in
      ones show checked and can't be changed until Phase 5. A line saying changes apply on restart appears once a
      checkbox differs from startup, and one plain line says plugins have the same access as AE. The window now
      stops at the screen's height, scrolls and opens centred, because the list made it taller than a 1080p screen
      and Windows' default placement put the Save button off the bottom.
      `PluginListViewModelTests` (E2E) covers it.
      Later the list moved to a Plugins tab of its own, beside a General tab with the other settings, because the
      single page was still too tall.
      Then, after Blender's add-on details, a panel beside the list shows the selected plugin's description, where
      to find what it adds (worked out from its registrations), the file types it opens, author, versions, what it
      needs and what needs it, its folder, its status with any message, and Documentation and Open folder buttons.
      The description, author and help page come from the csproj (`PluginDescription`, `PluginAuthor`,
      `PluginHelpPage`) through plugin.json, so a turned-off plugin has them too. That covers the help page URL
      Phase 3 found missing; built-in plugins point at their page in `docs/Documentation`.
- [x] Clear AssetEditor folder leaves the `Plugins` folder alone. `ApplicationFolderCleaner` deletes each entry
      of `%USERPROFILE%\AssetEditor` except `Plugins`, and skips what it can't delete, such as the open log file.
      Before, one locked file stopped the delete partway through, silently.

### Phase 5 — All editors as plugins

Design (2026-12-03):
- Editors.Shared.Core stays inside the exe, as a normal `ProjectReference`. Every editor builds on it (EditorHost,
  SceneObjectEditor, the animation player), and its plugin registers services the 3D editors need, so it can't be
  turned off. The other 18 editor projects become folder plugins.
- The host lists them as `PluginReference`s, which become `ProjectReference`s with `ReferenceOutputAssembly="false"`:
  building or starting the host builds them, but nothing of theirs goes into the exe. Tested: with that metadata,
  Audio's NuGet packages (NAudio, EF Core Sqlite) leave the host's `project.assets.json`.
- The host's build mirrors each one's output into `<host output>\Plugins\<PluginId>\`, and its publish copies them to
  `<publish>\Plugins\<PluginId>\`, so a dev build and a release have the same layout. Plugins there are built-in:
  they register in the order the host lists them, before the user's plugins.
- One plugin uses another's assembly through `dependsOn`, which `Plugin.props` fills from the plugin's
  `ProjectReference`s to other plugin projects. The referenced plugin's DLL and NuGet packages aren't copied, so
  there's one copy of each, loaded from its own plugin's folder. That covers Kitbash → import-export, MusicDat,
  MusicProject and Reports → audio, and Reports → animation-pack-editor, without splitting any project.

- [x] Publish each built-in editor into `<install>\Plugins\<Name>\` and drop the host's editor
      `ProjectReference`s. The host's publish already does this for the updater (the `PublishUpdater` target).
      Build order comes from the solution.
      Done as designed above: `Plugin.props` mirrors each build into `<host output>\Plugins\<PluginId>\` from the
      build's own write list (`FileListAbsolute.txt`), and the host's `PublishBuiltInPlugins` target copies those
      folders. `PluginDiscovery.FindBuiltIn` reads them in the host's order. A listed plugin whose folder is missing
      shows as a failed built-in. Checked in a single-file publish: the plugins load, Audio, SuperView and PNG → DDS
      work.
      Found on the way: the SDK skips the single-file bundle step when the exe is up to date, and the publish
      then deletes the native DLLs beside the exe, so any second publish into one folder crashed at startup
      (`RegenerateSingleFileBundle` fixes it). And DirectXTexNet only looks for its native DLL beside the exe, so
      ImportExport loads it from its own folder (`DirectXTex.Helper`). Older releases lack that DLL too, so PNG →
      DDS probably already failed in them.
- [x] Decide how one plugin uses another's assembly: load order, and no duplicate copies. The test cases are
      MusicDat, MusicProject and Reports → Audio. Splitting Audio's `Shared/` into a library and moving the
      Reports converter into Shared.GameFormats may be simpler.
      `dependsOn`, no splits. `Plugin.props` reads the assets files of the host and of each referenced plugin
      project and leaves their packages out of the plugin's folder, so NAudio and the rest are only in audio's.
      Turning off audio turns off the three that use it.
- [x] Tests reference the editor projects they test, and E2E tests load all plugins.
      The four editor test projects reference their editor instead of the host's editors. Test.E2EVerification
      references all 18, and `BuiltInPluginFolderTests` checks the host's Plugins folder: manifests, `dependsOn`,
      and no DLL in two folders or beside the exe.
- [x] Users can disable built-in editors.
      Settings > Plugins gives every plugin with a folder an enable checkbox, so the 18 in the Plugins folder can
      be turned off and only Editors.Shared.Core's, inside the exe, can't. Their source shows as "Built-in", with
      the folder as a tooltip.

## Risks

- Plugins effectively depend on about 1,500 public types across Shared.*, GameWorld.Core and
  Editors.Shared.Core, with no stability promise. Plugins built outside upstream will need a rebuild most
  releases. The design contains the breakage rather than preventing it.
- The Phase 4 spike showed WPF plugins load into a single-file build. Two assemblies with the same simple name
  can't both load into the default load context, so two plugins can't ship an entry DLL of the same name.
- Core assemblies all have version 1.0.0.0, so a plugin built against another AE version always binds. A
  member it uses that's gone fails only when that code first runs (`MissingMethodException`), not at load.
- Plugins run with the user's full access; .NET has no sandbox.
