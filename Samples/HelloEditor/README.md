# HelloEditor

A sample plugin to copy when starting a new editor. It has:

- `HelloPlugin.cs`: the plugin class, with every registration point used once.
- `TextEditor/`: a file editor for `.hello` files, which opens from the pack tree and from the Tools menu.
- `SceneEditor/`: a 3D editor built on `EditorHostBase`, with its own 3D component (`HelloCubeComponent`).
- `Language_{En,Cn,Fr}.json`: the plugin's strings.
- `Test.HelloEditor/`: tests that boot core plus this plugin only.

The sample is in `AssetEditor.sln`, so CI builds and tests it, but `AssetEditor.csproj` doesn't reference it, so it
isn't part of the app. To try it in the app, add a `ProjectReference` to it in `AssetEditor.csproj`.

See [AiDocumentation/plugin-developer-guide.md](../../AiDocumentation/plugin-developer-guide.md).
