"""Layer 2: the namespace graph inside one assembly, plus hotspot and global-state leads.

Approximate, without a compiler: every type declaration in the repo is indexed by (assembly, namespace, name); each
identifier in a file is resolved to a declared type through the file's namespace (and its parents), its usings, the
project's global usings and fully qualified names. An edge A -> B means code in namespace A names a type declared in
namespace B. Edges inside a cycle are red. Every edge's evidence (file:line and type) goes to the evidence report,
so each lead can be checked by reading the code.

  python namespace_graph.py <Project> [--depth N] [--evidence FILE] [--print]

  --depth N     collapse namespaces to N segments (default: the assembly name's segments + 1)
  --evidence    write cycle-edge evidence, consumers, hotspots, statics and service-locator calls to FILE
  --print       print the Mermaid instead of writing it into AiDocumentation/structure-analysis-2.md

Writes generated:layer2-<Project> (diagram) and generated:layer2-<Project>-consumers (table) into the doc.
"""
import argparse
import os
import re
import sys
from collections import defaultdict, Counter

sys.path.insert(0, os.path.dirname(__file__))
from common import REPO, walk_files, rel, mermaid_id, replace_generated  # noqa: E402
from project_graph import parse_projects, reachable  # noqa: E402

KEYWORDS = set("""abstract as base bool break byte case catch char checked class const continue decimal default delegate
do double else enum event explicit extern false finally fixed float for foreach goto if implicit in int interface internal
is lock long namespace new null object operator out override params private protected public readonly ref return sbyte
sealed short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort
using virtual void volatile while var get set value async await record init required file""".split())


def strip_code(text):
    """Blank out comments, strings and char literals, keeping line breaks so line numbers survive."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if c == "/" and nxt == "/":
            j = text.find("\n", i)
            j = n if j < 0 else j
            i = j
        elif c == "/" and nxt == "*":
            j = text.find("*/", i + 2)
            j = n if j < 0 else j + 2
            out.append(re.sub(r"[^\n]", " ", text[i:j]))
            i = j
        elif text.startswith('"""', i):
            j = text.find('"""', i + 3)
            j = n if j < 0 else j + 3
            while j < n and text[j] == '"':
                j += 1
            out.append(re.sub(r"[^\n]", " ", text[i:j]))
            i = j
        elif c == '"' or (c in "@$" and nxt == '"') or (c in "@$" and nxt in "@$" and i + 2 < n and text[i + 2] == '"'):
            k = i
            verbatim = False
            while text[k] != '"':
                verbatim |= text[k] == "@"
                k += 1
            j = k + 1
            while j < n:
                if verbatim and text[j] == '"' and j + 1 < n and text[j + 1] == '"':
                    j += 2
                    continue
                if not verbatim and text[j] == "\\":
                    j += 2
                    continue
                if text[j] == '"' or (not verbatim and text[j] == "\n"):
                    j += 1
                    break
                j += 1
            out.append(re.sub(r"[^\n]", " ", text[i:j]))
            i = j
        elif c == "'":
            m = re.match(r"'(\\.|[^\\'\n])[^'\n]{0,8}'", text[i:])
            if m:
                out.append(" " * len(m.group(0)))
                i += len(m.group(0))
            else:
                out.append(c)
                i += 1
        else:
            out.append(c)
            i += 1
    return "".join(out)


# The name is on the same line as the keyword; "where T : class" (constraint) is filtered out in FileInfo
TYPE_DECL = re.compile(r"\b(?:class|struct|interface|enum|record(?:[ \t]+(?:struct|class))?)[ \t]+([A-Za-z_]\w*)")
DELEGATE_DECL = re.compile(r"\bdelegate\s+[\w<>\[\],.? ]+?\s+([A-Za-z_]\w*)\s*[<(]")
NS_DECL = re.compile(r"\bnamespace\s+([\w.]+)")
USING = re.compile(r"^\s*(global\s+)?using\s+(?:static\s+)?(?:(\w+)\s*=\s*)?([\w.]+)(?:<[^;]*>)?\s*;", re.M)
USING_DIRECTIVE = re.compile(r"(global\s+)?using\s+(static\s+)?[\w.]+\s*(=\s*[\w.<>, ]+)?;")
IDENT_CHAIN = re.compile(r"\b[A-Za-z_]\w*(?:\s*\.\s*[A-Za-z_]\w*)*")


