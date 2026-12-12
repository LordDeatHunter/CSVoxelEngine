"""Run the xUnit suite the fast way.

Usage (from the repo root, Release only):
  python tools/test.py                    fast tier: everything but Category=Slow and Category=Probe
  python tools/test.py --full             every test except probes (the pre-merge gate)
  python tools/test.py --filter "<expr>"  a hand-written dotnet test filter, still split and tiered
  python tools/test.py --print-filter     print the per-process filters and exit
Options: --no-build, --slow (keep Category=Slow in a --filter run), --probes (keep probes too).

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
NS = "VoxelEngine.Tests."
SEED = "Isolation=Seed"
NOT_SEED = "Isolation!=Seed"
NOT_SLOW = "Category!=Slow"
NOT_PROBE = "Category!=Probe"

# Seed-process shards: a namespace prefix each, the last shard takes the rest. Balanced on the
# measured serial time of the collection (WorldGen holds about half of it).
SEED_SHARDS = [["WorldGen."], ["Chunks.", "Simulation."]]

def conj(*terms):
    return "&".join(f"({t})" if "|" in t else t for t in terms if t)


def plan_runs(user_filter: str, tier: list[str]):
    """(label, filter) per process: the parallel rest, plus the seed collection in shards."""
    runs = [("parallel", conj(user_filter, NOT_SEED, *tier))]
    taken = []
    for shard in SEED_SHARDS:
        names = "|".join(f"FullyQualifiedName~{NS}{p}" for p in shard)
        runs.append((f"seed {'+'.join(p.rstrip('.') for p in shard)}", conj(user_filter, SEED, names, *tier)))
        taken += shard
    rest = "&".join(f"FullyQualifiedName!~{NS}{p}" for p in taken)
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
    ap.add_argument("--full", action="store_true")
    ap.add_argument("--filter", default="")
    ap.add_argument("--slow", action="store_true")
    ap.add_argument("--probes", action="store_true")
    ap.add_argument("--no-build", action="store_true")
    ap.add_argument("--print-filter", action="store_true")
    a = ap.parse_args()

    user = a.filter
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
