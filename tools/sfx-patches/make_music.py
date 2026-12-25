"""Writes the boss music's sfxer patches: music/<track>.json from the scores in scores/<track>.py.

    python -I tools/sfx-patches/make_music.py [track ...] [--sfxer <path>] [--proof]

--proof writes nothing: it reads every score for notes an instrument does not have and for long notes a semitone apart
(some are meant), which needs the sfxer checkout for the instruments' ranges. Render with render.py music/<track>.
"""
import argparse
import importlib
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SCORES = os.path.join(HERE, "scores")
sys.path.insert(0, SCORES)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("tracks", nargs="*")
    parser.add_argument("--sfxer", default=os.environ.get("SFXER_HOME"))
    parser.add_argument("--proof", action="store_true")
    args = parser.parse_args()
    if args.proof and not args.sfxer:
        parser.error("--proof needs --sfxer (or SFXER_HOME)")
    tracks = args.tracks or sorted(f[:-3] for f in os.listdir(SCORES) if f.endswith(".py") and f != "orchestra.py")
    for track in tracks:
        piece = importlib.import_module(track).write()
        if args.proof:
            marks = piece.proof(args.sfxer)
            print(f"{track}: {len(marks)} marks" + "".join(f"\n    {m}" for m in marks))
            continue
        patch = piece.patch()
        os.makedirs(os.path.join(HERE, "music"), exist_ok=True)
        with open(os.path.join(HERE, "music", track + ".json"), "w", encoding="utf-8", newline="\r\n") as f:
            head = {k: v for k, v in patch.items() if k not in ("layers", "master")}
            f.write(json.dumps(head)[:-1] + ',\n "layers": [\n')
            for i, layer in enumerate(patch["layers"]):
                notes = layer.pop("notes")
                f.write("  " + json.dumps(layer)[:-1] + ', "notes": [\n')
                f.write(",\n".join("    " + ", ".join(json.dumps(n) for n in notes[k: k + 4]) for k in range(0, len(notes), 4)))
                f.write("\n  ]}" + (",\n" if i + 1 < len(patch["layers"]) else "\n"))
            f.write(' ],\n "master": ' + json.dumps(patch["master"]) + "}\n")
        print(f"{track}: {patch['duration'] / 1000:.1f} s, {len(patch['layers'])} parts")
    return 0


if __name__ == "__main__":
    sys.exit(main())
