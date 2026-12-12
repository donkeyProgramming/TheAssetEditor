# Plan: sharing plugins

Let anyone publish an Asset Editor (AE) plugin from their own GitHub repo, list them all in one place, and install
them from Settings > Plugins.

How plugins are built and loaded is already done: see [editor-plugins-plan.md](editor-plugins-plan.md) and
[the plugin developer guide](../docs/Documentation/PluginDeveloperGuide.html).

## How it fits together

| Piece | What it is | Who looks after it |
|---|---|---|
| Plugin repos | One per plugin: source, and releases with a zip | Each author |
| Template repo, `TheAssetEditorGroup/TheAssetEditor-PluginTemplate` | HelloEditor with a build-and-release workflow, for authors to copy | AE maintainers |
| List repo, `TheAssetEditorGroup/TheAssetEditor-Plugins` | One small file per plugin, and a generated `plugins.json` | AE maintainers, mostly automated |
| Settings > Plugins > Browse | Reads `plugins.json`; installs, updates and removes | AE |

1. An author creates a repo from the template, pushes a version tag, and the workflow publishes a release.
2. They open one pull request on the list repo to add their plugin.
3. A scheduled job finds their later releases and updates `plugins.json`. They don't open another pull request.
4. AE downloads `plugins.json`, shows the list, and downloads the zip from the author's release.

This is closest to [Flow Launcher's plugin list](https://github.com/Flow-Launcher/Flow.Launcher.PluginsManifest).

## Step 0: put AE's MIT licence in the repo and the app (done, branch `formalize-mit-license`)

AE was already under MIT: the GitHub repo's About text says "This project is licensed under the terms of the MIT
license". Nothing in the repo or the app said so. This step only wrote that down; it didn't change the licence.

- [x] `LICENSE`, with the copyright line "Copyright (c) 2021 Ole Kristian Homelien and the AssetEditor contributors",
      and a link to it from the README.
- [x] `THIRD-PARTY-NOTICES.txt`, for the borrowed code and the NuGet packages AE ships.
- [x] Removed the header in 83 files that said the .NET Foundation licenses them.
- [x] **Help > About AssetEditor**: the version, copyright and licence, and buttons for GitHub, the licence and the
      notices. Both files ship beside the exe.
- [x] Replaced Extended.Wpf.Toolkit 5.0.0, whose licence only allows distribution to fewer than 10 users, with
      DotNetProjects.Extended.Wpf.Toolkit, an Ms-PL fork. The controls look and work the same.
- [ ] Ole to confirm the copyright line.
- [ ] Once this is on master and GitHub shows the licence by itself, change the repo's About text to describe AE.

## Step 1: build a plugin outside the AE repo (done)

HelloEditor builds, passes its tests and loads in AE from the template repo, with AE as a submodule. AE needed no
changes. What it took:

- [x] A `Directory.Build.props` in the plugin repo that says where the submodule is, imports AE's own one (for the
      embedded `Language_*.json` files) and puts `DevPlugins` in the plugin repo.
- [x] `run.cmd`, which builds AE and the plugin and starts AE with the plugin loaded.
- [x] Setup instructions. Six of AE's test files in `Data/Pharaoh_Pack` have paths of up to 194 characters, which go
      past Windows' 260-character limit inside a submodule, so Git needs `core.longpaths`.
- [ ] Try it by hand in a published AE: install the plugin, and check that both Hello editors look right.
- [ ] Move the submodule to the first AE release with the plugin system. v0.79.1-beta doesn't have it, so it's pinned
      to a commit on master. `plugin.json` says 0.79.0 until then, because that's still master's version.

## Step 2: the template repo (done)

- [x] The repo is a GitHub template, with a README, an MIT `LICENSE` and the tests. A repo made with "Use this template"
      keeps the submodule.
