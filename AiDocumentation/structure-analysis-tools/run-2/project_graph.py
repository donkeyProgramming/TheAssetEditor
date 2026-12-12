"""Layer 1: the project graph.

Reads every .csproj (ProjectReference, PluginReference, Plugin.props import, InternalsVisibleTo in the csproj and in
[assembly: ...] attributes of the project's .cs files) and writes:

  generated:layer1-production   production projects, grouped into the intended layers, transitively reduced
  generated:layer1-tests        test projects and what they reference
  generated:layer1-ivt          InternalsVisibleTo grants as a table
  generated:layer1-checks       the rule violations the script can see on its own

Run from anywhere:  python AiDocumentation/structure-analysis-tools/run-2/project_graph.py [--print]
"""
import os
import re
import sys
from collections import defaultdict

sys.path.insert(0, os.path.dirname(__file__))
from common import REPO, walk_files, rel, mermaid_id, replace_generated  # noqa: E402

# Intended layers, lowest first. A reference may only point to the same or a lower layer; plugin -> plugin is
# flagged separately because each plugin ships and can be disabled on its own.
LAYERS = [
    ("Shared", ["Shared.ByteParsing", "Shared.CoreLog", "Shared.EmbeddedResources", "Shared.Core",
                "Shared.GameFormats", "Shared.Ui"]),
    ("GameWorld", ["MeshDecimator", "ContentProject", "GameWorld.Core"]),
    ("Editors.Shared", ["Editors.Shared.Core"]),
    ("Hosting", ["AssetEditor.Hosting"]),  # loads the plugins by name, so it sits below them
    ("Plugins", None),   # every project importing Editors/Plugin.props
    ("Host", ["AssetEditor"]),
]
STANDALONE = {"AssetEditorUpdater"}
UI_PROJECTS = {"Shared.Ui"}


def parse_projects():
    projects = {}
    for path in walk_files(REPO, ".csproj"):
        with open(path, encoding="utf-8-sig") as f:
            text = f.read()
        name = os.path.splitext(os.path.basename(path))[0]
        m = re.search(r"<AssemblyName>([^<]+)</AssemblyName>", text)
        assembly = m.group(1).strip() if m else name
        d = os.path.dirname(path)
        refs = []
        for inc in re.findall(r'<ProjectReference\s+Include="([^"@]+)"', text):
            target = os.path.splitext(os.path.basename(inc.replace("\\", "/")))[0]
            refs.append(target)
        plugin_refs = [os.path.splitext(os.path.basename(p.replace("\\", "/")))[0]
                       for p in re.findall(r'<PluginReference\s+Include="([^"]+)"', text)]
        ivt = re.findall(r'<InternalsVisibleTo\s+Include="([^"]+)"', text)
        ivt += re.findall(r"InternalsVisibleToAttribute\">\s*<_Parameter1>([^<]+)</_Parameter1>", text)
        projects[name] = {
            "name": name, "assembly": assembly, "path": rel(path), "dir": d, "refs": refs,
            "plugin_refs": plugin_refs, "ivt": [(v, rel(path)) for v in ivt],
            "plugin": re.search(r'<Import\s+Project="[^"]*Plugin\.props"', text) is not None,
            "test": name.startswith("Test.") or name.endswith("Test") or rel(path).startswith("Testing/"),
            "wpf": "<UseWPF>true</UseWPF>" in text,
        }
    # [assembly: InternalsVisibleTo("X")] in .cs files belongs to the nearest project directory above the file
    dirs = sorted(((p["dir"], n) for n, p in projects.items()), key=lambda x: -len(x[0]))
    for cs in walk_files(REPO, ".cs"):
        for line_no, line in enumerate(open(cs, encoding="utf-8-sig", errors="replace"), 1):
            for v in re.findall(r'\[assembly:\s*InternalsVisibleTo\("([^"]+)"\)\]', line):
                owner = next((n for d, n in dirs if cs.startswith(d + os.sep)), None)
                if owner:
                    projects[owner]["ivt"].append((v, f"{rel(cs)}:{line_no}"))
    return projects


def layer_of(p):
    if p["name"] in STANDALONE:
        return None
    for i, (_, members) in enumerate(LAYERS):
        if members and p["name"] in members:
            return i
    for i, (_, members) in enumerate(LAYERS):
        if members is None and p["plugin"]:
            return i
    return None


def reachable(graph, start, skip_edge=None):
    seen, stack = set(), [start]
    while stack:
        n = stack.pop()
        for m in graph.get(n, ()):
            if (n, m) == skip_edge or m in seen:
                continue
            seen.add(m)
            stack.append(m)
    return seen


def transitive_reduction(graph):
    keep = set()
    for a, targets in graph.items():
        for b in targets:
            if b not in reachable(graph, a, skip_edge=(a, b)):
                keep.add((a, b))
    return keep


