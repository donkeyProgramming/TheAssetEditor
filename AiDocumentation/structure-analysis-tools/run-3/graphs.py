"""Writes the generated diagrams and tables of structure-analysis-3.md from extract.cs's JSON.

Usage: python -X utf8 graphs.py <extracted.json> [../../structure-analysis-3.md]

Each block between <!-- generated:NAME --> and <!-- /generated:NAME --> in the document is replaced; everything else
is left alone. Arrows read "depends on". A red arrow is part of a cycle.
"""
import collections
import json
import re
import sys

data = json.load(open(sys.argv[1], encoding="utf-8"))
doc_path = sys.argv[2] if len(sys.argv) > 2 else "../../structure-analysis-3.md"
MAX_NODES = 40


def is_test(project):
    return project.startswith("Test.") or project.endswith("Test")


types = {t["Id"]: t for t in data["types"]}
own_types = [t for t in data["types"] if not is_test(t["Project"])]


def cycles(graph):
    """Strongly connected groups of more than one node."""
    index, low, stack, on_stack, groups = {}, {}, [], set(), []
    sys.setrecursionlimit(100000)

    def visit(node):
        index[node] = low[node] = len(index)
        stack.append(node)
        on_stack.add(node)
        for target in graph.get(node, ()):
            if target not in index:
                visit(target)
                low[node] = min(low[node], low[target])
            elif target in on_stack:
                low[node] = min(low[node], index[target])
        if low[node] == index[node]:
            group = []
            while True:
                member = stack.pop()
                on_stack.discard(member)
                group.append(member)
                if member == node:
                    break
            if len(group) > 1:
                groups.append(group)

    for node in list(graph):
        if node not in index:
            visit(node)
    return sorted(groups, key=lambda g: (-len(g), sorted(g)))


def mermaid(graph, groups=None, label=lambda n: n, weights=None, direction="LR"):
    """groups: name -> nodes, drawn as boxes."""
    nodes = sorted(set(graph) | {t for targets in graph.values() for t in targets})
    ids = {node: f"n{i}" for i, node in enumerate(nodes)}
    cycle_of = {node: i for i, group in enumerate(cycles(graph)) for node in group}
    lines = ["```mermaid", f"flowchart {direction}"]
    drawn = set()
    for name, members in (groups or {}).items():
        lines.append(f'  subgraph g{re.sub(r"[^A-Za-z0-9]", "", name)}["{name}"]')
        for node in sorted(members):
            if node in ids:
                lines.append(f'    {ids[node]}["{label(node)}"]')
                drawn.add(node)
        lines.append("  end")
    lines += [f'  {ids[node]}["{label(node)}"]' for node in nodes if node not in drawn]
    red = []
    count = 0
    for source in sorted(graph):
        for target in sorted(graph[source]):
            text = f"|{weights[source, target]}|" if weights else ""
            lines.append(f"  {ids[source]} -->{text} {ids[target]}")
            if source in cycle_of and cycle_of.get(target) == cycle_of[source]:
                red.append(str(count))
            count += 1
    if red:
        lines.append(f"  linkStyle {','.join(red)} stroke:#d33,stroke-width:2px")
    return "\n".join(lines + ["```"])


