"""Splits the UI strings between the host and the plugins.

Each plugin keeps its strings in Language_{En,Cn,Fr}.json beside its csproj (Directory.Build.props embeds them), and
the host keeps the rest in AssetEditor/Language_*.json. This script decides where each key belongs and rewrites every
language file to match. A translation left with no keys loses its file, and that language shows the English text.
Run it from anywhere, after merging a branch that added keys to the host files:

    python Tools/split_language_files.py           # rewrite the files
    python Tools/split_language_files.py --check   # only report; exits 1 if any file would change

Where a key goes, in order:
1. MenuBar.Editors.<id> goes to the plugin that declares the EditorId <id>. MenuBar.Editors.Section.<name> stays in the
   host when <name> is one of EditorsMenuSection's constants, since core titles those sections.
2. A key the source (.cs, .xaml) uses in one plugin project only goes to that plugin. A key used by the host, a core
   project (Shared.*, GameWorld.*) or more than one plugin stays in the host. Test projects don't count.
3. A key no source names in full (it's built at runtime, or unused) stays in the plugin file that has it. One in the
   host goes where most keys sharing its longest prefix went by rule 2, or stays in the host if there are none or
   it's a tie.

It's idempotent. A file keeps the order of the keys it already has, and keys new to it follow in the order of the
files they came from (host first). Blank lines between groups and each line's exact text are kept. A key defined in
more than one file takes the host's value, since in-flight branches add keys there.
"""

import argparse
import json
import os
import re
import subprocess
import sys
from collections import Counter, defaultdict

LANGUAGES = ["En", "Cn", "Fr"]
HOST = "AssetEditor"
KEY_LINE = re.compile(r'^\s*("(?:[^"\\]|\\.)*")\s*:(.*?),?\s*$')
TOKEN = re.compile(r"[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+")
EDITOR_ID = re.compile(r'EditorId\s+\w+\s*=\s*new(?:\s+EditorId)?\s*\(\s*"([^"]+)"\s*\)')
PLUGIN_ATTRIBUTE = re.compile(r"\[assembly:\s*AssetEditorPlugin\s*\(")
PLUGIN_INFO = re.compile(r'PluginInfo\s+Info\s*=>\s*new\s*(?:PluginInfo)?\s*\(\s*"([^"]+)"')
CORE_SECTIONS = re.compile(r"static\s+class\s+EditorsMenuSection\s*\{(.*?)\n\s*\}", re.DOTALL)
CONSTANT = re.compile(r'const\s+string\s+\w+\s*=\s*"([^"]+)"')
SECTION_PREFIX = "MenuBar.Editors.Section."


def repo_root():
    return subprocess.check_output(["git", "rev-parse", "--show-toplevel"], cwd=os.path.dirname(os.path.abspath(__file__)), text=True).strip()


def git_files(root, *patterns):
    out = subprocess.check_output(["git", "ls-files", *patterns], cwd=root, text=True, encoding="utf-8")
    return [line for line in out.splitlines() if line]


def is_test_project(name):
    return name.startswith("Test.") or name.endswith("Test") or name.endswith("Tests")


class Project:
    def __init__(self, directory, name):
        self.directory = directory  # repo-relative, forward slashes
        self.name = name
        self.plugin_id = None

    @property
    def is_test(self):
        return is_test_project(self.name) or self.directory.startswith("Testing/")


def find_projects(root):
    by_dir = defaultdict(list)
    for path in git_files(root, "*.csproj"):
        by_dir[os.path.dirname(path)].append(os.path.splitext(os.path.basename(path))[0])
    projects = {}
    for directory, names in by_dir.items():
        # Editors/Audio holds Editors.Audio and Test.Audio; its files belong to the editor
        names.sort(key=is_test_project)
        projects[directory] = Project(directory, names[0])
    return projects


def owning_project(projects, path):
    directory = os.path.dirname(path)
    while True:
        if directory in projects:
            return projects[directory]
        if directory == "":
            return None
        directory = os.path.dirname(directory)


