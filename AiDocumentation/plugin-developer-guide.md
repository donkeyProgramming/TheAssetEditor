# Writing an editor plugin

This guide is for someone building a new editor on a branch of this repo. It assumes C# and WPF but no knowledge of
AssetEditor (AE) internals. The design and the remaining work are in
[editor-plugins-plan.md](editor-plugins-plan.md).

A plugin is an assembly with one attribute and one class. It registers everything it needs itself: editors, file
rules, menu items, settings, strings, 3D components and startup work. Adding an editor in the repo touches only its
own folder, the .sln and one `PluginReference` in `AssetEditor/AssetEditor.csproj`.

## What works today, and what doesn't

| Works | Not built yet |
|---|---|
| Built-in plugins in the install's `Plugins` folder, and the user's plugins in other folders | |
| Every registration point below | |
| One plugin using another's code, through `dependsOn` (see "How editors talk to each other") | |
| Per-plugin settings, stored in `ApplicationSettings.json` | A Settings window page for plugin settings |
| Per-plugin `Language_*.json`, and failure isolation while registering | |
| Tests that boot core plus chosen plugins | |
| Settings > Plugins: version, built-for version, status, and turning any plugin off but the shared editors | |
| | A help page URL. Plugin name and version in the exception report |

## Start from the sample

`Samples/HelloEditor` is the template. Its plugin class registers a text editor for `.hello` files, a 3D editor on
`EditorHostBase` with its own 3D component, a menu item in a new menu, settings and a startup task. It has language
files in three languages and a test project. The sample is in the .sln, so CI
builds and tests it, but the host doesn't reference it, so it isn't in the app. Copy it, rename it, and delete what
you don't need.

For real-world examples, read these plugin classes:

| Plugin | Shows |
|---|---|
| `Editors/CscEditor/Editors.CscEditor/CscEditorPlugin.cs` | A file editor with its own 3D components |
| `Editors/SkeletonEditor/Editor.VisualSkeletonEditor/SkeletonEditorPlugin.cs` | A 3D editor on `EditorHostBase`, folder rules, dev configs |
| `Editors/Kitbashing/KitbasherEditor/KitbasherPlugin.cs` | Settings with a migration, windows, many services |
| `Editors/Reports/ReportsPlugin.cs` | Menu items only, plus a pack-tree context-menu item |
| `Editors/Ipc/IpcEditor/IpcPlugin.cs` | A startup task and no editor |

## Adding an editor in the repo

1. Create `Editors/<Name>/Editors.<Name>/Editors.<Name>.csproj`, targeting `net10.0-windows` with `UseWPF`. Set
   `PluginId` and import `Editors/Plugin.props` (see "Building a plugin"). Reference the core projects you use:
   `Shared.Core`, `Shared.Ui`, `Shared.GameFormats`, `Shared.EmbeddedResources`, `GameWorld.Core`, and
   `Editors.Shared.Core` for a 3D editor or the shared editor services. Don't set a different `AssemblyName`: the
   host finds plugins by project file name.
2. Put the plugin class and `[assembly: AssetEditorPlugin(...)]` in it, plus `Language_En.json`, `Language_Cn.json` and
   `Language_Fr.json` beside the csproj.
3. Add a test project, `Editors/<Name>/Test.<Name>/Test.<Name>.csproj`, which references the editor project and
   `Testing/Shared/Test.TestingUtility.csproj`. Keep the `Test.` prefix: `Directory.Build.props` embeds the
   `Language_*.json` of every project except the host and those named `Test.*`.
4. Add both projects to `AssetEditor.sln` under a solution folder (`dotnet sln add`).
5. Add one `PluginReference` to `AssetEditor/AssetEditor.csproj`, after any plugin whose project yours references.

That makes it a built-in plugin. The host doesn't reference its assembly: a `PluginReference` becomes a
`ProjectReference` with `ReferenceOutputAssembly="false"`, so building AE builds the plugin, but nothing of it goes into
the exe. `Plugin.props` mirrors its build into `Plugins/<PluginId>/` in the host's output folder, publishing AE copies
it to `Plugins/<PluginId>/` beside the exe, and AE loads it from there.

