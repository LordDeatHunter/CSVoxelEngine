"""Lets a generator name a texture by its flat path while the file sits in a group folder.

The tiles of assets/textures/blocks and the sprites of assets/textures/items are sorted into group folders (chests, trees,
tools...) that mean nothing to the game: a file's name alone is its name. So no generator spells the group out. Importing
this module makes every open and every exists() of ``textures/blocks/<name>.png`` (or items) reach the file of that name in
whichever group holds it. A new texture is written where the path says, straight into blocks/ or items/, with a reminder to
move it into a group.
"""
import builtins
import functools
import io
import os
import sys

TEXTURES = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "OpenGLTest", "assets", "textures")
FOLDERS = {os.path.normcase(os.path.join(TEXTURES, kind)) for kind in ("blocks", "items")}


@functools.cache
def groups(folder):
    """The path of every file in the folder's groups, by file name."""
    return {name.lower(): os.path.join(at, name) for at, _, names in os.walk(folder) if at != folder for name in names}


def grouped(path):
    """The path itself, or the grouped file it means when it names one of the two folders' textures flat."""
    if not isinstance(path, (str, os.PathLike)):
        return path
    folder, name = os.path.split(os.path.abspath(path))
    if os.path.normcase(folder) not in FOLDERS or not name.lower().endswith(".png"):
        return path
    return groups(os.path.normcase(folder)).get(name.lower(), path)


def _install():
    real_open, real_exists = io.open, os.path.exists

    @functools.wraps(real_open)
    def open_grouped(file, mode="r", *args, **kwargs):
        found = grouped(file)
        if found is file and "r" not in mode and isinstance(file, (str, os.PathLike)):
            at = os.path.abspath(file)
            if os.path.normcase(os.path.dirname(at)) in FOLDERS and not real_exists(at):
                print(f"new texture {os.path.basename(at)}: move it into a group folder", file=sys.stderr)
        return real_open(found, mode, *args, **kwargs)

    # Pillow opens through builtins, pathlib through io
    builtins.open = io.open = open_grouped
    os.path.exists = lambda path: real_exists(grouped(path))


_install()
