# Writing an editor plugin

This guide is for developers, people or coding agents, who are adding an editor or tool to AssetEditor (AE). It
assumes you know C# and WPF, but not how AE works inside. Plugins are built against AE's source: either in a clone of
this repo, or in a repo of their own that has this one as a submodule. There's no SDK or NuGet package.

## What a plugin is

A plugin is a .NET assembly that contains one plugin class. That class registers everything the plugin adds to AE:
editors, file types and their icons, menu items and shortcuts, side panels, pack-tree tooltips and new-file templates,
settings and their page, strings, 3D components and work to do at startup. The host's code doesn't mention your
plugin, so you add an editor without editing the host's code, its language files or Shared.Core.

AE ships its own editors as plugins. Each one is built into its own folder under `Plugins\` beside the exe, and AE
loads it from there at startup. Settings > Plugins lists every plugin, with its version and status, and lets the
user turn plugins off.

There are two kinds of plugin:

- **Built-in plugins** live in this repo, under `Editors/`, and ship with every release. Most new editors should be
  built-in plugins: open a pull request for yours.
- **Folder plugins** are built the same way, but AE doesn't ship them. Their authors publish them from their own repos,
  and users install them in Settings > Plugins > Browse. Use this for something too niche to merge, or that you want to
  release on your own schedule.

## Quick start: a plugin in your own repo

Make a repo from the [plugin template](https://github.com/TheAssetEditorGroup/TheAssetEditor-PluginTemplate), which is the
HelloEditor sample with AE as a submodule. Its README covers setting it up, trying it, making it yours, publishing a
release, getting it listed, and moving it to a new AE. The rest of this guide applies to it too, except that paths such as
`Editors/Plugin.props` are in the `TheAssetEditor` submodule.

## Quick start: a plugin in this repo

1. Copy `Samples/HelloEditor` to `Editors/<Name>/` and rename it: the folders, the projects (`Editors.<Name>` and
   `Test.<Name>`), the namespaces, the plugin class and `PluginId`. The sample registers a text editor for `.hello`
   files, a 3D editor, a menu item, settings and a startup task. Delete the parts you don't need.
2. Add both projects to `AssetEditor.sln` (`dotnet sln add`).
3. To make it a built-in plugin, add a line at the end of the `PluginReference` list in `AssetEditor/AssetEditor.csproj`:

   ```xml
   <PluginReference Include="..\Editors\<Name>\Editors.<Name>\Editors.<Name>.csproj" />
   ```

   To keep it as a folder plugin for now, skip this step and start AE with the `AssetEditor (dev plugins)` launch
   profile instead (see [Folder plugins](#folder-plugins)).
4. Build and start AE. Your editor is in the Tools menu, and in Settings > Plugins.
5. Run the tests: your own test project, and `Testing/E2EVerification`, which checks every built-in plugin.

These existing plugins are good examples:

| Plugin class | Shows |
|---|---|
| `Editors/CscEditor/Editors.CscEditor/CscEditorPlugin.cs` | A file editor with its own 3D components |
| `Editors/SkeletonEditor/Editor.VisualSkeletonEditor/SkeletonEditorPlugin.cs` | A 3D editor on `EditorHostBase`, folder rules, dev configs |
| `Editors/Kitbashing/KitbasherEditor/KitbasherPlugin.cs` | Settings with a migration, extra windows, many services |
| `Editors/Reports/ReportsPlugin.cs` | Menu items only, plus a pack-tree context-menu item |
| `Editors/Ipc/IpcEditor/IpcPlugin.cs` | A startup task and no editor |

## The project

A plugin's csproj targets `net10.0-windows` with `UseWPF`, sets `PluginId`, and imports `Editors/Plugin.props`:

```xml
<PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <PluginId>hello</PluginId>                   <!-- required, and the same as PluginInfo.Id -->
    <PluginName>Hello Editor</PluginName>        <!-- optional; defaults to the assembly name -->
    <Version>1.0.0</Version>                     <!-- optional; the plugin's own version, 1.0.0 by default -->
    <PluginDescription>Says hello.</PluginDescription>  <!-- what it's for, in English -->
    <PluginAuthor>Your name</PluginAuthor>       <!-- optional -->
    <PluginHelpPage>https://example.com/hello</PluginHelpPage>  <!-- optional; a web address, or a path relative to the plugin's folder -->