The order of the `PluginReference`s is the plugins' registration order. The `GenerateBuiltInPluginList` target writes
it into `BuiltInPlugins.PluginAssemblyNames`. The app registers the plugins in that order, each after the plugins it
depends on, and tests load them by name in list order, so list a plugin after the ones it uses
(`BuiltInPluginsTests` checks). Order decides:
- which plugin wins when two register the same service (the last registration wins a single resolve);
- whether `AddEditor` and `AddMenuItem` register your view model or command, or find it already registered;
- the order of editors within a Tools section, and of items within a menu;
- which file wins when two plugins define the same language key (the first, with a warning in the log).

`Editors.Shared.Core` is the one editor project inside the exe, as a normal `ProjectReference`
(`BuiltInPlugins.AssemblyNames`). Every editor builds on it, and its plugin registers the shared editor services, so
it registers before all the others and can't be turned off. Add new plugins at the end unless you need otherwise.

The host's own code must not use your types. The compiler drops a reference that the code doesn't use, and
`BuiltInPluginsTests.The_host_assembly_references_no_editor_assembly` fails if `AssetEditor.dll` references an
editor assembly.

## Building a plugin

Every plugin is built into a folder of its own and loaded from there, whether or not it's built-in. Import
`Editors/Plugin.props` in the plugin's csproj and set `PluginId`, as the sample does:

```xml
<PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <PluginId>hello</PluginId>                   <!-- required: the same id as PluginInfo.Id -->
    <PluginName>Hello Editor</PluginName>        <!-- optional: the AssemblyName by default -->
    <Version>1.0.0</Version>                     <!-- optional: the plugin's own version, 1.0.0 by default -->
    <PluginDependsOn>audio</PluginDependsOn>     <!-- optional: ids of plugins it needs, separated by ;, other than
                                                      those of the plugin projects it references -->
</PropertyGroup>
<Import Project="..\..\..\Editors\Plugin.props" />
```

A build then:
- writes `plugin.json` beside the DLL: the id, name, version, the AE version it was built against (read from
  `AssetEditor/AssetEditor.csproj`), the DLL's name and the dependencies. The host reads it before loading any of the
  plugin's code. A build without `PluginId` fails.
- leaves referenced projects out of the output. They're AE's own assemblies, which the host already has, or another
  plugin's, which loads from that plugin's folder. For a library only your plugin uses, set `Private="true"` on its
  `ProjectReference`.
