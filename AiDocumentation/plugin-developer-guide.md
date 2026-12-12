# Writing an editor plugin

This guide is for developers, people or coding agents, who are adding an editor or tool to AssetEditor (AE). It
assumes you know C# and WPF, but not how AE works inside. Plugins are built against AE's source: either in a clone of
this repo, or in a repo of their own that has this one as a submodule. There's no SDK or NuGet package.

## What a plugin is

A plugin is a .NET assembly that contains one plugin class. That class registers everything the plugin adds to AE:
editors, file types, menu items, settings, strings, 3D components and work to do at startup. The host's code doesn't
mention your plugin, so you add an editor without editing the host's code, its language files or Shared.Core.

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

### Kitbash interaction providers

A modeling plugin declares `<PluginDependsOn>kitbash</PluginDependsOn>` in its project and uses the
`Editors.KitbasherEditor.Interactions` namespace from `Editors.KitbasherEditor`. Register the provider in
`ConfigureServices` with `services.AddKitbashInteractionProvider<MyProvider>()`. The overload taking a
diagnostic ID and `Func<IServiceProvider, IKitbashInteractionProvider>` calls the factory inside the host's
exception boundary and passes the viewport's service scope. Give each provider a stable, unique `Id` and
return the current modeling setting from `IsEnabled`. AE calls `Create` for each Kitbash viewport, so store
gesture state in the returned interaction. Call context methods on the viewport's UI thread.
The input types shared with navigation (including `MouseButton`, `ViewportModifiers` and
`ViewportPointerCaptureMode`) are in `GameWorld.Core.WpfWindow.Input`. Rebuild plugins against this host.

Keyboard events run in WPF preview routing when the 3D control itself holds keyboard focus. Return `true`
on a key's initial down event to own the key until release. While the modeling provider is active, AE
suppresses native window-level `Q`, `W`, `E`, and `R` tool hotkeys throughout the tab. Text controls and
editable combo boxes keep their own WPF input. Use the event's logical position and modifier snapshot,
including modifiers already held when the viewport acquired focus. `Text` reports a WPF text commit.
During a model pointer lease, `Ctrl+V` reads Unicode clipboard text once and delivers a `Paste` event.
An unclaimed `Ctrl+Z` tries the tab's undo history. Kitbash has no native Redo button or global redo shortcut.
With an interaction plugin active and keyboard focus on the 3D viewport, `Ctrl+Shift+Z` tries Kitbash redo
when the plugin leaves the key unclaimed. Plugins can also call `context.TryRedo()` directly.

Call `context.FocusViewport()` after a toolbar action or after a dropdown closes to return keyboard focus
to the active Kitbash viewport. It returns whether keyboard focus was acquired. `Update` also supplies
the latest `LogicalPosition` for passive hover while a toolbar or another control has focus. Use
`IsPointerOverViewport` to show hover feedback such as a circle brush. `IsPointerAvailable` continues to
indicate whether a modeling gesture can use the pointer.

Use `context.TryAcquirePointer` to start a model gesture from either a hotkey or a button press. Pass
`ContinuousWrap` for relative motion across viewport edges or `UntilRelease` for ordinary screen
coordinates. For both modes, dispose the returned lease when the gesture finishes. An ongoing navigation
drag owns the pointer until it finishes. The model lease blocks camera scrolling and presets and
isolates the confirmation click, including its release. `TryBeginHandleDrag` offers a hit on an AE
transform handle before native dragging starts. Return `false` to let AE use its normal drag.
Use `context.SetNativeGizmoSuppressed(true)` while a tool such as circle selection is active. This hides
native handles and pauses native gizmo updates and hit tests. `context.IsNativeGizmoSuppressed` reads
the current state. The sidebar Move, Rotate and Scale commands restore native handles and send
`OnInterrupted(KitbashInterruption.NativeToolSelected)`. Clear the plugin's circle mode in that callback.

Use `GetSelection`, `GetSelectableMeshes` and `TryGetMeshPose` to read the selected meshes, posed
world-space vertices and topology. `MeshEdge` uses sorted endpoint indices. Face indices are offsets
into the triangle index buffer, in multiples of three. `TryPickSelection` produces a replacement draft
for the current selection mode from a point, box, circle or lasso in logical coordinates. Set `XRay`
to include occluded and back-facing geometry. A provider can merge that draft with the current selection
before passing it to a selection session. Edge selection supports point and box gestures when the
provider leaves those gestures unclaimed.