def project_graph():
    references = {p["name"]: set(p["references"]) for p in data["projects"] if not p["test"]}
    references = {name: {t for t in targets if t in references} for name, targets in references.items()}

    def reachable(start):
        seen, todo = set(), list(references[start])
        while todo:
            node = todo.pop()
            if node not in seen:
                seen.add(node)
                todo += references[node]
        return seen

    # Without references that another reference already brings
    reduced = {name: {t for t in targets if not any(t in reachable(other) for other in targets if other != t)}
               for name, targets in references.items()}
    plugins = {p["name"] for p in data["projects"] if not p["test"] and p["path"].startswith("Editors/") or p["name"] == "Editors.HelloEditor"}
    # Most plugins reference only the editor base library: one node for those keeps the diagram readable
    plain = {p for p in plugins if reduced[p] == {"Editors.Shared.Core"} and not any(p in t for t in reduced.values())
             or (p in plugins and not any(p in t for n, t in reduced.items()) and reduced[p] <= {"Editors.Shared.Core", "Shared.Ui", "GameWorld.Core", "Shared.GameFormats"})}
    plain -= {"Editors.Shared.Core"}
    many = f"{len(plain)} more plugins"
    merged = collections.defaultdict(set)
    for name, targets in reduced.items():
        merged[many if name in plain else name] |= targets
    groups = {
        "Host": {n for n in merged if n.startswith("AssetEditor")},
        "Plugins": ({n for n in merged if n in plugins} | {many}) - {"Editors.Shared.Core"},
        "3D and editor base": {"GameWorld.Core", "Editors.Shared.Core", "MeshDecimator", "ContentProject"},
        "Shared": {n for n in merged if n.startswith("Shared.")},
    }
    return mermaid(merged, groups, direction="TB") + f"\n\nThe {len(plain)}: {', '.join(sorted(plain))}."


def namespace_edges(project):
    graph, weights = collections.defaultdict(set), collections.Counter()
    for edge in data["edges"]:
        a, b = types.get(edge["from"]), types.get(edge["to"])
        if a and b and a["Project"] == project == b["Project"] and a["Namespace"] != b["Namespace"]:
            graph[a["Namespace"]].add(b["Namespace"])
            weights[a["Namespace"], b["Namespace"]] += 1
    return graph, weights


def short(name, project):
    return name.replace(project + ".", "", 1) if name != project else "(root)"


def namespace_graph(project):
    graph, weights = namespace_edges(project)
    all_nodes = set(graph) | {t for targets in graph.values() for t in targets}
    name = project
    # Fold the deepest namespaces into their parents until the diagram is small enough to read
    depth = max((n.count(".") for n in all_nodes), default=0)

    def fold(n, d):
        return ".".join(n.split(".")[:d + 1])

    while len({fold(n, depth) for n in all_nodes}) > MAX_NODES:
        depth -= 1
    folded, folded_weights = collections.defaultdict(set), collections.Counter()
    for (a, b), count in weights.items():
        fa, fb = fold(a, depth), fold(b, depth)
        if fa != fb:
            folded[fa].add(fb)
            folded_weights[fa, fb] += count
    if len(folded_weights) > 70:
        # Too many arrows to follow: only the cycles, which are what the diagram is for
        in_cycle = {n: i for i, g in enumerate(cycles(folded)) for n in g}
        folded = {a: {b for b in targets if a in in_cycle and in_cycle.get(b) == in_cycle[a]} for a, targets in folded.items()}
        folded = {a: targets for a, targets in folded.items() if targets}
        note = "Only the namespaces that are in a cycle, and the arrows between them. The numbers are how many type pairs make up an arrow."
    else:
        note = "The numbers are how many type pairs make up an arrow."
    if not folded:
        return "No namespace is in a cycle, and there are too many arrows between them to draw."
    prefix = name if all(n == name or n.startswith(name + ".") for n in all_nodes) else ""
    return mermaid(folded, label=lambda n: short(n, prefix) if prefix else n, weights=folded_weights) + "\n\n" + note


def cycle_table():
    rows = ["| Project | Namespaces in cycles | Largest groups of types in a cycle |", "|---|---|---|"]
    for project in sorted({t["Project"] for t in own_types}):
        namespaces = [len(g) for g in cycles(namespace_edges(project)[0])]
        graph = collections.defaultdict(set)
        for edge in data["edges"]:
            a, b = types.get(edge["from"]), types.get(edge["to"])
            if a and b and a["Project"] == project == b["Project"] and not a["Nested"] and not b["Nested"]:
                graph[edge["from"]].add(edge["to"])
        groups = [g for g in cycles(graph) if len(g) > 4]
        if not any(n > 2 for n in namespaces) and not groups:
            continue
        shown = "; ".join(f"{len(g)} ({', '.join(sorted(types[t]['Name'] for t in g)[:4])}, …)" for g in groups[:3])
        rows.append(f"| {project} | {', '.join(map(str, namespaces)) or '–'} | {shown or '–'} |")
    return "\n".join(rows)