class FileInfo:
    def __init__(self, path, project):
        self.path, self.project = path, project
        raw = open(path, encoding="utf-8-sig", errors="replace").read()
        self.code = strip_code(raw)
        self.lines = self.code.split("\n")
        self.ns_decls = [(m.start(), m.group(1)) for m in NS_DECL.finditer(self.code)]
        self.usings, self.global_usings, self.aliases = set(), set(), {}
        for m in USING.finditer(self.code):
            target = m.group(3)
            if m.group(2):
                self.aliases[m.group(2)] = target
            elif m.group(1):
                self.global_usings.add(target)
            else:
                self.usings.add(target)
        self.types = []   # (name, namespace, line, start offset)
        for rx in (TYPE_DECL, DELEGATE_DECL):
            for m in rx.finditer(self.code):
                if self.code[:m.start()].rstrip()[-1:] in (":", ","):
                    continue   # a generic constraint: where T : class, struct
                self.types.append((m.group(1), self.namespace_at(m.start()), self.line_of(m.start()), m.start()))

    def namespace_at(self, pos):
        ns = ""
        for p, name in self.ns_decls:
            if p <= pos:
                ns = name
        return ns

    def line_of(self, pos):
        return self.code.count("\n", 0, pos) + 1


XMLNS = re.compile(r'xmlns:(\w+)="clr-namespace:([\w.]+)(?:;assembly=([\w.]+))?"')
X_CLASS = re.compile(r'x:Class="([\w.]+)"')
XAML_TYPE_USE = re.compile(r"[<{\s\"'(](\w+):([A-Za-z_]\w*)")


class XamlInfo:
    """A .xaml file: references are prefix:Type uses of clr-namespace xmlns mappings."""
    types, global_usings, ns_decls = [], set(), []

    def __init__(self, path, project):
        self.path, self.project = path, project
        self.code = re.sub(r"<!--.*?-->", lambda m: re.sub(r"[^\n]", " ", m.group(0)),
                           open(path, encoding="utf-8-sig", errors="replace").read(), flags=re.S)
        self.lines = self.code.split("\n")
        self.prefixes = {m.group(1): m.group(2) for m in XMLNS.finditer(self.code)}
        m = X_CLASS.search(self.code)
        self.ns = m.group(1).rpartition(".")[0] if m else ""

    def namespace_at(self, pos):
        return self.ns

    def refs(self, index, visible_assemblies):
        for m in XAML_TYPE_USE.finditer(self.code):
            prefix, name = m.group(1), m.group(2)
            ns = self.prefixes.get(prefix)
            if not ns:
                continue
            hits = [c for c in index.get(name, ()) if c[1] == ns and c[0] in visible_assemblies]
            if hits:
                yield self.code.count("\n", 0, m.start()) + 1, name, hits[0], self.ns


def load(projects):
    dirs = sorted(((p["dir"], n) for n, p in projects.items()), key=lambda x: -len(x[0]))
    files = []
    for suffix, cls in ((".cs", FileInfo), (".xaml", XamlInfo)):
        for path in walk_files(REPO, suffix):
            if path.endswith(".g.cs") or path.endswith(".g.i.cs"):
                continue
            owner = next((n for d, n in dirs if path.startswith(d + os.sep)), None)
            if owner:
                files.append(cls(path, owner))
    return files


def refs_of(f, index, visible_assemblies, global_usings):
    if isinstance(f, XamlInfo):
        return f.refs(index, visible_assemblies)
    return resolve_refs(f, index, visible_assemblies, global_usings)