</PropertyGroup>
<Import Project="..\..\..\Editors\Plugin.props" />
```

Settings > Plugins shows the description, author and help page beside the list when the user selects the plugin,
along with where to find what it adds, which AE works out from what it registers. Every built-in plugin needs a
description. A built-in plugin's help page is its page in AE's own help, `..\..\docs\Documentation\<Page>.html`,
because the plugin's folder is `Plugins\<PluginId>\` beside the exe.

Reference the core projects you use: `Shared.Core`, `Shared.Ui`, `Shared.GameFormats`, `Shared.EmbeddedResources`,
`GameWorld.Core`, and `Editors.Shared.Core` for a 3D editor or the shared editor services.

Naming rules:
- Name the project `Editors.<Name>` and don't set a different `AssemblyName`. AE finds built-in plugins by project
  file name, and two plugins can't load assemblies with the same name.
- Name the test project `Test.<Name>`. `Directory.Build.props` embeds the `Language_*.json` files of every project
  except the host and those named `Test.*`.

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

- The `[assembly: AssetEditorPlugin(...)]` attribute names the plugin class. Without it AE ignores the assembly.
- The class needs a public parameterless constructor that does no work.
- `PluginInfo(id, name)`: the id is a short kebab-case name such as `"csc-editor"`. It must be unique, and it must
  never change, because the user's settings are stored under it. The name is in English.
- `ConfigureServices` adds your services to AE's single service collection. `Register` adds editors, menu items,
  settings and startup tasks. AE calls both before it builds the service provider, so neither can resolve a
  service.
- `AssetEditorPlugin` has three registration helpers:
  - `RegisterAllAsInterface<T>(services, lifetime)` registers every concrete `T` in your assembly as `T`.
  - `RegisterAllAsOriginalType<T>(services, lifetime)` registers each one as its own type.
  - `RegisterWindow<TWindow>(services)` registers a window with a factory.
- Registration can depend on conditions. `TwuiPlugin` adds its editor only when a debugger is attached.

**Lifetimes.** Every open editor tab is its own DI scope, so a scoped service exists once per tab, and a singleton
once for the whole app. Don't register a service that core already registers, unless you mean to replace it for
every editor. A plugin that does so still loads, but Settings > Plugins shows a warning for it.

## Registering editors

`registrar.AddEditor<TViewModel, TView>(id, englishName)` registers an editor. It also registers `TViewModel` as
scoped, unless something has already registered it. Chain these calls on the result:

| Call | What it does |
|---|---|
| `.AddExtension(ext, priority)` | Opens files with this extension. AE takes the extension as everything from the first `.` in the file's path, so `foo.anm.meta.xml` has `.anm.meta.xml`: register the whole multi-part extension. When several editors can open a file, the one with the highest priority is listed first (`EditorPriority.Low`, `Default` or `High`) and AE asks the user which to use. |
| `.ValidForFoldersContaining(text)` | Only opens files whose path contains `text` (lower case). |
| `.AddToToolsMenu(section)` | Lists the editor in the Tools menu, where it opens with no file. Use `ToolsMenuSection.Top`, `Audio`, `Animation` or `Misc`, or any other name for a new section. A new section goes after the standard ones and is titled by the language key `MenuBar.Tools.Section.<name>`. |
| `.AddGameComponent<T>()` | Adds a 3D component to this editor only. See [3D editors](#3d-editors). |

The view model implements `IEditorInterface` (`DisplayName` and `Close()`), plus any of these that apply, all in
`Shared.Core.ToolCreation`:

- `IFileEditor` (`CurrentFile`, `LoadFile`): AE calls `LoadFile` when the user opens a file. If the file is already
  open, AE switches to that tab instead of opening it again. AE also closes the editor when the file is deleted or its
  pack is closed, and opens the file again in a new editor when something else changes it. It asks first if there are
  unsaved changes or the pack is being closed.
- `IMultiFileEditor` (`OpenFiles`, `ReloadFile`): for an editor that opens files itself, has several open, or shows more
  than its file, as Super View does. It closes with the pack of any of its files, after asking, and stays open when one
  is deleted. AE calls `ReloadFile` when one changes. Publish the global `EditorFilesOpenedEvent` after opening files.
- `ISaveableEditor` (`HasUnsavedChanges`): AE asks the user before closing a tab with unsaved changes. AE never saves
  for the editor, so give it its own save button or command. Before the editor itself opens another file or starts a new
  one, ask with `UnsavedChangesGuard.MayReplace(this)` (inject it): true when there is nothing to lose or the user agrees.
- `IAcceptsImportedFile` (`CanImport`, `Import`): other code, such as IPC, can send a file into an open editor.

WPF creates the view with its parameterless constructor, not through DI, and sets the view model as its
`DataContext`. Each view model type can belong to only one editor, because AE finds the view from the view model
type.

**Editor ids.** An `EditorId` wraps a string that must be unique across all plugins. Declare your ids as
`public static readonly` fields on the plugin class, as the example does. The Tools menu and the "which editor?"
dialog show the editor's name from the language key `MenuBar.Tools.<id>`; the English name you pass to `AddEditor`
is used only when that key is missing.

**Opening an editor from code.** Create `OpenEditorCommand` through `IUiCommandFactory`. `Execute(id)` opens the
editor with no file, and `Execute(file, preferredEditor)` opens a file in that editor without asking the user.

`EditorEnums` is obsolete and will be removed. Use the `EditorId` fields on the plugin classes instead.

### 3D editors

For an editor with a 3D view, derive the view model from `EditorHostBase` (in Editors.Shared.Core), take
`IEditorHostParameters` in its constructor, and register `EditorHostView` as the view:

```csharp
registrar.AddEditor<SkeletonEditorViewModel, EditorHostView>(SkeletonEditor, "Skeleton Tool")
```

`EditorHostView` shows the 3D scene. Your own panel beside it is the type that your view model's
`EditorViewModelType` property returns. Despite the property's name, that type is a view.

Register your editor's 3D components with `.AddGameComponent<T>()`, never as `IGameComponent` in
`ConfigureServices`: that would put the component into every 3D editor.

### Viewport navigation providers

A plugin can supply camera controls for an existing 3D editor. Implement `IViewportNavigationProvider` from
`GameWorld.Core.Components.Navigation` and register it in the plugin's `ConfigureServices` method.

```csharp
services.AddScoped<IViewportNavigationProvider, MyNavigationProvider>();
```

Give the provider a stable, unique `Id`. Use `Supports(EditorId)` to identify the editors it supports and expose
the current user setting through `IsEnabled`. AE reevaluates both checks while the viewport is open, so the
setting can switch controls live. Keep the checks inexpensive and free of side effects.

`Create(ViewportNavigationContext)` returns a new `IViewportNavigation` for that viewport. Keep gesture and
transition state in the strategy. AE calls `ApplyInitialCameraState` when the viewport opens with that strategy
active. Live switches preserve the visible camera. Implement `RequestView`, `FrameBounds`, and `Reset` for
the corresponding editor actions. `CancelTransition` stops pending motion without changing the camera, and
`Dispose` releases the strategy's resources when it is detached.

`Update(in ViewportNavigationFrame)` runs before the model tools. Pointer coordinates and deltas are in WPF
logical units. Use the modifier snapshot on a button or key transition when handling that event. Check
`IsPointerAvailable` before using pointer input and clear gesture state when `InputGeneration` changes.
Request capture through `context.TryCapturePointer` during `Update` on the initiating button press.
`UntilRelease` keeps the gesture captured and `ContinuousWrap` also wraps the pointer for continuous motion.
AE releases capture on button release, input interruption, or strategy detach.

AE uses native navigation when no provider matches or when multiple enabled providers match the same editor.
It logs the conflicting IDs once per viewport. AE logs exceptions from navigation callbacks, restores the
camera, and excludes the faulting provider for the lifetime of that viewport. A newly opened viewport can
try the provider again.

## Registering other things

### Menu items

```csharp
registrar.AddMenuItem<Rmv2ReportCommand>(MainMenu.Reports, "MenuBar.Reports.Rmv2");
registrar.AddMenuItem<DeepSearchCommand>(MainMenu.Reports, "MenuBar.Reports.Search", group: "Search");
```

The command is an `IAeCommand`. AE creates it each time the item is clicked and calls `Execute()`, or the `execute`
action you pass. The second argument is the language key for the item's text. Items appear in registration order,
with a separator between groups. Where they go depends on the menu:

| Menu | Items go |
|---|---|
| `MainMenu.File` | After Save, before Settings |
| `MainMenu.View` | At the end |
| `MainMenu.Reports` | At the top, above Touched Files |
| `MainMenu.Help` | At the end |
| Any other name | A new menu before Debug, titled by the key `MenuBar.<name>` |

**Shortcuts.** Pass `shortcut: "Ctrl+Shift+H"` (any text WPF's `KeyGestureConverter` reads, such as `"F6"`) to run
the item with a key anywhere in the main window. The menu shows the key beside the item. A focused control that
handles the key itself, such as a text box or an editor's own key binding, gets it first.

- Text WPF can't read, or a letter without Ctrl or Alt, fails the plugin's registration with the text in the message.
- When two items ask for the same key, the one registered first gets it. Keys AE uses itself
  (`MainMenuShortcuts.Reserved`, now Ctrl+Shift+F) are never given out. An item that doesn't get its key still works
  from the menu, and Settings > Plugins shows a warning for its plugin.

### Side panels

```csharp
registrar.AddPanel<HelloPanelViewModel, HelloPanelView>("hello-panel", "Hello.Panel.Title");
```

A panel is a tab below the pack tree, with a splitter between them, for a tool that isn't an editor tab: a list,
a preview, a set of quick actions. Each panel has a checkbox in the View menu, after Toggle pack file explorer.
Panels start shown, and AE remembers which ones the user hid.

- The id must be unique across plugins and must never change, because AE stores it in the user's settings. A
  plugin that reuses another plugin's panel id fails to load, as with editor ids.
- The language key is the tab's title and the View menu item's text.
- AE registers the view model as scoped, unless you already registered it, and creates it in the main window's scope,
  so there is one for the whole app. It can use the main scope's services, such as `IUiCommandFactory`.
- The view needs a parameterless constructor. AE creates it the first time the panel is shown, with the view model as
  its `DataContext`. If either can't be created, the panel shows why, and the log has the exception.
- With no panel shown, the pack tree has the whole column, as before. Hiding the pack tree hides the panels too.

### Settings

```csharp
registrar.AddSettings<HelloSettings>();                      // then inject HelloSettings where you need it
registrar.AddSettings<HelloSettings, HelloSettingsView>();   // the same, with a page in Settings > Plugin settings
```

- One settings class per plugin, with a parameterless constructor. AE stores it as JSON in the user's
  `ApplicationSettings.json`, under `Plugins.<plugin id>`. Public properties with a getter and a setter are stored.
- Inject the class to read or change it, and call `ApplicationSettingsService.Save()` to write it to disk. Every
  service gets the same object.
- If the stored settings can't be read, you get the defaults, and the stored copy is left as it is.
- To take over a setting that used to be in core's `ApplicationSettings`, implement `IMigratesRetiredSettings`.
  `KitbashSettings` is the example.

**A settings page.** With a view type, the Settings window gets a Plugin settings tab, which lists every plugin that
has a page, by name. The view is a WPF control with a parameterless constructor; AE creates it the first time the
user selects the page. Its `DataContext` is a copy of the settings, so bind to the settings class's properties.
Save in the Settings window copies the values into the live settings object and writes them to disk; closing the
window without saving drops the copy. A copy the user didn't change isn't applied, so settings that couldn't be read
stay on disk as they are. If the view's constructor throws, the page shows the error instead. Settings > Plugins
lists the page under where to find the plugin. `HelloSettingsView` in the sample is a minimal page.

### Startup tasks

`registrar.AddStartupTask<T>()` registers an `IStartupTask`. AE calls its `Run()` once, on the UI thread, after the
main window opens, so start anything slow on a background task. If a task throws, AE logs the exception and runs the
others. To stop work when AE closes, make the service that does it `IDisposable`. Examples:
`IpcServerStartupTask`, `GameFilesAudioCacheStartupTask`.

### Pack-tree context menu

Register an `IPackFileContextMenuRegistration` singleton, and its commands (`IContextMenuCommand`), in
`ConfigureServices`:

```csharp
services.AddTransient<RmvToTextCommand>();
services.AddSingleton<IPackFileContextMenuRegistration, ReportsPackFileContextMenuRegistration>();