def link(location):
    path, _, line = location.partition(":")
    return f"[{path.rsplit('/', 1)[-1]}:{line}](../{path}#L{line})".replace(" ", "%20")


def hotspots():
    top = [t for t in own_types if not t["Nested"]]
    largest = sorted(top, key=lambda t: -t["Lines"])[:15]
    # Records and settings with long constructors aren't wired up by the container
    wired = sorted((t for t in top if t["Lines"] > 30), key=lambda t: (-len(t["Ctor"]), -t["Lines"]))[:12]
    used = collections.Counter()
    for edge in data["edges"]:
        a, b = types.get(edge["from"]), types.get(edge["to"])
        if a and b and not is_test(a["Project"]) and a["Project"] != b["Project"]:
            used[edge["to"]] += 1
    rows = ["| Largest classes | Lines | Public members | Where |", "|---|---|---|---|"]
    rows += [f"| {t['Name']} | {t['Lines']} | {t['PublicMembers']} | {link(t['Files'][0])} |" for t in largest]
    rows += ["", "| Most constructor dependencies | Count | Lines | Where |", "|---|---|---|---|"]
    rows += [f"| {t['Name']} | {len(t['Ctor'])} | {t['Lines']} | {link(t['Files'][0])} |" for t in wired]
    rows += ["", "| Used by the most types in other projects | Types | Where |", "|---|---|---|"]
    rows += [f"| {types[i]['Name']} | {n} | {link(types[i]['Files'][0])} |" for i, n in used.most_common(12)]
    return "\n".join(rows)


def global_state():
    statics = [s for s in data["statics"] if not is_test(s["project"]) and not s["readOnly"]]
    rows = ["| Static that can be reassigned | Type | Where |", "|---|---|---|"]
    by_class = collections.defaultdict(list)
    for s in statics:
        if s["fieldType"] != "DependencyProperty" and s["project"] != "MeshDecimator":
            by_class[s["type"]].append(s)
    for name, fields in sorted(by_class.items()):
        if len(fields) > 3:
            rows.append(f"| {name}, {len(fields)} fields | `{fields[0]['fieldType']}`, … | {link(fields[0]['loc'])} |")
        else:
            rows += [f"| {name}.{s['name']} | `{s['fieldType']}` | {link(s['loc'])} |" for s in fields]
    locators = collections.Counter()
    first = {}
    for use in data["locators"]:
        if not is_test(use["project"]):
            key = (use["project"], use["type"])
            locators[key] += 1
            first.setdefault(key, use["loc"])
    rows += ["", "| Class that asks the container for services | Calls | Project | First |", "|---|---|---|---|"]
    rows += [f"| {t} | {n} | {p} | {link(first[p, t])} |" for (p, t), n in locators.most_common(15)]
    return "\n".join(rows)


def counts():
    own = [p for p in data["projects"] if not p["test"]]
    return (f"{len(own)} projects and {len(data['projects']) - len(own)} test projects, "
            f"{len(own_types)} types outside the tests, {sum(1 for e in data['edges'] if not is_test(e['from'].split('|')[0]))} type-to-type dependencies.")


generators = {"counts": counts, "projects": project_graph, "cycles": cycle_table, "hotspots": hotspots, "global-state": global_state}

document = open(doc_path, encoding="utf-8").read()
for block in re.findall(r"<!-- generated:([^ ]+) -->", document):
    content = namespace_graph(block[3:]) if block.startswith("ns:") else generators[block]()
    pattern = re.compile(rf"(<!-- generated:{re.escape(block)} -->).*?(<!-- /generated:{re.escape(block)} -->)", re.S)
    document, replaced = pattern.subn(lambda m: f"{m[1]}\n{content}\n{m[2]}", document)
    print(f"{block}: {'written' if replaced == 1 else f'{replaced} blocks!'}")
open(doc_path, "w", encoding="utf-8", newline="\n").write(document)