def parents(ns):
    parts = ns.split(".") if ns else []
    return [".".join(parts[:i]) for i in range(len(parts), 0, -1)]


def resolve_refs(f, index, visible_assemblies, global_usings):
    """Yield (line, type name, (project, namespace), namespace at the reference) for every resolved type reference in file f."""
    for m in IDENT_CHAIN.finditer(f.code):
        chain = re.sub(r"\s+", "", m.group(0)).split(".")
        if chain[0] in KEYWORDS or chain[0] == "namespace":
            continue
        line = f.line_of(m.start())
        line_text = f.lines[line - 1].lstrip()
        if line_text.startswith("namespace ") or USING_DIRECTIVE.match(line_text):
            continue   # directives, not uses; "using (new X())" and "using var x = new X()" are uses
        ns_here = f.namespace_at(m.start())
        # fully qualified: the longest prefix that is a known namespace, followed by a type name
        found = False
        for k in range(len(chain) - 1, 0, -1):
            prefix, name = ".".join(chain[:k]), chain[k]
            hits = [c for c in index.get(name, ()) if c[1] == prefix and c[0] in visible_assemblies]
            if hits:
                yield line, name, hits[0], ns_here
                found = True
                break
        if found:
            continue
        name = chain[0]
        if name in f.aliases:
            target = f.aliases[name]
            pre, _, tname = target.rpartition(".")
            hits = [c for c in index.get(tname, ()) if c[1] == pre and c[0] in visible_assemblies]
            if hits:
                yield line, tname, hits[0], ns_here
            continue
        cands = [c for c in index.get(name, ()) if c[0] in visible_assemblies]
        if not cands:
            continue
        enclosing = parents(ns_here)
        own = [c for c in cands if c[1] in enclosing]
        if own:
            # the innermost enclosing namespace wins
            own.sort(key=lambda c: -len(c[1]))
            yield line, name, own[0], ns_here
            continue
        imported = f.usings | f.global_usings | global_usings
        vis = [c for c in cands if c[1] in imported]
        for c in vis[:1] if len({c[1] for c in vis}) == 1 else vis:
            yield line, name, c, ns_here


def collapse(ns, depth):
    return ".".join(ns.split(".")[:depth]) if ns else "(global)"


def sccs(nodes, edges):
    index, low, on, stack, out, counter = {}, {}, set(), [], [], [0]
    adj = defaultdict(list)
    for a, b in edges:
        adj[a].append(b)
    sys.setrecursionlimit(10000)

    def visit(v):
        index[v] = low[v] = counter[0]
        counter[0] += 1
        stack.append(v)
        on.add(v)
        for w in adj[v]:
            if w not in index:
                visit(w)
                low[v] = min(low[v], low[w])
            elif w in on:
                low[v] = min(low[v], index[w])
        if low[v] == index[v]:
            comp = set()
            while True:
                w = stack.pop()
                on.discard(w)
                comp.add(w)
                if w == v:
                    break
            if len(comp) > 1:
                out.append(comp)
    for v in nodes:
        if v not in index:
            visit(v)
    return out


def type_spans(f):
    """(name, start line, line count, max ctor params) for each type declared in f, by brace matching."""
    res = []
    for name, ns, line, pos in f.types:
        brace = f.code.find("{", pos)
        semi = f.code.find(";", pos)
        # no body: a positional record or a class with a primary constructor ends with ';' before any '{'
        if brace < 0 or 0 <= semi < brace:
            res.append((name, ns, line, 1, 0))
            continue
        depth, j = 0, brace
        while j < len(f.code):
            if f.code[j] == "{":
                depth += 1
            elif f.code[j] == "}":
                depth -= 1
                if depth == 0:
                    break
            j += 1
        body = f.code[pos:j + 1]
        params = 0
        for m in re.finditer(r"\b" + re.escape(name) + r"\s*\(([^()]*(?:\([^()]*\)[^()]*)*)\)", body):
            p = m.group(1).strip()
            # a primary constructor or a constructor declaration (followed by { , : or =>)
            after = body[m.end():m.end() + 40].lstrip()
            if p and (after.startswith(("{", ":", "=>")) or m.start() < body.find("{")):
                params = max(params, len([x for x in re.split(r",(?![^<>]*>)", p) if x.strip()]))
        res.append((name, ns, line, f.code.count("\n", pos, j) + 1, params))
    return res