// In ReportsPackFileContextMenuRegistration:
public void Register(PackFileContextMenuRegistry registry) =>
    registry.RegisterPackFileContextMenuItem<RmvToTextCommand>(ContextMenuType.MainApplication, path: "Reports", priority: 50, ContextMenuCluster.Reports);
```

### Pack tree: file icons, tooltips and new files

```csharp
// In Register
registrar.AddFileIcon(".hello", "Icons/hello.png");
registrar.AddNewFileTemplate("Hello.NewFile", ".hello", () => Encoding.UTF8.GetBytes("Hello!"), defaultName: "greeting");

// In ConfigureServices
services.AddTransient<IPackFileTooltipProvider, HelloTooltipProvider>();
```

**File icons.** The icon is a path to an image built into your DLL as a Resource (`<Resource Include="Icons\hello.png" />`
in the csproj), or an absolute URI (`pack://`, `file:///`). It's shown 12 pixels wide. The extension starts with a dot
and may have several parts. The longest matching extension wins; if two plugins register the same one, the first wins
and AE logs a warning. An image that fails to load is logged once, and the file keeps the plain icon.

**Tooltips.** An `IPackFileTooltipProvider` (in `Shared.Ui.BaseDialogs.PackFileTree`) describes a file when the mouse
rests on it in the pack tree:

