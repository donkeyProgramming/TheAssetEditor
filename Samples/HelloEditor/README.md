# HelloEditor

A sample plugin to copy when starting a new editor. It has:

- `HelloPlugin.cs`: the plugin class, with every registration point used once.
- `TextEditor/`: a file editor for `.hello` files, which opens from the pack tree and from the Editors menu. The main menu's
  Save, Save As, Undo, Redo, Copy, Paste and Delete work on it, and it adds an Edit menu item of its own.
- `SceneEditor/`: a 3D editor built on `EditorHostBase`, with its own 3D component (`HelloCubeComponent`).
- `Panel/`: a side panel below the pack tree, which the View menu shows and hides.
- `Language_{En,Cn,Fr}.json`: the plugin's strings.
- `Test.HelloEditor/`: tests that boot core plus this plugin only.

The sample is in `AssetEditor.sln`, so CI builds and tests it, but `AssetEditor.csproj` doesn't reference it, so it
isn't part of the app. It's built as a folder plugin with `Editors/Plugin.props`: each build writes `plugin.json` beside
the DLL and copies the plugin to `DevPlugins/hello/` at the repo root. To try it in the app, start AssetEditor with the
`AssetEditor (dev plugins)` launch profile, which loads the plugins in `DevPlugins`, or add a `PluginReference` to
it in `AssetEditor.csproj` to make it a built-in plugin.

See the [plugin developer guide](../../docs/Documentation/PluginDeveloperGuide.html), or [on the web](https://donkeyprogramming.github.io/TheAssetEditor/Documentation/PluginDeveloperGuide.html).