- adds the `PluginId` of each plugin project it references to `dependsOn`.
- copies your NuGet packages, except those AE already has (any package in the host's `obj/project.assets.json`) and
  those a referenced project brings, which load from the host or from that plugin's folder. Building the plugin
  project on its own before those projects have been restored copies more, which works but makes the folder bigger.
- mirrors the files the build wrote into the folder AE loads the plugin from: `Plugins/<PluginId>/` in the host's
  output for a built-in plugin, otherwise `DevPlugins/<PluginId>/` at the repo root (gitignored). Set
  `CopyToDevPlugins` to `false` to skip the second. AE holds a loaded plugin's DLL open, so the copy only warns while
  AE is running with it.

For the sample, the folder holds `Editors.HelloEditor.dll`, its `.pdb` and `.deps.json`, and `plugin.json`.

To run AE with the plugins in `DevPlugins`, start it with the `AssetEditor (dev plugins)` launch profile, which sets
`ASSETEDITOR_PLUGIN_PATHS` to that folder. The profile gives it relative to the Debug exe's folder, because
`dotnet run` doesn't expand `$(ProjectDir)` in a launch profile. To hand a plugin to someone, give them its folder; it goes in
`%USERPROFILE%\AssetEditor\Plugins\<Name>\`.

Two assemblies with the same name can't both load, so keep the `Editors.<Name>` naming to avoid clashing with
another plugin.

## The plugin class

```csharp
[assembly: AssetEditorPlugin(typeof(Editors.Hello.HelloPlugin))]

namespace Editors.Hello
{
    public class HelloPlugin : AssetEditorPlugin
    {
        public static readonly EditorId HelloEditor = new("Hello_Editor");

        public override PluginInfo Info => new("hello", "Hello Editor");

        public override void ConfigureServices(IServiceCollection services)
        {
            services.AddScoped<HelloDocument>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar.AddEditor<HelloViewModel, HelloView>(HelloEditor, "Hello Editor")
                .AddExtension(".hello", EditorPriority.Default)
                .AddToToolsMenu("Hello");
        }
    }
}
```

- `[assembly: AssetEditorPlugin(typeof(T))]` names the class. Without it the assembly is skipped silently, and
  `BuiltInPluginsTests` fails for an assembly that defines a plugin class but doesn't name it.
- The class needs a public parameterless constructor, and the constructor shouldn't do any work.
- `PluginInfo(Id, Name)`: `Id` is a short kebab-case name (`"csc-editor"`, `"kitbash"`). It must be unique and must
  never change, because settings are keyed on it. `Name` is English.
- `ConfigureServices` adds services to the one shared `IServiceCollection`. `Register` adds editors, menus, settings
  and startup tasks. The host calls both for each plugin, in order, before it builds the service provider, so
  neither can resolve services.
- `AssetEditorPlugin` derives from `DependencyContainer`, which gives you three helpers:
  - `RegisterAllAsInterface<T>(services, lifetime)` registers every concrete `T` in your assembly as `T`.
  - `RegisterAllAsOriginalType<T>(services, lifetime)` registers each one as its own type.
  - `RegisterWindow<TWindow>(services)` registers a window with a factory.

Lifetimes: every open editor tab is its own DI scope (`ScopeRepository`). Scoped means one per editor tab, and
singleton means one for the whole app. Don't re-register a core service unless you mean to replace it for every
editor. Phase 4 will warn when a plugin does.

Registration may be conditional. `TwuiPlugin` adds its editor only when a debugger is attached.

## Registration points

### Editors: `AddEditor<TViewModel, TView>(id, englishName)`

`AddEditor` registers `TViewModel` as scoped unless it's already registered (by you, or by a plugin before you). It
returns an `EditorInfoBuilder`:

| Call | Rule |
|---|---|
| `.AddExtension(ext, priority)` | AE takes a file's extension as everything from the first `.` in its path, so `foo.anm.meta.xml` has `.anm.meta.xml`. Register the whole multi-part extension. When several editors match, the highest priority comes first (`EditorPriority.Low` 0, `Default` 50, `High` 100), and the "which editor?" dialog opens unless the caller named an editor. |
| `.ValidForFoldersContaining(text)` | Narrows the extension rules to paths that contain `text` (lower case). Any one rule is enough. |
| `.AddToToolsMenu(section)` | Shows the editor in the Tools menu, opened with no file. A section is a string: `ToolsMenuSection.Top`, `Audio`, `Animation` and `Misc` come first, in that order, and any other name follows, sorted by name. A section is titled by `MenuBar.Tools.Section.<name>`, or by the name itself. |
| `.AddGameComponent<T>()` | A 3D component for this editor's scope only. See [3D editors](#3d-editors). |

The view model implements `IEditorInterface` (`DisplayName`, `Close()`). Add these as the editor needs them, all in
`Shared.Core.ToolCreation`:
- `IFileEditor` (`CurrentFile`, `LoadFile`). AE calls `LoadFile` when it opens a file, and switches to the tab that
  already has the file open instead of opening it twice.
- `ISaveableEditor` (`Save`, `HasUnsavedChanges`). AE asks before closing a tab with unsaved changes.
- `IAcceptsImportedFile` (`CanImport`, `Import`). Other code, such as IPC, can send a file into an open editor.

WPF creates the view with its parameterless constructor, not through DI, and its `DataContext` is the view model. A
view model type belongs to one editor only, because AE looks up the view by view model type.

### Editor ids and names

`EditorId` is a struct that wraps a string. Expose your ids as `public static readonly` fields on the plugin class,
as `CscEditorPlugin.CscEditor` does. `BuiltInPluginsTests` checks that the registered editors are exactly the ids
the plugins declare. Ids must be unique across all plugins: today a duplicate throws at startup
(`EditorDatabase.Register`).

The Tools menu and the "which editor?" dialog name an editor by the language key `MenuBar.Tools.<id>`. The English
name passed to `AddEditor` is only the fallback. Put that key in your own language files.

To open an editor from code, create `OpenEditorCommand` through `IUiCommandFactory`. `Execute(id)` opens it with no
file, and `Execute(file, preferredEditor)` opens a file, skipping the dialog when the preferred editor can open it.

`EditorEnums` is obsolete. It has an implicit conversion to `EditorId` for one release, but new code shouldn't use it.

### 3D editors

Derive the view model from `EditorHostBase` (Editors.Shared.Core), take `IEditorHostParameters` in the constructor,
and register the editor with `EditorHostView` as its view:

```csharp
registrar.AddEditor<SkeletonEditorViewModel, EditorHostView>(SkeletonEditor, "Skeleton Tool")
```

`EditorHostView` shows the 3D world. Your own panel is the view type you return from `EditorViewModelType`: despite
the name, it's a view, which `HostTemplateSelector` creates. `EditorHostBase`'s constructor adds the 3D
components.

Register your editor's components with `.AddGameComponent<T>()` on its `AddEditor` entry. They're keyed by the view
model type, and `ComponentInserter` adds only the shared components plus those of the editor that owns the scope.
Don't register `IGameComponent` directly in `ConfigureServices`: that puts the component into every 3D editor, and
`EditorGameComponentsTests.An_editor_gets_no_other_editors_components` fails.

### Menu bar items: `AddMenuItem<TCommand>(menu, languageKey, execute, group)`

```csharp
registrar.AddMenuItem<Rmv2ReportCommand>(MainMenu.Reports, "MenuBar.Reports.Rmv2");
registrar.AddMenuItem<DeepSearchCommand>(MainMenu.Reports, "MenuBar.Reports.Search", group: "Search");
```

- `TCommand` is an `IAeCommand`. It's registered as transient unless it's already registered. The item creates it
  through `IUiCommandFactory` each time it's clicked and calls `execute`, or `Execute()` by default.
- Where items go depends on `menu`:

  | Menu | Items go |
  |---|---|
  | `MainMenu.File` | After Save, before Settings |
  | `MainMenu.View` | At the end |
  | `MainMenu.Reports` | At the top, above Touched Files |
  | `MainMenu.Help` | At the end |
  | Any other name | A new menu after Reports (before Debug), titled by `MenuBar.<name>` or the name itself |

- Items keep registration order. A rule separates one `group` from the next.
- `MainMenuItemsTests` checks that each item's text exists in every language, for the built-in plugins.

### Settings: `AddSettings<T>()`

```csharp
registrar.AddSettings<KitbashSettings>();   // then inject KitbashSettings
```

- One settings type per plugin. It's stored as JSON under `Plugins.<plugin id>` in `ApplicationSettings.json`, and
  `T` needs a parameterless constructor.
- Inject `T` to read and change it, and call `ApplicationSettingsService.Save()` to write it. You get the same
  object until the settings are loaded again.
- A section that fails to read gives you the defaults and is left as it is on disk. Sections of plugins that aren't
  loaded survive a save.
- To take over a field that core `ApplicationSettings` used to have, implement `IMigratesRetiredSettings`.
  `Migrate(RetiredSettingsFields)` runs once, when your section doesn't exist yet. `TryTake<T>(name, out value)`
  reads the old field and drops it on the next save. `KitbashSettings` is the example.
- There's no Settings window page for plugin settings yet.

### Startup work: `AddStartupTask<T>()`

`T : IStartupTask` is registered as transient. `Run()` is called once on the UI thread after the main window shows,
so anything slow belongs on a background task. Each task runs on its own: one that throws while being built or run
is logged, and the rest still run. To stop work on exit, make the service it starts `IDisposable`. The host
disposes the service provider when it closes. Examples: `IpcServerStartupTask`, `GameFilesAudioCacheStartupTask`.

### Pack-tree context menu

Register an `IPackFileContextMenuRegistration` singleton in `ConfigureServices`, and register its commands
(`IContextMenuCommand`) as services:

```csharp
services.AddTransient<RmvToTextCommand>();
services.AddSingleton<IPackFileContextMenuRegistration, ReportsPackFileContextMenuRegistration>();

public void Register(PackFileContextMenuRegistry registry) =>
    registry.RegisterPackFileContextMenuItem<RmvToTextCommand>(ContextMenuType.MainApplication, path: "Reports", priority: 50, ContextMenuCluster.Reports);
```

### Dev configs

An `IDeveloperConfiguration` opens files and overrides settings at startup for quick debugging. Register yours with
`RegisterAllAsInterface<IDeveloperConfiguration>(services, ServiceLifetime.Transient)`, and start AE with
`-devcfg <ClassName>`. While one is active, settings changes aren't saved.

## How editors talk to each other

Prefer not to reference another editor's project. If you need something from another editor, add a small interface
to core (`Shared.Core`, usually `Shared.Core.ToolCreation`) that the other editor implements. For example, IPC imports
into Kitbash through `IAcceptsImportedFile`, without a reference to Kitbasher: it looks for the last open editor that
accepts the file.

Where a plugin really needs another plugin's code, reference its project. `Plugin.props` then puts that plugin in
your `dependsOn`, and leaves its DLL and packages out of your folder. AE loads that plugin first, and your plugin
uses its assembly from that plugin's folder. Turning that plugin off turns yours off too. Kitbash uses Import and
Export this way, the two music editors and Reports use Audio, and Reports uses the Animation Pack Editor.

## Strings

- Each plugin has `Language_En.json`, `Language_Cn.json` and `Language_Fr.json` beside its csproj, each a flat JSON
  object of key → text. `Directory.Build.props` embeds them. `LocalizationManager` merges them with the host's
  files and, for any key the selected language lacks, falls back to English.
- Put every key in all three files. Translate Cn if you can. Fr holds the English text for now.
- Prefix keys with your editor's name (`CscEditor.Save`), plus `MenuBar.Tools.<id>` for each editor and
  `MenuBar.Tools.Section.<name>` for a new Tools section.
- In XAML, use `xmlns:loc="clr-namespace:Shared.Ui.Common;assembly=Shared.Ui"` and `Content="{loc:Loc Key}"`, in
  attribute form. In C#, inject `LocalizationManager` and call `Get("Key")`.
- If a branch merges keys into the host's `AssetEditor/Language_*.json`, run `python Tools/split_language_files.py`
  to move them to the plugin that uses them. `--check` only reports, and exits 1 if anything would move. A key your
  source never names in full, such as a Tools section title, stays in the plugin file that has it.
- `LanguageFilesTests` checks, for the host and every built-in plugin: the same keys in every language, no key
  defined twice, every key resolving once merged, and every `{loc:Loc}` or `.Get("...")` key in `AssetEditor`,
  `Editors`, `Shared` and `GameWorld` existing. `ToolsMenuEditorsTests` checks that every declared editor id has a
  name in every language.

## Theme

Your views are shown in the host's window, so a resource key your view doesn't define resolves against the host's
`App.xaml`. Use only the keys in [plugin-theme-keys.md](plugin-theme-keys.md). Anything else in the host's theme
can change without notice. Standard controls get the app's look from implicit styles with no key. Use
`DynamicResource` for brushes, so the view follows the theme. Converters come from Shared.Ui's
`CommonConverters.xaml`. If you need a key that isn't listed, copy it into your own resources or add it to the list.

## Testing

Boot core plus your plugin with `AssetEditorTestRunner` (Test.TestingUtility):

```csharp
var runner = new AssetEditorTestRunner([new CscEditorPlugin()]);
runner.CreateCaContainer();
var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute(CscEditorPlugin.CscEditor);
```

- The runner loads core (Shared.*, GameWorld.Core and the host's services) plus the plugins you pass. It also loads
  any plugin whose assembly they reference, such as `Editors.Shared.Core`, dependencies first. The parameterless
  constructor loads every built-in plugin, which is what the E2E tests use.
- Tests load plugins by assembly name, from the test's own folder, not from a `Plugins` folder. The host only builds
  the built-in plugins, so a test project references the projects of the plugins it tests (the E2E project
  references all of them).
- It swaps the 3D device for `WpfGameMock`, mocks the keyboard, the mouse and `IStandardDialogs` (`runner.Dialogs`),
  and has helpers to load packs (`LoadPackFile`, `LoadFolderPackFile`, `CreateOutputPack`). Use
  `GetRequiredServiceInCurrentEditorScope<T>()` and `ScopeRepository` to reach an editor's scoped services.
- Tests that need the game's files read the .packs from `WH3_DATA` and are skipped when it isn't set.
- `AssetEditorTestRunner.WithDependencies(plugins)` returns the list the runner boots, if you need to check it.
- The host builds editor views itself, so nothing exercises your XAML until the app runs. The sample's
  `The_views_load` test creates each view with its view model, which catches broken XAML or a missing resource
  early. Binding errors don't throw, so it doesn't catch those.
- If a test needs `Shared.Core` internals, you still need a line in `Shared/SharedCore/Shared.Core/Assembly.cs`
  (`InternalsVisibleTo`). The runner's helpers usually make that unnecessary.

The E2E project (`Testing/E2EVerification`) runs these checks over every built-in plugin, so a new plugin is checked
as soon as the host references it:

| Test | Checks |
|---|---|
| `BuiltInPluginsTests` | The plugin loads, its id is unique, its attribute names it, it's listed after the plugins it references, its declared editor ids are the registered ones, and the host doesn't reference it |
| `BuiltInPluginFolderTests` | The host's build put it in its `Plugins` folder, with a `plugin.json` that matches its class and depends on the plugins it references, and with no DLL another folder or the exe already has |
| `ServiceScopeValidation` | The whole DI graph builds with scope validation on |
| `ToolsMenuEditorsTests` | Every Tools menu editor opens with no file, and every editor has a name in every language |
| `EditorGameComponentsTests` | No editor gets another editor's 3D components |
| `LanguageFilesTests`, `MainMenuItemsTests` | Strings, as above |

These checks cover only the plugins the host references, so the sample is covered by its own tests.

## Loading from a folder

AssetEditor registers its plugins when it starts: the shared editors inside the exe, then the built-in plugins in the
`Plugins` folder beside the exe, then the user's:

- The `Plugins` folder beside the exe holds the built-in plugins. Only those `BuiltInPlugins.PluginAssemblyNames`
  lists are loaded from it, in that order, so one that a build of another branch left there is skipped. One that's
  listed but missing shows as failed.
- The user's plugins are in each folder in `ASSETEDITOR_PLUGIN_PATHS` (semicolon-separated), then `%USERPROFILE%\AssetEditor\Plugins`. A
  folder with a `plugin.json` is a plugin; otherwise each of its subfolders with one is, in name order. A relative
  entry in the variable is relative to the exe's folder, not the working directory, so a launch profile can point at
  the repo's dev plugins.
- `plugin.json` names the plugin's id (the same as `PluginInfo.Id`), name, version, the AE version it was built
  against, its DLL, and `dependsOn`, the ids of plugins it needs first, built-in ones included.
- Only the named DLL is loaded, into the default load context, so the plugin uses the core assemblies inside
  AssetEditor; copies of them beside it are ignored. Other DLLs it brings, managed or native, are found through its
  `.deps.json` or beside it. Its DLL name has to be unique: a plugin whose DLL name is already loaded fails.
- A plugin that throws in `ConfigureServices` or `Register`, or reuses a plugin id or an editor id, fails on its own.
  Everything it registered is removed, and startup goes on without it. The same goes for built-in plugins. The log
  has the exception, and Settings > Plugins shows the plugin as failed with the reason.
- A plugin turned off in Settings > Plugins isn't loaded, and nor are the plugins that need it. A plugin that needs
  one that failed or isn't installed, or that is part of a dependency cycle, fails.
- A plugin built for another AE version loads, with a warning. So does one that replaces or removes a service core
  registers (registering a 3D component, dev config, context menu item and the like only adds to core's, so it
  doesn't count). Warnings are in the log and in Settings > Plugins.
- Nothing unloads, so turning a plugin on or off takes effect the next time AssetEditor starts. A failure after
  startup, such as a `MissingMethodException` from a plugin built for another version, isn't contained: it shows in
  the exception window like any other error.

In tests, `AssetEditorTestRunner.WithFolderPlugins([folder])` boots the built-in plugins (by name) plus the plugins
in `folder`; the other constructors load nothing from folders. The runner throws if any plugin fails to register.

A native DLL a package loads from beside the exe won't find itself in a plugin folder. DirectXTexNet is one:
`TexHelper.Instance` only looks under `AppContext.BaseDirectory`, so Import and Export loads it through
`DirectXTex.Helper`, which points it at the copy in its own folder.

## Versioning

- There's no stable API. Plugins use about 1,500 public types across Shared.*, GameWorld.Core and
  Editors.Shared.Core, and any of them can change in a release. A plugin in this repo is fixed along with the change.
  A plugin kept on an unmerged branch needs a rebase and rebuild most releases.
- There's no SDK or NuGet package. Plugins build against the projects in this repo.
- A plugin's `plugin.json` records the AE version it was built against. A plugin built for another version still
  loads, with a warning; failures while it registers are contained to it (see "Loading from a folder"). The core
  assemblies all have version 1.0.0.0, so it always binds, and a member it uses that has gone only fails when that
  code first runs.
- Nothing plugin-related may become a second release asset or a release of its own. The updater requires exactly
  one asset.
