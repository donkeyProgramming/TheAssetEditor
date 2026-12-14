# To do for 0.81

What was left for later during the 0.80 release (published 2026-12-14). Tick things off here as they're done.

## Planned

- [ ] **PR #415, more model and animation formats (Ole).** Open points are in the [review comment](https://github.com/donkeyProgramming/TheAssetEditor/pull/415#issuecomment-7681003592).
- [ ] **Show ION in the game lists again.** 0.80 hides it unless a debugger is attached. Undo that (25d5b2ac2) when #415 is ready.
- [ ] **New program icon**, possibly `AssetEditor/AssetEditorIcon2.png`. Not decided, and nothing uses the file yet. The icon is used in two places: `AssetEditorIcon.ico` for the exe, and `AssetEditorIcon.png` for the windows and the About window.
- [ ] **Remove the `Samples` folder.** The sample plugin belongs in the [template repo](https://github.com/TheAssetEditorGroup/TheAssetEditor-PluginTemplate). First:
  - [ ] Bring the template up to date. Only the copy in `Samples` shows the panel, the settings view, the Count files command, the keyboard shortcut, and the pack tree icon, tooltip and Create menu entry.
  - [ ] Give `Testing/E2EVerification/FolderPluginTests.cs` another plugin to load. It uses the sample to test loading plugins from a folder.
  - [ ] Change the plugin developer guide, which says to copy `Samples/HelloEditor` for a built-in editor.
  - [ ] Take both projects out of `AssetEditor.sln`, and the reference out of `Test.E2EVerification.csproj`.

## Saving and data

- [ ] A model whose skeleton file is missing gets an empty skeleton name when it's saved.
- [ ] Kitbash: changes in the material and texture panels don't mark the tab as unsaved, so closing it doesn't ask.
- [ ] SuperView: saving a META file reloads another pack's version when that pack overrides it.
- [ ] Saving a `.frg` as text clears each entry's comment and Ignore flag.
- [ ] Music Project Editor: a project that was renamed while open is saved back to its old path, as a second file.
- [ ] "Clear AssetEditor Folder" also deletes the saved plugin list.

## Plugins

- [ ] Say so at startup when a plugin fails to load. Now it's only marked Failed under Settings > Plugins.
- [ ] A plugin's 3D component that can't be created stops every 3D editor from opening.

## Display and smaller things

- [ ] Pressing `*` on the game packs in the file tree freezes AssetEditor, because it opens about a million files.
- [ ] Kitbash save dialog: "Num Polygons" shows the number of vertices divided by 3 (`LodGroupNodeViewModel.cs`).
- [ ] Rename and Delete are listed twice in the file tree's right-click menu.
- [ ] 3D view: the command message overlaps the statistics.
- [ ] The first underscore is missing from names in the animation player, batch export and the META fields.
- [ ] SuperView and other fragment lists name Warhammer II `.frg` slots from 501 up one off. Only the display is wrong.
- [ ] glTF import refuses 16-bit PNG normal and material maps when converting from Blender's layout.
- [ ] Compressed PFH6 packs opened under a game that uses PFH5 would be misread. No such packs are known, except Troy's, which work.
