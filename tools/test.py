"""Run the xUnit suite the fast way.

Usage (from the repo root, Release only):
  python tools/test.py                    fast tier: everything but Category=Slow and Category=Probe
  python tools/test.py --changed          only the test areas the changed files map to (fast tier)
  python tools/test.py --changed master   same, diffing against another base (default: merge-base with master)
  python tools/test.py --full             every test except probes (the pre-merge gate)
  python tools/test.py --filter "<expr>"  a hand-written dotnet test filter, still split and tiered
  python tools/test.py --print-filter --changed   print the filter and exit
Options: --no-build, --slow (keep Category=Slow in a --changed/--filter run), --probes (keep probes too).

Why it is faster than one `dotnet test`: the "Worldgen seed" collection (tests that swap the
process-global seed, marked Isolation=Seed) runs serially after every parallel collection when it
shares a process with them. Here it runs in its own processes, sharded by namespace, at the same time
as the parallel rest; every process has its own statics, so the seed swaps cannot reach the others.
"""
import argparse
import os
import re
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
TEST_PROJECT = REPO / "OpenGLTest.Tests" / "VoxelEngine.Tests.csproj"
TEST_ROOT = REPO / "OpenGLTest.Tests"
NS = "VoxelEngine.Tests."
SEED = "Isolation=Seed"
NOT_SEED = "Isolation!=Seed"
NOT_SLOW = "Category!=Slow"
NOT_PROBE = "Category!=Probe"

# Seed-process shards: name prefixes each, a class goes to the first shard that names it and the last shard takes
# the rest. Balanced on the measured serial time of the collection (the loopback server tests hold over half of it).
SEED_SHARDS = [["Networking.ServerSide.GameServerTests"], ["Networking."], ["WorldGen."]]

EVERYTHING = None  # a changed file that can affect any test: run the whole tier

# Changed path (repo-relative, forward slashes) -> test namespaces (relative to VoxelEngine.Tests.).
DATA_AREAS = {
    "blocks": ["Content.", "Interaction.", "Chunks."],
    "items": ["Content.", "Items."],
    "loot": ["Content.", "Items."],
    "recipes": ["Content.", "Items."],
    "molten": ["Content.", "Items."],
    "entities": ["Content.", "Entities."],
    "trees": ["Content.", "WorldGen.Trees.", "Simulation."],
    "spell": ["Content.", "Magic."],
    "aspects": ["Content.", "Magic."],
    "effects": ["Content.", "Magic."],
    "quests": ["Content.", "Quests."],
    "structures": ["Content.", "WorldGen.Structures."],
    "dungeons": ["Content.", "WorldGen.Structures."],
}


def areas_for(path: str):
    """The test namespaces one changed file maps to; EVERYTHING, or [] for no tests."""
    parts = path.split("/")
    if path.startswith("OpenGLTest/src/"):
        rest = parts[2:]
        if len(rest) == 1 or rest[0] in ("Config", "Core"):
            return EVERYTHING  # World/Program/WorldSeed and the shared constants and helpers
        return [rest[0] + "."] if (TEST_ROOT / rest[0]).is_dir() else []
    if path.startswith("OpenGLTest/assets/data/"):
        return DATA_AREAS.get(parts[3], ["Content."]) if len(parts) > 4 else ["Content."]
    if path.startswith("OpenGLTest/assets/shaders/"):
        return ["Rendering.", "Graphics."]
    if path.startswith("OpenGLTest/assets/models/"):
        return ["Content.", "Entities.", "DevStudio."]
    if path.startswith("OpenGLTest/assets/sfx/"):
        return ["Audio."]
    if path.startswith("OpenGLTest/visual-examples/"):
        return ["VisualTest."]
    if path.startswith("OpenGLTest.Tests/Support/") or path.endswith(".csproj") or path.endswith(".props"):
        return EVERYTHING
    if path.startswith("OpenGLTest.Tests/") and path.endswith(".cs"):
        return test_classes_in(REPO / path)
    if path.startswith("OpenGLTest.Server/"):
        return ["Networking."]
    if path.startswith("OpenGLTest.DevStudio/"):
        return ["DevStudio."]
    return []  # docs, plans, tools, art: nothing to test


def test_classes_in(file: Path):
    """The fully qualified classes a test file declares (a deleted file has none)."""
    if not file.exists():
        return []
    text = file.read_text(encoding="utf-8", errors="replace")
    ns = re.search(r"^namespace\s+([\w.]+)\s*;", text, re.M)
    if not ns or not ns.group(1).startswith(NS.rstrip(".")):
        return []
    prefix = ns.group(1)[len(NS):] + "." if ns.group(1) != NS.rstrip(".") else ""
    return [f"{prefix}{c}." for c in re.findall(r"^\s*public\s+(?:sealed\s+|static\s+)*class\s+(\w+)", text, re.M)]


def changed_files(base: str | None):
    def git(*args):
        return subprocess.run(["git", *args], cwd=REPO, capture_output=True, text=True, check=True).stdout
    if base is None:
        base = git("merge-base", "HEAD", "master").strip()
    files = set(git("diff", "--name-only", base).split())  # committed since base + working tree
    files |= set(git("ls-files", "--others", "--exclude-standard").split())
    return sorted(files)


