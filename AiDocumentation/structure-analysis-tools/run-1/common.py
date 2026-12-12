"""Shared helpers for the structure-analysis generators.

Every generator writes Mermaid into AiDocumentation/structure-analysis-1.md between marker comments:

    <!-- generated:NAME -->
    ...replaced on each run...
    <!-- /generated:NAME -->

so re-running the scripts refreshes the diagrams in place and leaves the hand-written findings alone.
"""
import os
import re
import sys

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
DOC = os.path.join(REPO, "AiDocumentation", "structure-analysis-1.md")
sys.stdout.reconfigure(encoding="utf-8")
SKIP_DIRS ={"bin", "obj", ".git", ".vs", ".claude", "_scratch", "node_modules", "DevPlugins", "packages"}


def walk_files(root, suffix):
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = [d for d in dirnames if d not in SKIP_DIRS]
        for f in filenames:
            if f.endswith(suffix):
                yield os.path.join(dirpath, f)


def rel(path):
    return os.path.relpath(path, REPO).replace("\\", "/")


def mermaid_id(name):
    return re.sub(r"[^A-Za-z0-9_]", "_", name)


def replace_generated(name, body, doc=DOC):
    """Replace the block between the markers for NAME. Prints the block if the doc or markers are missing."""
    start, end = f"<!-- generated:{name} -->", f"<!-- /generated:{name} -->"
    if not os.path.exists(doc):
        print(body)
        return False
    with open(doc, encoding="utf-8") as f:
        text = f.read()
    i, j = text.find(start), text.find(end)
    if i < 0 or j < 0:
        print(f"[{name}] markers not found in {rel(doc)}; printing instead", file=sys.stderr)
        print(body)
        return False
    text = text[: i + len(start)] + "\n" + body.rstrip() + "\n" + text[j:]
    with open(doc, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    return True