STATIC_MUTABLE = re.compile(r"^\s*(?:(?:public|private|protected|internal)\s+)*static\s+(?!readonly\b|class\b|extern\b|partial\b|async\b|void\b|implicit\b|explicit\b)[\w<>\[\],.? ]+\s+\w+\s*(?:=[^;(]*)?;|^\s*(?:(?:public|private|protected|internal)\s+)*static\s+[\w<>\[\],.? ]+\s+\w+\s*\{\s*get;\s*(?:private\s+)?set;")
STATIC_READONLY_COLLECTION = re.compile(r"\bstatic\s+readonly\s+[\w.]*(Dictionary|List|HashSet|Collection|Cache|Queue|Stack|ConcurrentBag)\b")
SINGLETON = re.compile(r"\bstatic\s+[\w<>]+\s+(Instance|Current|Default)\s*[{=;]")
LOCATOR = re.compile(r"\b(GetService\s*[<(]|GetRequiredService\s*[<(]|GetServices\s*[<(]|ActivatorUtilities\.CreateInstance|ServiceProvider\s*\.\s*Get)")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("project")
    ap.add_argument("--depth", type=int)
    ap.add_argument("--evidence")
    ap.add_argument("--print", action="store_true")
    args = ap.parse_args()

    projects = parse_projects()
    if args.project not in projects:
        sys.exit(f"Unknown project {args.project}. Known: {', '.join(sorted(projects))}")
    target = projects[args.project]
    asm_of = {n: p["assembly"] for n, p in projects.items()}
    graph = {n: [r for r in p["refs"] if r in projects] for n, p in projects.items()}
    depth = args.depth or len(target["assembly"].split(".")) + 1

    files = load(projects)
    index = defaultdict(list)
    for f in files:
        for name, ns, _, _ in f.types:
            index[name].append((f.project, ns))
    globals_by_project = defaultdict(set)
    for f in files:
        globals_by_project[f.project] |= f.global_usings

    # ---- inside the assembly ----
    own_files = [f for f in files if f.project == args.project]
    edges = Counter()
    evidence = defaultdict(list)
    for f in own_files:
        for line, name, (proj, ns), ns_here in refs_of(f, index, {args.project}, globals_by_project[args.project]):
            a, b = collapse(ns_here, depth), collapse(ns, depth)
            if a != b:
                edges[(a, b)] += 1
                evidence[(a, b)].append(f"{rel(f.path)}:{line} {name}")
    nodes = sorted({f_ns for e in edges for f_ns in e} | {collapse(ns, depth) for f in own_files for _, ns, _, _ in f.types})
    cycles = sccs(nodes, list(edges))
    in_cycle = {(a, b) for a, b in edges for c in cycles if a in c and b in c}

    root = os.path.commonprefix([n + "." for n in nodes if n != "(global)"]).rpartition(".")[0]
    label = lambda n: (n[len(root) + 1:] if root and n.startswith(root + ".") else n) or n
    lines = ["```mermaid", "flowchart LR"]
    for n in nodes:
        lines.append(f'  {mermaid_id(n)}["{label(n)}"]')
    styles = []
    for k, ((a, b), w) in enumerate(sorted(edges.items())):
        lines.append(f"  {mermaid_id(a)} -->|{w}| {mermaid_id(b)}")
        if (a, b) in in_cycle:
            styles.append(f"  linkStyle {k} stroke:#d62728,stroke-width:2px")
    lines += styles
    lines.append("```")
    lines.append("")
    lines.append(f"Namespaces of {target['assembly']} collapsed to {depth} segments"
                 f"{f', shown without the {root}. prefix' if root else ''}. Edge label: type references "
                 f"(file, line, type) from one to the other. Red: part of a cycle "
                 f"({len(cycles)} cycle group{'s' if len(cycles) != 1 else ''}, {len(in_cycle)} edges).")
    diagram = "\n".join(lines)

    # ---- consumers: who outside the assembly uses each namespace ----
    users = defaultdict(lambda: defaultdict(set))
    for f in files:
        if f.project == args.project or projects[f.project]["test"]:
            continue
        reach = reachable(graph, f.project)
        if args.project not in reach:
            continue
        vis = {args.project} | {f.project}
        for line, name, (proj, ns), _ in refs_of(f, index, vis, globals_by_project[f.project]):
            if proj == args.project:
                users[collapse(ns, depth)][f.project].add(rel(f.path))
    c_lines = ["| Namespace | Production projects using it (files) |", "|---|---|"]
    for n in nodes:
        u = users.get(n, {})
        desc = ", ".join(f"{p} ({len(fs)})" for p, fs in sorted(u.items(), key=lambda x: -len(x[1]))) or "-"
        c_lines.append(f"| {label(n)} | {desc} |")
    consumers = "\n".join(c_lines)

    name = args.project
    for key, body in [(f"layer2-{name}", diagram), (f"layer2-{name}-consumers", consumers)]:
        if args.print or not replace_generated(key, body):
            if args.print:
                print(f"\n==== {key} ====\n{body}")

    if args.evidence:
        with open(args.evidence, "w", encoding="utf-8") as out:
            out.write(f"# Evidence for {name} (depth {depth})\n\n## Cycles\n")
            for c in cycles:
                out.write(f"- {sorted(c)}\n")
            out.write("\n## Cycle edges with examples\n")
            for (a, b) in sorted(in_cycle):
                out.write(f"\n### {a} -> {b} ({edges[(a, b)]})\n")
                for e in evidence[(a, b)][:25]:
                    out.write(f"- {e}\n")
            out.write("\n## All edges\n")
            for (a, b), w in sorted(edges.items(), key=lambda x: -x[1]):
                out.write(f"- {a} -> {b}: {w}  e.g. {evidence[(a, b)][0]}\n")
            spans = [(rel(f.path), *s) for f in own_files for s in type_spans(f)]
            out.write("\n## Largest types (lines)\n")
            for p, tname, ns, line, length, params in sorted(spans, key=lambda x: -x[4])[:20]:
                out.write(f"- {tname} ({ns}) {length} lines, ctor params {params}: {p}:{line}\n")
            out.write("\n## Most constructor parameters\n")
            for p, tname, ns, line, length, params in sorted(spans, key=lambda x: -x[5])[:20]:
                out.write(f"- {tname} ({ns}) {params} params, {length} lines: {p}:{line}\n")
            out.write("\n## Static mutable state / singletons\n")
            for f in own_files:
                if isinstance(f, XamlInfo):
                    continue
                for i, l in enumerate(f.lines, 1):
                    if "const " in l:
                        continue
                    if STATIC_MUTABLE.search(l) or STATIC_READONLY_COLLECTION.search(l) or SINGLETON.search(l):
                        out.write(f"- {rel(f.path)}:{i}: {l.strip()[:140]}\n")
            out.write("\n## Service-locator calls\n")
            for f in own_files:
                if isinstance(f, XamlInfo):
                    continue
                for i, l in enumerate(f.lines, 1):
                    if LOCATOR.search(l):
                        out.write(f"- {rel(f.path)}:{i}: {l.strip()[:140]}\n")
            out.write("\n## Consumers by namespace (file lists)\n")
            for n in nodes:
                for p, fs in sorted(users.get(n, {}).items()):
                    out.write(f"- {n} <- {p}: {', '.join(sorted(fs)[:10])}{' ...' if len(fs) > 10 else ''}\n")
        print(f"evidence written to {args.evidence}")


if __name__ == "__main__":
    main()
