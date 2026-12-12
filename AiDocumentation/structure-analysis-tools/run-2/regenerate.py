"""Regenerates every diagram and table in AiDocumentation/structure-analysis-2.md.

    python AiDocumentation/structure-analysis-tools/run-2/regenerate.py

Only the blocks between <!-- generated:... --> markers change; the findings are hand-written and need re-checking
by hand when the diagrams change. The depth per assembly is the one the analysis used: deep enough to show the
structure, shallow enough to stay under about 40 nodes.
"""
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))

ASSEMBLIES = {
    "GameWorld.Core": 3,
    "Shared.Ui": 4,
    "AssetEditor": 3,
    "Editors.Shared.Core": 5,
    "Shared.GameFormats": 3,
    "Shared.Core": 3,
    "AssetEditor.Hosting": 3,
    "Editors.KitbasherEditor": 4,
    "Editors.Audio": 4,
    "Editors.AudioEditor": 4,
    "Editors.MusicProjectEditor": 4,
    "Editors.CscEditor": 4,
    "Editors.BmdEditor": 4,
    "Editors.GltfImportExport": 4,
}


def run(*args):
    print(">", " ".join(args), flush=True)
    subprocess.run([sys.executable, *args], check=True)


if __name__ == "__main__":
    run(os.path.join(HERE, "project_graph.py"))
    for name, depth in ASSEMBLIES.items():
        run(os.path.join(HERE, "namespace_graph.py"), name, *(["--depth", str(depth)] if depth else []))