- [x] Release workflow: pushing a tag such as `v1.2.0` builds, tests and publishes a release with:
  - `<plugin id>-<version>.zip`, with `plugin.json` at its top level
  - `plugin.json` on its own, so the list can read it without opening the zip
- [x] It publishes nothing if the tag and the plugin's version differ, if the repo builds more than one plugin, or if
      the id has anything but letters, digits, dots, dashes and underscores. A version such as `1.2.0-beta` becomes a
      pre-release.
- [x] The steps are in two reusable workflows, `build-plugin.yml` and `update-asseteditor.yml`. They're in the list repo,
      because everything in the template gets copied into each plugin repo. Plugin repos call them on `main`, so a fix
      reaches every author, and so does a mistake.
- [x] A manually started "Update AssetEditor" workflow moves the submodule to the newest AE release on a new branch,
      builds, and opens a pull request, even if the build fails, so the author can fix the plugin there. Compiling
      doesn't prove that the plugin works, so the author still decides when to release.
- [ ] See it open a pull request. GitHub blocks that by default, and the organisation's settings don't allow it, so only
      the fallback has been tried: the run shows a link for opening it by hand.
- [ ] Run it for real once there's an AE release with the plugin system. It has only been tried with AE commits.

## Step 3: the list repo (done)

### What an author submits

One file, `plugins/<plugin id>.json`:

```json
{ "id": "hello", "repo": "someauthor/ae-hello-editor" }
```

### What AE reads

A generated `plugins.json`, served by GitHub Pages at
`https://theasseteditorgroup.github.io/TheAssetEditor-Plugins/plugins.json`. AE will have this address built in, so the
organisation and repo can't be renamed once Browse ships:

```json
{
  "schemaVersion": 1,
  "plugins": [
    {
      "id": "hello",
      "name": "Hello Editor",
      "author": "Some Author",
      "description": "Opens .hello files.",
      "repo": "https://github.com/someauthor/ae-hello-editor",
      "repoId": 123456789,
      "releases": [
        {
          "version": "1.2.0",
          "assetEditorVersion": "0.80.0",
          "entryAssembly": "HelloEditor.dll",
          "dependsOn": [],
          "published": "2027-01-15",
          "downloadUrl": "https://github.com/.../hello-1.2.0.zip",
          "size": 48213,
          "sha256": "..."
        }
      ]
    }
  ]
}
```

It keeps older releases, so people on an older AE can still get one that matches. Releases are sorted newest version
first, and pre-releases are left out. AE doesn't need `repoId` or `entryAssembly`: the list uses them to notice when
someone else takes over a deleted repo's name, and when two plugins have the same DLL name.

### What was built

How it works and how to look after it is in the list repo's README. `tools/plugin_list.py` does the work.

- [x] Pull request check: the repo is public and has an open-source licence, its latest release has the expected
      files, the id matches, and no listed or built-in plugin uses that id or DLL name.
- [x] Scheduled update, every three hours and after each merge: finds new releases, runs the same checks, records each
      zip's SHA-256, and publishes `plugins.json`. A plugin that can't be checked keeps its old entry, and an issue in the
      list repo says what's wrong until it's fixed.
- [x] If a listed release's zip changes, the list keeps the old hash and flags it. If a release is deleted, it leaves the
      list.
- [x] A web page made from the same file: https://theasseteditorgroup.github.io/TheAssetEditor-Plugins/
- [x] README with the rules, including Dalamud's rule for taking over an outdated plugin.
- [x] The sample plugin is listed, through a pull request.
- [x] VirusTotal scan of each new zip, with the list repo's `VIRUSTOTAL_API_KEY` secret. It's a basic safety net and
      doesn't prove a plugin is safe.

## Step 4: browse and install in AE (done, except trying it by hand)

Settings > Plugins already lists the installed plugins, with a details panel and on/off checkboxes. That becomes the
**Installed** tab, and stays the default. A second tab, **Browse**, shows the plugins in `plugins.json`.

### Browse tab