- `CanDescribe(fullPath)` is a cheap check on the path in the pack, with backslashes. AE looks the file up only when a
  provider says yes.
- `GetTooltip(file, fullPath)` returns a string, an `ImageSource` (shown at most 256×256), other WPF content, or null.
- AE asks on the UI thread each time the tooltip opens, never while it builds the tree, so keep it quick: read only
  what you need, as `DataSource.PeekData` does.
- Providers are asked in registration order, and the first that returns content wins. One that throws is logged and
  skipped. Folders get no tooltip.

**New-file templates.** Each template is an item in the pack tree's Create menu, after Create Folder, on folders and
pack roots of packs that can be edited. AE asks for a name, suggesting `defaultName` plus the extension, and adds the
extension if the user leaves it out. It refuses names that aren't valid or are already taken in that folder, then calls
`createContent` and adds the file. The language key is the item's text.

### Importers and exporters

The Import and Export windows, opened from the pack tree's context menu, list every `IImporterViewModel` and
`IExporterViewModel` registered in DI, from any plugin. Both interfaces are in `Editors.Shared.Core.ImportExport`, so
reference Editors.Shared.Core. Register them in `ConfigureServices`:

```csharp
services.AddTransient<IExporterViewModel, DdsToPngExporterViewModel>();
services.AddTransient<IImporterViewModel, PngToDdsImporterViewModel>();
```

