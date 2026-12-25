"""Renders the sfxer patches in this folder into OpenGLTest/assets/sfx.

Each <clip>.json here is one sfxer patch (sfxer is a separate checkout, see README.md in this folder) and
renders to assets/sfx/<clip>.wav as 16-bit stereo 44100 Hz, the only format SfxManager loads. A clip's group is its
name without the trailing _N (SfxLibrary.GroupOf). A patch in a folder here (ambience/) renders into the same folder there.

music/<track>.json is a looping track ("master": {"loop": true, "loop_mode": "wrap"}): it becomes music/<track>.mp3, which
runs on past the loop's end, and its loop's length goes into music/tracks.json (MusicLibrary). That needs ffmpeg.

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
import tempfile
import wave

HERE = os.path.dirname(os.path.abspath(__file__))
SFX = os.path.normpath(os.path.join(HERE, "..", "..", "OpenGLTest", "assets", "sfx"))


def group_of(clip):
    return re.sub(r"_\d+$", "", clip)


def patches():
    found = []
    for folder, _, files in os.walk(HERE):
        within = os.path.relpath(folder, HERE).replace(os.sep, "/")
        found += [f[:-5] if within == "." else f"{within}/{f[:-5]}" for f in files if f.endswith(".json")]
    return sorted(found)


def is_music(clip):
    return clip.startswith("music/")


def target(clip):
    return os.path.join(SFX, *clip.split("/")) + (".mp3" if is_music(clip) else ".wav")


# The game's jump back lands this much into the loop at most (AudioConfig.MusicLoopLeadSeconds, with room for the encoder)
MUSIC_TAIL_SECONDS = 1.0


def encode_music(clip, wav):
    """The rendered loop, then its first second once more, as .mp3; its exact length into tracks.json."""
    with wave.open(wav, "rb") as f:
        rate, frames = f.getframerate(), f.getnframes()
    tail = int(MUSIC_TAIL_SECONDS * rate)
    run = subprocess.run(
        ["ffmpeg", "-v", "error", "-y", "-i", wav, "-filter_complex",
         f"[0]asplit[a][b];[b]atrim=end_sample={tail}[c];[a][c]concat=n=2:v=0:a=1", "-map_metadata", "-1",
         "-c:a", "libmp3lame", "-b:a", "160k", target(clip)], capture_output=True, text=True)
    if run.returncode != 0:
        raise SystemExit(f"{clip}: ffmpeg failed: {run.stderr.strip()}")
    manifest = os.path.join(SFX, "music", "tracks.json")
    tracks = {}
    if os.path.exists(manifest):
        with open(manifest, encoding="utf-8") as f:
            tracks = json.load(f)
    tracks[clip.split("/", 1)[1]] = {"loopMs": round(frames * 1000 / rate, 4)}
    with open(manifest, "w", encoding="utf-8", newline="\r\n") as f:
        json.dump(dict(sorted(tracks.items())), f, indent=2)
        f.write("\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("names", nargs="*")
    parser.add_argument("--sfxer", default=os.environ.get("SFXER_HOME"))
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()

    clips = patches()
    if args.names:
        clips = [c for c in clips if c in args.names or group_of(c) in args.names]

    if args.check:
        missing = [c for c in clips if not os.path.exists(target(c))]
        groups = {group_of(c) for c in clips}
        orphans = [f for f in sorted(os.listdir(SFX)) if f.endswith(".wav") and group_of(f[:-4]) in groups
                   and f[:-4] not in clips]
        for c in missing:
            print(f"nothing rendered for patch {c}.json")
        for f in orphans:
            print(f"{f} has no patch")
        return 1 if missing or orphans else 0

    if not args.sfxer:
        parser.error("--sfxer (or SFXER_HOME) must point at the sfxer checkout, built with `bun run build`")
    cli = os.path.join(args.sfxer, "packages", "cli", "dist", "main.js")
    failed = 0
    for clip in clips:
        os.makedirs(os.path.dirname(target(clip)), exist_ok=True)
        wav = os.path.join(tempfile.gettempdir(), clip.replace("/", "_") + ".wav") if is_music(clip) else target(clip)
        run = subprocess.run(
            ["bun", cli, "render", os.path.join(HERE, clip + ".json"), "-o", wav, "--rate", "44100", "--json"],
            capture_output=True, text=True)
        if run.returncode != 0:
            failed += 1
            print(f"{clip}: FAILED {run.stderr.strip() or run.stdout.strip()}")
            continue
        if is_music(clip):
            encode_music(clip, wav)
            os.remove(wav)
        out = json.loads(run.stdout)
        report = out["report"]
        warnings = list(out.get("render_warnings") or []) + list(report.get("warnings") or [])
        print(f"{clip}: {report['duration_ms']:.0f} ms, peak {report['level']['peak_db']:.1f} dBFS, "
              f"{report['level']['lufs']:.1f} LUFS"
              + "".join(f"\n    ! {w}" for w in warnings))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
