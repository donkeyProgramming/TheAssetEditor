# To do for 0.81

What was left for later during the 0.80 release (published 2026-12-14). Tick things off here as they're done.

## Planned

- [x] **PR #415, more model and animation formats (Ole).** Open points are in the [review comment](https://github.com/donkeyProgramming/TheAssetEditor/pull/415#issuecomment-7681003592). Ole fixed them all; merged for 0.81, with the missing-skeleton warning changed to say that saving keeps the skeleton name.
- [x] ~~**Show ION in the game lists again.**~~ Decided 2026-12-17: ION stays hidden unless a debugger is attached, and stays out of the release notes.
- [x] **New program icon.** The hand-drawn, transparent `AssetEditorIcon.png` replaced the old one, and `AssetEditorIcon.ico` is rebuilt from it with every size from 16 to 256 pixels.
- [x] **Remove the `Samples` folder.** The sample plugin belongs in the [template repo](https://github.com/TheAssetEditorGroup/TheAssetEditor-PluginTemplate). First:
  - [x] Bring the template up to date. Only the copy in `Samples` shows the panel, the settings view, the Count files command, the keyboard shortcut, and the pack tree icon, tooltip and Create menu entry. Done as version 1.2.0 on the template's `sample-catch-up` branch, which still has to be pushed, merged and released.
  - [x] Give `Testing/E2EVerification/FolderPluginTests.cs` another plugin to load. It uses the sample to test loading plugins from a folder. It now loads `Testing/FolderTestPlugin`.
  - [x] Change the plugin developer guide, which says to copy `Samples/HelloEditor` for a built-in editor.
  - [x] Take both projects out of `AssetEditor.sln`, and the reference out of `Test.E2EVerification.csproj`.

## Saving and data

- [x] A model whose skeleton file is missing gets an empty skeleton name when it's saved. The name the meshes were loaded with is kept.
- [x] Kitbash: changes in the material and texture panels don't mark the tab as unsaved, so closing it doesn't ask. The Mesh panel's name, pivot, vertex type and LOD setting had the same problem, and are fixed too.
- [x] SuperView: saving a META file reloads another pack's version when that pack overrides it.
- [x] Saving a `.frg` as text clears each entry's comment and Ignore flag. They are now `Comment` and `Ignore` attributes on each entry, written only when set.
- [x] Music Project Editor: a project that was renamed while open is saved back to its old path, as a second file.
- [x] "Clear AssetEditor Folder" also deletes the saved plugin list.

## Plugins

- [x] Say so at startup when a plugin fails to load. Now it's only marked Failed under Settings > Plugins.
- [x] A plugin's 3D component that can't be created stops every 3D editor from opening. It's logged and left out.

## Display and smaller things

- [x] Pressing `*` on the game packs in the file tree freezes AssetEditor, because it opens about a million files. `*` is ignored on a node with more than 5,000 below it.
- [x] Kitbash save dialog: "Num Polygons" shows the number of vertices divided by 3 (`LodGroupNodeViewModel.cs`).
- [x] Rename and Delete are listed twice in the file tree's right-click menu.
- [x] 3D view: the command message overlaps the statistics. Command and light messages now show at the bottom left.
- [x] The first underscore is missing from names in the animation player, batch export and the META fields. The Texture Viewer's format (`BC7_UNORM`) too.
- [x] SuperView and other fragment lists name Warhammer II `.frg` slots from 501 up one off. Only the display is wrong. Each AnimPack is read with the game of the pack it's in.
- [x] glTF import refuses 16-bit PNG normal and material maps when converting from Blender's layout. Every 16-bit PNG was refused, base colour and masks too; all import now.
- [x] Compressed PFH6 packs opened under a game that uses PFH5 would be misread. No such packs are known, except Troy's, which work. PFH5 packs under a later game had the same problem; both read by the pack's own version now.