def changed_filter(base: str | None):
    """A filter over the namespaces the changed files map to: '' for everything, None for nothing."""
    prefixes = set()
    shown = 0
    for f in changed_files(base):
        a = areas_for(f)
        if a is EVERYTHING:
            print(f"  {f} -> whole tier")
            return ""
        if a and shown < 20:
            print(f"  {f} -> {', '.join(a)}")
            shown += 1
        prefixes.update(a)
    if shown == 20:
        print("  ...")
    if not prefixes:
        return None
    if len(prefixes) > 40:
        # Keep the filter far below the Windows command-line limit: widen to the top-level folders.
        prefixes = {p.split(".")[0] + "." for p in prefixes}
    # Drop a prefix another one already covers (Chunks. covers Chunks.Meshing.X.).
    kept = sorted(p for p in prefixes if not any(q != p and p.startswith(q) for q in prefixes))
    return "|".join(f"FullyQualifiedName~{NS}{p}" for p in kept)


def conj(*terms):
    return "&".join(f"({t})" if "|" in t else t for t in terms if t)


def untaken(taken: list[str]):
    return "&".join(f"FullyQualifiedName!~{NS}{p}" for p in taken)


def plan_runs(user_filter: str, tier: list[str]):
    """(label, filter) per process: the parallel rest, plus the seed collection in shards."""
    runs = [("parallel", conj(user_filter, NOT_SEED, *tier))]
    taken = []
    for shard in SEED_SHARDS:
        names = "|".join(f"FullyQualifiedName~{NS}{p}" for p in shard)
        runs.append((f"seed {'+'.join(p.rstrip('.') for p in shard)}", conj(user_filter, SEED, names, untaken(taken), *tier)))
        taken += shard
    rest = untaken(taken)
    runs.append(("seed rest", conj(user_filter, SEED, rest, *tier)))
    return runs


def run_one(label, filt, results_dir):
    trx = f"{re.sub(r'[^a-z]+', '-', label.lower())}.trx"
    cmd = ["dotnet", "test", str(TEST_PROJECT), "-c", "Release", "--no-build", "--nologo",
           "--filter", filt, "--logger", f"trx;LogFileName={trx}", "--results-directory", str(results_dir)]
    p = subprocess.run(cmd, cwd=REPO, capture_output=True, text=True)
    return label, p, results_dir / trx


def summarize(trx: Path):
    if not trx.exists():
        return None
    ns = "{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}"
    root = ET.parse(trx).getroot()
    counts = {"Passed": 0, "Failed": 0, "NotExecuted": 0}
    failed = []
    for r in root.iter(ns + "UnitTestResult"):
        o = r.get("outcome")
        counts[o] = counts.get(o, 0) + 1
        if o == "Failed":
            msg = r.find(f"{ns}Output/{ns}ErrorInfo/{ns}Message")
            failed.append((r.get("testName"), (msg.text or "").strip().splitlines()[0][:200] if msg is not None and msg.text else ""))
    return counts, failed


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--changed", nargs="?", const="", metavar="BASE")
    ap.add_argument("--full", action="store_true")
    ap.add_argument("--filter", default="")
    ap.add_argument("--slow", action="store_true")
    ap.add_argument("--probes", action="store_true")
    ap.add_argument("--no-build", action="store_true")
    ap.add_argument("--print-filter", action="store_true")
    a = ap.parse_args()

    user = a.filter
    if a.changed is not None:
        f = changed_filter(a.changed or None)
        if f is None:
            print("No changed file maps to a test area: nothing to run (the build still checks compilation).")
            f = "FullyQualifiedName=None.Nothing"
        user = conj(user, f)
    tier = ([] if a.probes else [NOT_PROBE]) + ([] if a.full or a.slow else [NOT_SLOW])
    runs = plan_runs(user, tier)

    if a.print_filter:
        for label, filt in runs:
            print(f"{label}: {filt}")
        return 0

    if not a.no_build:
        b = subprocess.run(["dotnet", "build", str(TEST_PROJECT), "-c", "Release", "--nologo", "-v", "q"], cwd=REPO)
        if b.returncode != 0:
            return b.returncode

    results_dir = Path(tempfile.mkdtemp(prefix="voxel-tests-"))
    total = {"Passed": 0, "Failed": 0, "NotExecuted": 0}
    all_failed = []
    broken = []
    with ThreadPoolExecutor(len(runs)) as pool:
        for label, p, trx in pool.map(lambda r: run_one(*r, results_dir), runs):
            s = summarize(trx)
            if s is None:
                if "No test matches" in p.stdout + p.stderr:
                    print(f"[{label}] no tests match")
                    continue
                broken.append(label)
                print(f"[{label}] dotnet test produced no results (exit {p.returncode}):\n{(p.stdout + p.stderr)[-3000:]}")
                continue
            counts, failed = s
            print(f"[{label}] passed {counts['Passed']}, failed {counts['Failed']}, skipped {counts['NotExecuted']}")
            for k in total:
                total[k] += counts.get(k, 0)
            all_failed += failed
    print(f"TOTAL passed {total['Passed']}, failed {total['Failed']}, skipped {total['NotExecuted']}  (trx files in {results_dir})")
    for name, msg in all_failed:
        print(f"  FAIL {name}: {msg}")
    return 1 if all_failed or broken else 0


if __name__ == "__main__":
    sys.exit(main())
