"""Renders the sfxer patches in this folder into OpenGLTest/assets/sfx.

Each <clip>.json here is one sfxer patch (sfxer is a separate checkout, see README.md in this folder) and
renders to assets/sfx/<clip>.wav as 16-bit stereo 44100 Hz, the only format SfxManager loads. A clip's group is its
name without the trailing _N (SfxLibrary.GroupOf).

    python -I tools/sfx-patches/render.py --sfxer <path to the sfxer checkout> [clip or group ...] [--check]

With names, only those clips (or every clip of those groups) render. --check renders nothing and fails when a patch
has no .wav or a .wav of these groups has no patch. Prints one line per clip: length, peak, loudness, warnings.
"""
import argparse
import json
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SFX = os.path.normpath(os.path.join(HERE, "..", "..", "OpenGLTest", "assets", "sfx"))


def group_of(clip):
    return re.sub(r"_\d+$", "", clip)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("names", nargs="*")
    parser.add_argument("--sfxer", default=os.environ.get("SFXER_HOME"))
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()

    clips = sorted(f[:-5] for f in os.listdir(HERE) if f.endswith(".json"))
    if args.names:
        clips = [c for c in clips if c in args.names or group_of(c) in args.names]

    if args.check:
        missing = [c for c in clips if not os.path.exists(os.path.join(SFX, c + ".wav"))]
        groups = {group_of(c) for c in clips}
        orphans = [f for f in sorted(os.listdir(SFX)) if f.endswith(".wav") and group_of(f[:-4]) in groups
                   and f[:-4] not in clips]
        for c in missing:
            print(f"no .wav rendered for patch {c}.json")
        for f in orphans:
            print(f"{f} has no patch")
        return 1 if missing or orphans else 0

    if not args.sfxer:
        parser.error("--sfxer (or SFXER_HOME) must point at the sfxer checkout, built with `bun run build`")
    cli = os.path.join(args.sfxer, "packages", "cli", "dist", "main.js")
    failed = 0
    for clip in clips:
        run = subprocess.run(
            ["bun", cli, "render", os.path.join(HERE, clip + ".json"), "-o", os.path.join(SFX, clip + ".wav"),
             "--rate", "44100", "--json"], capture_output=True, text=True)
        if run.returncode != 0:
            failed += 1
            print(f"{clip}: FAILED {run.stderr.strip() or run.stdout.strip()}")
            continue
        out = json.loads(run.stdout)
        report = out["report"]
        warnings = list(out.get("render_warnings") or []) + list(report.get("warnings") or [])
        print(f"{clip}: {report['duration_ms']:.0f} ms, peak {report['level']['peak_db']:.1f} dBFS, "
              f"{report['level']['lufs']:.1f} LUFS"
              + "".join(f"\n    ! {w}" for w in warnings))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