Use `TryBeginSelection` or `TryBeginTransform` to start a single preview transaction. A selection draft
replaces the full selection. A transform delta gives absolute translation, rotation and scale in world
space around the request's starting pivot. `TryCommit` records one undo/redo entry if the result changed.
`Cancel` or `Dispose` restores the baseline. `TrySetSelectionMode` records a mode change in the same
history. If an interaction undo or redo fails, AE reports the error and keeps the entry for retry.
Undoing across a legacy command clears the redo branch because that command cannot be replayed.
When the host returns to native tools, any valid edge selection becomes the corresponding unique vertex
selection on the same mesh.

Use `BuildOverlay` to add world lines or logical screen lines, circles and text. It also runs for passive
hover. In edge mode, AE draws the editing mesh's base edges and highlights the selected and active edges.
Calling `HighlightSelectionThroughGeometry` places the highlights, and the base edges in edge mode, on
the through-geometry overlay.

`CreateViewportWidget` can return a new WPF control for the right side of the top tool row. The host
removes it on detach. Call `context.SetViewportStatus(string? text)` to show plain WPF text above the
viewport, for example an expression being entered. This status does not receive clicks. Pass `null` or
an empty string to collapse it. The host clears it when it interrupts a gesture or detaches the provider.

When multiple providers are enabled, the viewport uses native input and logs the editor ID and every
conflicting provider ID once per combination. The host discards an overlay batch if its callback fails.
A provider exception logs an error, cancels the uncommitted preview and releases the model pointer lease.
The host excludes the failing provider for that viewport's lifetime. Focus loss, capture loss and tab
switching interrupt any active gesture. Use `OnInterrupted` to clear the interaction's own gesture
state and `Dispose` to release its resources. Other tabs and the viewport navigation provider keep their
own lifetimes.

This example binds `B` to edge mode when the current selection identifies an editable mesh.

```csharp
using Editors.KitbasherEditor.Interactions;
using GameWorld.Core.Components.Selection;
using Microsoft.Xna.Framework.Input;

// In the plugin's ConfigureServices method:
// services.AddKitbashInteractionProvider<EdgeModeProvider>();

public sealed class EdgeModeProvider : IKitbashInteractionProvider
{
    public string Id => "example.edge-mode";
    public bool IsEnabled => true;
    public IKitbashInteraction Create(KitbashInteractionContext context) => new EdgeMode(context);

    private sealed class EdgeMode(KitbashInteractionContext context) : IKitbashInteraction
    {
        public bool TryHandleInput(in KitbashInputEvent input) =>
            input.Kind == KitbashInputKind.KeyDown && input.Key == Keys.B &&
            context.TrySetSelectionMode(GeometrySelectionMode.Edge);

        public bool TryBeginHandleDrag(in KitbashHandleHit hit) => false;
        public void Update(in KitbashViewportFrame frame) { }
        public void BuildOverlay(KitbashOverlayBuilder overlay) { }
        public void OnInterrupted(KitbashInterruption reason) { }
        public void Dispose() { }
    }
}
```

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

### Settings

```csharp
registrar.AddSettings<HelloSettings>();   // then inject HelloSettings where you need it
```

- One settings class per plugin, with a parameterless constructor. AE stores it as JSON in the user's
  `ApplicationSettings.json`, under `Plugins.<plugin id>`.
- Inject the class to read or change it, and call `ApplicationSettingsService.Save()` to write it to disk.
- If the stored settings can't be read, you get the defaults, and the stored copy is left as it is.
- The Settings window has no page for plugin settings yet, so give the user another way to change them, such as a
  panel in your editor.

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

### Dev configs

An `IDeveloperConfiguration` opens files and changes settings at startup, to speed up debugging. Register yours with
`RegisterAllAsInterface<IDeveloperConfiguration>(services, ServiceLifetime.Transient)` and start AE with
`-devcfg <ClassName>`. While a dev config is active, AE doesn't save settings changes.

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

## Not built yet

- A page in the Settings window for plugin settings.
- The plugin's name and version in the exception report.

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