def main(print_only=False):
    projects = parse_projects()
    by_assembly = {p["assembly"]: n for n, p in projects.items()}
    prod = {n: p for n, p in projects.items() if not p["test"]}
    tests = {n: p for n, p in projects.items() if p["test"]}
    graph = {n: [r for r in p["refs"] if r in projects] for n, p in projects.items()}
    prod_graph = {n: [r for r in graph[n] if r in prod] for n in prod}
    layer = {n: layer_of(p) for n, p in prod.items()}

    checks = []
    up, sideways = set(), set()
    for a, targets in prod_graph.items():
        for b in targets:
            la, lb = layer[a], layer[b]
            if la is None or lb is None:
                continue
            if lb > la:
                up.add((a, b))
                checks.append(f"Up-layer reference: {a} ({LAYERS[la][0]}) -> {b} ({LAYERS[lb][0]})")
            elif la == lb and LAYERS[la][0] == "Plugins":
                sideways.add((a, b))
                checks.append(f"Plugin -> plugin reference: {a} -> {b}")
    for a in sorted(prod):
        if layer[a] is not None and LAYERS[layer[a]][0] == "GameWorld":
            for b in prod_graph[a]:
                if b in UI_PROJECTS:
                    checks.append(f"Non-UI layer references the WPF UI library: {a} -> {b}")
    bypass = set()
    for n, p in prod.items():
        if p["plugin"]:
            reach = reachable(prod_graph, n)
            if "Editors.Shared.Core" not in reach and "GameWorld.Core" in reach:
                bypass.add(n)
                checks.append(f"Plugin reaches GameWorld.Core without Editors.Shared.Core: {n}")
    for n, p in sorted(projects.items()):
        for target, where in p["ivt"]:
            t = by_assembly.get(target)
            if t is None:
                checks.append(f"InternalsVisibleTo names an assembly that doesn't exist: {n} -> \"{target}\" ({where})")
            elif not projects[t]["test"]:
                checks.append(f"InternalsVisibleTo grants a production assembly: {n} -> {target} ({where})")
    for n, p in prod.items():
        if p["plugin"] and n not in projects["AssetEditor"]["plugin_refs"] and not p["path"].startswith("Samples/"):
            checks.append(f"Plugin project not shipped by the host (no PluginReference): {n}")

    # ---- production diagram ----
    reduced = transitive_reduction(prod_graph)
    shown = reduced | up | sideways
    lines = ["```mermaid", "flowchart BT"]
    for i, (lname, _) in enumerate(LAYERS):
        members = sorted(n for n in prod if layer[n] == i)
        lines.append(f'  subgraph L{i}["{lname}"]')
        if lname == "Plugins":
            lines.append("    direction LR")
        for n in members:
            lines.append(f'    {mermaid_id(n)}["{n}"]')
        lines.append("  end")
    for n in sorted(prod):
        if layer[n] is None:
            lines.append(f'  {mermaid_id(n)}["{n}"]')
    edge_styles = []
    k = 0
    for a, b in sorted(shown):
        lines.append(f"  {mermaid_id(a)} --> {mermaid_id(b)}")
        if (a, b) in up:
            edge_styles.append(f"  linkStyle {k} stroke:#d62728,stroke-width:3px")
        elif (a, b) in sideways:
            edge_styles.append(f"  linkStyle {k} stroke:#ff7f0e,stroke-width:3px")
        k += 1
    for n, p in sorted(prod.items()):
        for target, _ in p["ivt"]:
            t = by_assembly.get(target)
            if t in prod:
                lines.append(f"  {mermaid_id(n)} -. InternalsVisibleTo .-> {mermaid_id(t)}")
                edge_styles.append(f"  linkStyle {k} stroke:#d62728,stroke-width:2px")
                k += 1
    lines += edge_styles
    lines.append("  classDef bypass fill:#fff3cd,stroke:#b8860b")
    if bypass:
        lines.append(f"  class {','.join(mermaid_id(n) for n in sorted(bypass))} bypass")
    lines.append("```")
    lines.append("")
    lines.append(f"Arrows point from a project to what it references. Transitively reduced: a reference implied by "
                 f"a longer path is left out ({sum(len(v) for v in prod_graph.values())} references, "
                 f"{len(shown)} drawn). Orange: plugin → plugin. Red: up-layer, or InternalsVisibleTo to a production "
                 f"assembly (dashed). Yellow: plugin that reaches GameWorld.Core without Editors.Shared.Core. "
                 f"The host also lists every plugin as a PluginReference (build order and shipping only, not a "
                 f"compile reference); those {len(projects['AssetEditor']['plugin_refs'])} edges aren't drawn.")
    prod_md = "\n".join(lines)

    # ---- tests ----
    t_lines = ["| Test project | References (production) | References (test helpers) |", "|---|---|---|"]
    for n in sorted(tests):
        refs = graph[n]
        t_lines.append(f"| {n} | {', '.join(sorted(r for r in refs if r in prod)) or '-'} | "
                       f"{', '.join(sorted(r for r in refs if r in tests)) or '-'} |")
    tests_md = "\n".join(t_lines)

    # ---- IVT table ----
    i_lines = ["| Grants internals of | To | Exists | Is a test | Where |", "|---|---|---|---|---|"]
    for n, p in sorted(projects.items()):
        for target, where in p["ivt"]:
            t = by_assembly.get(target)
            i_lines.append(f"| {n} | {target} | {'yes' if t else '**no**'} | "
                           f"{'yes' if t and projects[t]['test'] else ('**no**' if t else '-')} | {where} |")
    ivt_md = "\n".join(i_lines)

    checks_md = "\n".join(f"- {c}" for c in checks) or "- (none)"

    for name, body in [("layer1-production", prod_md), ("layer1-tests", tests_md),
                       ("layer1-ivt", ivt_md), ("layer1-checks", checks_md)]:
        if print_only or not replace_generated(name, body):
            if print_only:
                print(f"\n==== {name} ====\n{body}")


if __name__ == "__main__":
    main(print_only="--print" in sys.argv)
