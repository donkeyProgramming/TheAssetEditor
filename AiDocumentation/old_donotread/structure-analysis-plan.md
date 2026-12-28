# Structure Analysis Plan

## Goal

Draw Asset Editor's structure as Mermaid diagrams and use them to find structural problems: dependencies that
point the wrong way, cycles, code in the wrong assembly, classes that do too much, and hidden coupling between
plugins. Finding problems is the point; the diagrams are the tool for it and the evidence for each finding.

Done means:
- A findings document in `AiDocumentation/` with diagrams embedded, each finding ranked and backed by file/line
  references that were checked by reading the code.
- The scripts that generate the graphs are kept, so the diagrams can be regenerated after changes instead of
  going stale.
- No code changes. Fixes are decided per finding afterwards, each on its own branch.

## Principles

- **Generate graphs, don't hand-draw them.** Hand-drawn structure diagrams are wrong by the next merge. Every
  dependency diagram comes from a script; only flow diagrams (layer 3) are written by hand.
- **A graph edge is a lead, not a finding.** Each candidate is confirmed by reading the code that creates the
  edge. Some edges will be deliberate (e.g. Editors.Audio is a shared audio library, so editors depending on it is
  fine).
- **Keep diagrams readable.** Mermaid becomes unreadable past roughly 40 nodes. Large graphs get clustered
  (subgraphs per folder/namespace) or split, and the problem edges are highlighted with `linkStyle`/`classDef`
  instead of left for the reader to spot.

## Layer 1: project graph

Source: `ProjectReference` entries in every `.csproj` (about 35 non-test projects, plus tests drawn separately).

Diagram: one flowchart, projects grouped into intended layers:

```
Shared (ByteParsing, CoreLog, Core, EmbeddedResources, GameFormats, Ui)
  -> GameWorld (ContentProject, MeshDecimator, GameWorld.Core)
    -> Editors.Shared.Core
      -> editor plugins
        -> AssetEditor host
```

Checks:
- Edges that go up a layer or sideways between plugins.
- Plugins skipping Editors.Shared.Core and going straight to GameWorld.Core (fine if it's really not needed;
  a smell if they re-implement what Editors.Shared.Core provides).
- `InternalsVisibleTo` grants: draw them as dashed edges. They are hidden dependencies.
- Test projects referencing more than the project they test.

Leads already visible from a quick pass (unverified):
- **GameWorld.Core → Shared.Ui.** The rendering/scene layer depends on the WPF UI library. Find out which
  types it uses and whether they belong lower down.
- **Plugin → plugin references** despite each editor shipping as a separate plugin: MusicDatEditor →
  AudioExplorer, SuperView → AnimationMeta, GltfImportExport → TextureImportExport. Check what the plugin
  loader does when a plugin depends on another plugin's assembly.
- **Editors bypassing Editors.Shared.Core:** BmdEditor, CscEditor, VfxEditor, AnimationMeta and Twui reference
  GameWorld.Core directly; TextureEditor references only GameWorld.Core and gets everything else through it.

## Layer 2: inside the big assemblies

Targets, largest first: GameWorld.Core, Shared.Ui, AssetEditor (host), Editors.Shared.Core, Shared.GameFormats,
Shared.Core.

Source: a script that maps each `.cs` file to its namespace and the namespaces it uses (`using` lines, global
usings, and fully qualified names). The script is cheap but approximate; any cycle or surprising edge it reports
is confirmed by reading the code. If the approximation proves too noisy, switch that assembly to a Roslyn-based
pass.

Diagrams: per assembly, one namespace/folder graph (clustered), with cycles highlighted.

Checks:
- Namespace cycles inside an assembly (they block splitting it later).
- Folders whose contents are mostly used by one editor: candidates to move into that plugin.
- Format code in Shared.GameFormats that pulls in UI or rendering types.
- Class hotspots: the largest classes, and classes with the most constructor-injected dependencies (a cheap
  proxy for "does too much"). Drawn as a class diagram only for the top few, not the whole assembly.
- Global state: statics, singletons and service-locator calls (resolving from the container outside DI
  registration). Listed in a table, not a diagram.

## Layer 3: runtime flows

Hand-written sequence/flowchart diagrams for the flows where ownership problems hide. Each is traced through the
code, not from memory or docs:

1. **Startup and plugin loading:** host start → plugin discovery → DI registration → first window.
2. **Opening a file:** pack tree double-click → editor lookup → editor creation → editor gets its data.
3. **Pack file changes reaching editors:** save/rename/delete in the pack file service → events → open editors.
4. **3D editor lifecycle:** GameWorld components, scene graph and rendering setup and teardown when an editor
   tab opens and closes (leaks and shared state between tabs).

Checks: who owns each object and who disposes it, events with no clear owner, steps that only work because of
registration order.

## Deliverable

`AiDocumentation/structure-analysis.md`:
1. Summary: the ranked findings in one table (severity, what, where, suggested direction).
2. Layer 1 diagram and findings.
3. Layer 2 diagrams and findings per assembly.
4. Layer 3 flow diagrams and findings.
5. How to regenerate the diagrams.

Generator scripts go in `AiDocumentation/structure-analysis-tools/` (or `_scratch` if they shouldn't be in the
repo; decide when they exist). GitHub renders Mermaid in markdown, so the document works on the repo as-is. If
it's meant for other contributors, also publish it as a shareable page.

## Order of work

1. Layer 1 script + diagram, then verify the leads above. Small, and its results shape layer 2.
2. Layer 2 script, then run it on the six assemblies. The assemblies are independent, so they can be fanned out
   to parallel agents once the script exists.
3. Layer 3 flows, also independent of each other and parallelisable.
4. Write the findings document; rank findings.

## Open questions

- Should the generator scripts live in the repo (regenerable diagrams for everyone) or stay local?
- Is the findings document for the user alone or for Ole and other contributors? That decides whether it gets
  published as a page and how much background it explains.