- An exporter turns a pack file into a file on disk. `CanExportFile` returns `NotSupported` to stay out of the list
  for a file, and `HighPriority` to be the one selected when the window opens. `Initialize` gets the file before the window shows the exporter's settings, and `Execute` writes the
  output. An exporter that also implements `IViewProvider<TView>` (Shared.Ui) shows that view as its settings.
- An importer turns a file on disk into pack files. `InputExtensions` fill the file picker's filter, and the
  window lists the importers whose `CanImportFile` isn't `NotSupported` for the picked file (`HighPriority` selects
  it when the window opens). `Execute` runs on a background thread and returns an `ImportResult`. Report progress through the
  `IProgress<TaskProgress>` it's given, and set `SupportsCancellation` if it watches the token.
- The Texture and glTF import and export plugins are the examples.

### Dev configs

An `IDeveloperConfiguration` opens files and changes settings at startup, to speed up debugging. Register yours with
`RegisterAllAsInterface<IDeveloperConfiguration>(services, ServiceLifetime.Transient)` and start AE with
`-devcfg <ClassName>`. While a dev config is active, AE doesn't save settings changes.

## Using AE's services

Inject these into your view models, commands and services. All are in Shared.Core unless noted.

| Service | Use it to |
|---|---|
| `IPackFileService` | Find files (`FindFile`, `FindAllWithExtention`), read the loaded packs, and add, save, move, rename or delete files in them |
| `IFileSaveService` | Save bytes to the editable pack, asking where when needed (`Save`, `SaveAs`, `SaveOpenFile`) |
| `IStandardDialogs` | Show message boxes, the system file and folder dialogs, a text-input dialog and the exception window |
| `IUiCommandFactory` | Create commands, such as `OpenEditorCommand` |
| `ILongRunningTaskRunner` | Run long work behind a progress window. See [Long work](#long-work) |
| `IEventHub`, `IGlobalEventHub` | Hear about changes. See [Events](#events) |
| `LocalizationManager` | Get text by language key (`Get`) |
| `ApplicationSettingsService` | Read core settings, such as the game's folder, and save settings |

For logging, create a logger with `Logging.Create<T>()` and write with `_logger.Here().Information(...)`. AE's log
and the exception report include it.

### Events

AE publishes an event when something changes, so editors don't need to poll. Subscribe with
`Register<TEvent>(this, handler)` and stop with `UnRegister(this)`.

- **`IEventHub`** is scoped: each editor tab has its own, and AE drops its subscribers when the tab closes. Use it in
  anything that belongs to an editor. `Publish` reaches only that tab; `PublishGlobalEvent` reaches every hub.
- **`IGlobalEventHub`** is for singletons. A subscriber stays registered, and stays alive, until it calls
  `UnRegister`.
- The pack events are in `Shared.Core.PackFiles.Events`: a pack added, removed or reloaded, the editable pack
  changed, files added, updated, removed or renamed, folders removed or renamed, a pack saved, and files changed on
  disk. `EditorFilesOpenedEvent` (in `Shared.Core.ToolCreation`) says an editor opened files.
- If a handler throws, AE logs the exception and goes on to the next handler. The publisher never sees it. The
  exception is an `IQuestionEvent` such as `BeforePackFileContainerRemovedEvent`, which asks subscribers before
  something happens: a handler that throws stops it.
- Your own events are plain records. To talk to another plugin through events, put the record in Shared.Core, as
  [Using another plugin's code](#using-another-plugins-code) describes for interfaces.

### Long work

`ILongRunningTaskRunner` runs work on a background thread behind a modal progress window, with a progress bar
and a Cancel button. Call it from the UI thread:

```csharp
var containers = _packFileService.GetAllPackfileContainers();   // read on the UI thread

var result = await _taskRunner.RunAsync(_localization.Get("Hello.CountFiles.Title"), (progress, token) =>
{
    // On a thread-pool thread
    var count = 0;
    for (var i = 0; i < containers.Count; i++)
    {
        token.ThrowIfCancellationRequested();
        progress.Report(new TaskProgress(_localization.Get("Hello.CountFiles.Status"), containers[i].Name, i, containers.Count));
        count += containers[i].GetAllFiles().Count;
    }
    return Task.FromResult(count);
});

if (result.Status == TaskRunStatus.Failed)
    _standardDialogs.ShowExceptionWindow(result.Exception!);
```

- `TaskProgress(Status, Detail, Completed, Total)`: a `Total` of 0 or less shows a bar with no known length.
  Report as often as you like, from any thread; the window shows the latest report every 100 ms.
  `TaskProgress.IsReportStep` limits a loop to about a hundred reports.
- The work runs on a thread-pool thread, so it mustn't touch WPF objects. `Dispatcher.Invoke` from the work is
  fine. Work that isn't asynchronous returns `Task.FromResult(value)`.
- The result's `Status` is `Completed`, `Cancelled` or `Failed`. `Value` is set only when the work completed.
- Cancel, Escape and closing the window only signal the token. The result is `Cancelled` only if the work then
  throws `OperationCanceledException`; work that returns normally is `Completed`, so it can report what it did
  before the user cancelled. Pass `canCancel: false` to hide the Cancel button.
- The runner never throws the work's exception and never shows it. A failure comes back as `Failed` with its
  `Exception`; decide what the user sees.
- `IAeCommand.Execute` isn't asynchronous. The sample's `HelloCountFilesCommand` has an `ExecuteAsync` for tests
  and an `async void Execute` that awaits it.
- In tests, `runner.TaskRunner` runs the work inline and records each run's title, progress reports and result.
  Set `CancelAfterReports` to press Cancel after that many reports.

## Strings

Every piece of text the user sees comes from a language file. Each plugin has its own.

- Put `Language_En.json`, `Language_Cn.json` and `Language_Fr.json` beside the plugin's csproj. Each is a flat JSON
  object of key and text. Put every key in all three. Translate the Chinese if you can; the French file holds
  English text for now.
- Start keys with your editor's name (`CscEditor.Save`). Also add `MenuBar.Tools.<id>` for each editor, and
  `MenuBar.Tools.Section.<name>` for a new Tools section.
- In XAML, add `xmlns:loc="clr-namespace:Shared.Ui.Common;assembly=Shared.Ui"` and write
  `Content="{loc:Loc Key}"`. It only works as an attribute. In C#, inject `LocalizationManager` and call
  `Get("Key")`.
- If two plugins define the same key, the first one loaded wins and AE logs a warning.
- If your branch adds keys to the host's `AssetEditor/Language_*.json`, run `python Tools/split_language_files.py`
  to move them into the plugin that uses them. With `--check` it only reports what would move.

## Theme

Your views are shown in AE's window, so a resource your view doesn't define comes from AE's theme. Use only the
keys listed in [plugin-theme-keys.md](plugin-theme-keys.md): the others can change without notice. Standard controls
get AE's look on their own. Use `DynamicResource` for brushes, so your view follows the theme when the user changes
it. For a key that isn't listed, copy it into your own resources, or add it to the list in a pull request.

## Using another plugin's code

Avoid depending on another editor if you can. To call into another editor, add a small interface to
`Shared.Core` (usually `Shared.Core.ToolCreation`) and have that editor implement it. For example, IPC sends files
to Kitbash through `IAcceptsImportedFile`, without referencing Kitbash.

If you need another plugin's code, add a `ProjectReference` to its project. `Plugin.props` then records that your
plugin depends on it, and leaves its DLL and packages out of your plugin's folder. AE loads that plugin before
yours, and turning it off turns yours off too. Kitbash uses Import and Export this way. For a built-in plugin, list
your `PluginReference` after the plugins you use. A test checks the order.

## Testing

Boot core plus your plugin with `AssetEditorTestRunner` from `Testing/Shared/Test.TestingUtility.csproj`:

```csharp
var runner = new AssetEditorTestRunner([new CscEditorPlugin()]);
runner.CreateCaContainer();
var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute(CscEditorPlugin.CscEditor);
```

- The runner loads core and the plugins you pass, plus any plugin they reference, such as the shared editors.
- It replaces the 3D device with a test one, mocks the keyboard, mouse and dialogs (`runner.Dialogs`), and has
  helpers to load packs (`LoadPackFile`, `LoadFolderPackFile`, `CreateOutputPack`). To reach an editor's scoped
  services, use `GetRequiredServiceInCurrentEditorScope<T>()`.
- Tests that need the game's files read the .packs from the folder in the `WH3_DATA` environment variable, and skip
  when it isn't set.
- Nothing runs your XAML until AE shows it. Copy the sample's `The_views_load` test, which creates each view with
  its view model and catches broken XAML or a missing resource. It doesn't catch binding errors.

Once your plugin is built-in, the tests in `Testing/E2EVerification` check it too:

| Test | Checks |
|---|---|
| `BuiltInPluginsTests` | It loads, its id is unique, its attribute names its plugin class, it's listed after the plugins it uses, its declared editor ids are the ones it registers, and the host doesn't reference its assembly |
| `BuiltInPluginFolderTests` | Its folder under the host's `Plugins`, its `plugin.json` (with a description, and a help page that exists), and no DLL that another folder or the exe already has |
| `ServiceScopeValidation` | The whole DI graph builds with scope validation on |
| `ToolsMenuEditorsTests` | Every Tools menu editor opens with no file, and every editor has a name in every language |
| `EditorGameComponentsTests` | No editor gets another editor's 3D components |
| `LanguageFilesTests`, `MainMenuItemsTests` | Every key is in all three languages, defined once, and every key the code uses exists |

## Folder plugins

Every plugin, built-in or not, is built into a folder of its own. The build writes the DLL, its `.pdb` and
`.deps.json`, any NuGet packages that AE doesn't already have, and `plugin.json`. That file holds the plugin's id,
name, version, the AE version it was built against, its DLL's name, and the ids of the plugins it depends on. AE
reads it before loading any of the plugin's code.

- **Trying a plugin during development.** Each build of a plugin that isn't built-in also copies its folder to
  `DevPlugins/<PluginId>/` at the repo root (gitignored). Start AE with the `AssetEditor (dev plugins)` launch
  profile to load the plugins there. AE keeps a loaded plugin's DLL open, so rebuild with AE closed.
- **Giving a plugin to someone.** Zip its folder. They choose the zip with **Install from file** in Settings > Plugins >
  Browse, and restart AE. To share it with everyone, publish it from its own repo and
  [add it to the list](https://github.com/TheAssetEditorGroup/TheAssetEditor-Plugins#add-your-plugin).
- **Installing, updating and removing.** A loaded plugin can't be unloaded, so AE prepares these changes in
  `%USERPROFILE%\AssetEditor\PluginChanges` and makes them at the next start (`PluginInstaller`). It only changes plugins
  in `%USERPROFILE%\AssetEditor\Plugins`, not built-in ones or dev builds.
- **Where AE looks.** First the built-in plugins in `Plugins\` beside the exe, then each folder in the
  `ASSETEDITOR_PLUGIN_PATHS` environment variable (separated by `;`), then `%USERPROFILE%\AssetEditor\Plugins`. A
  folder with a `plugin.json` is a plugin; otherwise AE looks for plugins in its subfolders.
- **A native DLL.** A package that looks for its native DLL beside the exe won't find it in your plugin's folder.
  DirectXTexNet is one; see `DirectXTex.Helper` in Import and Export for the workaround.

## When a plugin fails

- If a plugin throws while it registers, or reuses a plugin id or editor id, AE removes everything it registered
  and starts without it. Settings > Plugins shows it as failed, with the reason, and the log has the exception.
- A plugin that depends on one that failed, is missing or is turned off isn't loaded.
- Exceptions from viewport navigation callbacks are logged and isolated to that viewport, which falls back to
  native navigation. Other exceptions during plugin use can appear in AE's exception window.
- The exception window and its copied report name the plugins whose code is in the stack trace, the current
  editor's plugin, and every loaded plugin that doesn't come with AE, with their versions and folders. A plugin
  owns its plugin class's assembly and every assembly loaded from its folder. When a folder plugin is in the stack
  trace, the error text starts with "In plugin: <name> <version>", so users know to report it to you.
- Turning a plugin on or off takes effect the next time AE starts.

## Versions and compatibility

- AE has no stable API for plugins. A plugin can use any of about 1,500 public types in Shared.*, GameWorld.Core and
  Editors.Shared.Core, and any of them can change in a release. Built-in plugins are fixed along with the change. A
  folder plugin will usually need a rebuild against each new release.
- AE loads a plugin built for another version, with a warning in Settings > Plugins. If it uses something that has
  since changed, it fails when that code first runs (a `MissingMethodException`), not when it loads.
- A plugin must not become a second asset in an AE release, or a release of its own in this repo: the updater requires
  exactly one asset per release.

### After each AE release

For AE's maintainers:

1. Update `built-in.json` in the [list repo](https://github.com/TheAssetEditorGroup/TheAssetEditor-Plugins#for-maintainers),
   so that no listed plugin can take the id or DLL name of a new built-in one.
2. Run **Actions > Update AssetEditor** in the template repo, merge the result, and publish a new version of the sample.
   This also shows whether the workflows that plugin authors use still work.
3. Tell plugin authors that the release is out, and which changes to Shared.*, GameWorld.Core and Editors.Shared.Core are
   likely to break plugins. The same workflow in their own repos shows whether their plugin still builds.

## How built-in plugins are built

You don't need this to write a plugin, but it explains the build and the tests.

- A `PluginReference` in `AssetEditor.csproj` becomes a `ProjectReference` with `ReferenceOutputAssembly="false"`.
  Building AE builds the plugin, but none of its code goes into the exe. `Plugin.props` copies the plugin's build to
  `Plugins/<PluginId>/` in the host's output folder, and publishing AE copies those folders beside the exe.
- The host's code must not use a plugin's types. A test fails if `AssetEditor.dll` references an editor assembly.
- The order of the `PluginReference` lines is the order in which AE registers the plugins. The build writes it into
  `BuiltInPlugins.PluginAssemblyNames`. The order decides which plugin wins when two register the same service (the
  last), the order of editors in a Tools section and of items in a menu, and which language file wins for a
  duplicate key (the first).
- `Editors.Shared.Core` is the one editor project built into the exe. Every editor builds on it, so it registers
  first and can't be turned off.
- Tests load plugins by assembly name from the test's own output folder, not from a `Plugins` folder, so a test
  project references the plugin projects it tests.