class LanguageFile:
    """One Language_<code>.json, kept line by line so rewriting changes nothing but which keys it holds."""

    def __init__(self, path):
        self.path = path
        self.entries = {}  # key -> (raw text of `"key": value` without indent or comma, blank line before)
        self.indent = "  "
        if not os.path.exists(path):
            return
        with open(path, encoding="utf-8-sig", newline="") as f:
            text = f.read()
        parsed = json.loads(text, object_pairs_hook=lambda pairs: pairs)
        blank = False
        for line in text.splitlines():
            if line.strip() == "":
                blank = True
                continue
            match = KEY_LINE.match(line)
            if match is None:
                continue
            key = json.loads(match.group(1))
            if key in self.entries:
                sys.exit(f"{path} defines {key} twice")
            if not self.entries:
                self.indent = line[:len(line) - len(line.lstrip())]
            raw = line.strip()
            if raw.endswith(","):
                raw = raw[:-1].rstrip()
            self.entries[key] = (raw, blank)
            blank = False
        if [k for k, _ in parsed] != list(self.entries):
            sys.exit(f"{path}: expected one key per line; couldn't read it line by line")

    def render(self):
        lines = ["{"]
        items = list(self.entries.values())
        for i, (raw, blank) in enumerate(items):
            if blank and i > 0:
                lines.append("")
            lines.append(self.indent + raw + ("," if i < len(items) - 1 else ""))
        lines.append("}")
        return "\r\n".join(lines) + "\r\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--check", action="store_true", help="report only; exit 1 if any file would change")
    args = parser.parse_args()

    root = repo_root()
    projects = find_projects(root)
    host_dir = next(d for d, p in projects.items() if p.name == HOST)

    # The plugins: projects whose source carries [assembly: AssetEditorPlugin], and the editor ids each declares
    editor_owner = {}
    sources = git_files(root, "*.cs", "*.xaml")
    texts = {}
    for path in sources:
        with open(os.path.join(root, path), encoding="utf-8-sig", errors="replace") as f:
            texts[path] = f.read()
    for path, text in texts.items():
        project = owning_project(projects, path)
        if project is None or project.is_test or project.name == HOST or not PLUGIN_ATTRIBUTE.search(text):
            continue
        info = PLUGIN_INFO.search(text)
        project.plugin_id = info.group(1) if info else project.name
    plugins = [p for p in projects.values() if p.plugin_id]
    for path, text in texts.items():
        project = owning_project(projects, path)
        if project in plugins:
            for editor_id in EDITOR_ID.findall(text):
                editor_owner[editor_id] = project.directory

    # The Editors menu sections core defines
    core_sections = set()
    for path, text in texts.items():
        project = owning_project(projects, path)
        if project is not None and not project.is_test and not project.plugin_id:
            for body in CORE_SECTIONS.findall(text):
                core_sections.update(CONSTANT.findall(body))
    if not core_sections:
        sys.exit("couldn't find EditorsMenuSection's constants")

    # Every file, and every key in any of them
    targets = [host_dir] + sorted(p.directory for p in plugins)
    files = {(d, lang): LanguageFile(os.path.join(root, d, f"Language_{lang}.json")) for d in targets for lang in LANGUAGES}
    all_keys = []
    seen = set()
    for d in targets:
        for key in files[(d, "En")].entries:
            if key not in seen:
                seen.add(key)
                all_keys.append(key)
    for (d, lang), lf in files.items():
        missing = [k for k in lf.entries if k not in seen]
        if missing:
            sys.exit(f"{lf.path} has keys no English file has, such as {missing[0]}")

    # Who uses each key
    users = defaultdict(set)
    for path, text in texts.items():
        project = owning_project(projects, path)
        if project is None or project.is_test:
            continue
        owner = project.directory if project.plugin_id else host_dir
        for token in set(TOKEN.findall(text)):
            if token in seen:
                users[token].add(owner)

    owner_of = {}
    unnamed = []
    editor_names = set()
    for key in all_keys:
        if key.startswith("MenuBar.Editors.") and key[len("MenuBar.Editors."):] in editor_owner:
            owner_of[key] = editor_owner[key[len("MenuBar.Editors."):]]
            editor_names.add(key)
        elif key.startswith(SECTION_PREFIX) and key[len(SECTION_PREFIX):] in core_sections:
            owner_of[key] = host_dir
            editor_names.add(key)
        elif users[key]:
            owner_of[key] = next(iter(users[key])) if len(users[key]) == 1 else host_dir
        else:
            unnamed.append(key)

    def prefixes(key):
        parts = key.split(".")
        return [".".join(parts[:i]) + "." for i in range(len(parts) - 1, 0, -1)]

    for key in unnamed:
        owner_of[key] = host_dir
        holder = next((d for d in targets if d != host_dir and key in files[(d, "En")].entries), None)
        if holder is not None:
            owner_of[key] = holder
            continue
        for prefix in prefixes(key):
            siblings = Counter(o for k, o in owner_of.items() if k.startswith(prefix) and k not in unnamed and k not in editor_names)
            if siblings:
                best = siblings.most_common()
                owner_of[key] = best[0][0] if len(best) == 1 or best[0][1] > best[1][1] else host_dir
                break

    # Rewrite
    changed = []
    for lang in LANGUAGES:
        values = {}
        for d in reversed(targets):  # the host's value wins
            values.update(files[(d, lang)].entries)
        for d in targets:
            lf = files[(d, lang)]
            kept = [k for k in lf.entries if owner_of[k] == d]
            new = [k for k in all_keys if owner_of[k] == d and k not in lf.entries and k in values]
            entries = {k: values[k] for k in kept + new}
            before = open(lf.path, encoding="utf-8-sig", newline="").read() if os.path.exists(lf.path) else None
            lf.entries = entries
            after = lf.render() if entries else None
            if after != before:
                changed.append((lf.path, after))

    counts = Counter(owner_of.values())
    for d in targets:
        print(f"{counts[d]:5} {d}")
    print(f"{len(unnamed)} keys no source names in full went by prefix")
    for path, after in changed:
        print(("would change " if args.check else "wrote ") + os.path.relpath(path, root).replace("\\", "/"))
        if not args.check:
            if after is None:
                os.remove(path)
            else:
                with open(path, "w", encoding="utf-8", newline="") as f:
                    f.write(after)
    if args.check and changed:
        sys.exit(1)


if __name__ == "__main__":
    main()