- A search box, and a list with name, author, version, the AE version it was built for, and status: not installed,
  installed, or update available.
- A details panel with the description, dependencies, a link to the repo, and an Install, Update or Remove button.
- The existing line saying that plugins run with the same access as AE. No confirmation popup.
- The list downloads when the tab is opened, not when AE starts, with a Refresh button. AE keeps the last copy. If the
  download fails, it shows that copy and says so.
- **Which release it offers:** the newest one built for this AE version. Otherwise, the newest built for an older one,
  with the same warning that the Installed tab gives. Never one built for a newer AE.

### Installing, updating and removing

A loaded plugin can't be unloaded, so all three finish at the next start, as turning a plugin on or off does today:

1. Download the zip and check its SHA-256 against the list.
2. Unpack it in `%USERPROFILE%\AssetEditor\PluginChanges\`, and check that its `plugin.json` has the expected id and
   version.
3. Do the same for any plugin it depends on that isn't built in or already installed. If one fails, none are installed.
4. List the change under "Restart AssetEditor to finish", below both tabs, with a Cancel button.
5. At the next start, before AE looks for plugins, `PluginInstaller.ApplyPending` moves the unpacked folders into
   `%USERPROFILE%\AssetEditor\Plugins\<plugin id>\`, and the replaced and removed ones out of it.

If a step fails, the old version stays or goes back, and the Plugins page says why.

AE only updates or removes plugins in `%USERPROFILE%\AssetEditor\Plugins\`. It leaves built-in plugins and dev builds
alone. Removing a plugin keeps its settings. If other plugins need it, AE names them and asks first. Plugins that aren't in
the list can be removed on the Installed tab.

### What was built

- [x] Reading `plugins.json` and choosing the release to offer: `PluginList`.
- [x] Download, check and staging: `PluginListService` and `PluginInstaller`.
- [x] Applying staged changes at startup, also after one that stopped halfway: `PluginInstaller`.
- [x] The Browse tab, with its text in all three `Language_*.json` files: `PluginBrowserViewModel` and
      `PluginChangesViewModel`.
- [x] **Install from file**, for a zip from outside the list. It uses the same staging, without the hash check.
- [x] Installed the sample from the live list and loaded it, in a test with the real settings page.
- [ ] Try it by hand in a published build: install, update and remove the sample plugin.

## Step 5: launch

- [x] A plugin on the list: the sample.
- [x] Update the plugin developer guide: start from the template, how to publish, and how to get listed.
- [x] Add a help page for installing plugins: `docs/Documentation/Plugins.html`.
- [x] Write down what to do for plugins after each AE release: "After each AE release" in the plugin developer guide.
- [ ] Release an AE with the plugin system, do those steps for the first time, and announce it.

## Order

- Announcing any of this has to wait for an AE release with the plugin system.
- Steps 3 and 4 can be built in parallel once the format of `plugins.json` is agreed.
- Sharing already works after step 3, with people unzipping plugins by hand. Step 4 makes it convenient.

Nothing here may add files or releases to the AE repo's own releases: the updater expects exactly one asset, and tags
that are version numbers.

## Decisions needed

| Question | Recommendation |
|---|---|
| Whose name goes in the copyright line? | Ole and the AssetEditor contributors. |
| Where do the template and list repos live? | Decided: the `TheAssetEditorGroup` GitHub organisation, as `TheAssetEditor-PluginTemplate` and `TheAssetEditor-Plugins`. |
| Must listed plugins be open source? | Yes. Otherwise nobody can check them, or rebuild them once the author leaves. |
| Should AE check for plugin updates at startup? | Not at first. Check when the Browse tab is opened. |

## Not planned

- Reviewing plugins by hand. Playnite and Obsidian both struggled to keep up with it.
- Automatic updates, ratings, download counts, or extra list URLs. Install from file covers plugins outside the list.
- A stable plugin API or an SDK package. Plugins will still usually need a rebuild for each AE release.
