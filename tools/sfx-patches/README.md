# Sound effect patches

Every synthesized clip under `OpenGLTest/assets/sfx` has its source here: one sfxer patch per clip,
`<clip>.json`, where the clip's group is its name without the trailing `_N` (`place_stone_2` is the second
variant of `place_stone`). The game picks a random variant of a group each time it plays.

sfxer is a separate checkout (a bun project; build it once with `bun install` and `bun run build`). Point the
scripts at it with `--sfxer <path>` or the `SFXER_HOME` environment variable.

## Changing or adding a sound

1. Edit the group in `make_patches.py` (or add a `@group("name", variants, lufs)` function) and run
   `python -I tools/sfx-patches/make_patches.py <group>`. It rewrites that group's patch JSONs, so tune there
   rather than in the JSON, or the next run undoes it.
2. Render: `python -I tools/sfx-patches/render.py <group>`. It writes the wavs as 16-bit stereo 44100 Hz
   (sfxer's `--rate 44100`), the only format `SfxManager` loads, and prints each clip's length, peak, loudness
   and sfxer's warnings. `render.py --check` fails when a patch has no wav.
3. Listen, and ask sfxer what it hears (`bun sfx judge <wav>`): a place that reads as a drum or a hurt that
   reads as a laser is a patch to rework, whatever the numbers say.
4. Name the group from content (`sfx`, `placeSfx`, `breakSfx` on a block, `hitSfx`/`deathSfx` on an entity,
   `use.sfx` on an item; see `docs/agents/content-blocks-items.md` and "Mob sounds" in
   `docs/agents/entities.md`) or, for a sound code plays, add a constant to `SfxLibrary`. `ContentSoundsTests`
   fails when anything names a group with no clips.

## Loudness

Clips are leveled against the hand-made ones (integrated LUFS, as sfxer's render report measures it), so a
new sound sits in the mix without a per-group volume:

| kind | LUFS |
|---|---|
| explosion | -14 |
| player death, player hurt | -15, -16 |
| block break, mob hit and death | -17 |
| pickups, chimes, station and waystone cues | -18 to -20 |
| block place, landings | -19 to -20 |
| duck hit and death, duck quacks | -18, -21 |
| item uses, a fire starter's strike and fizzle, plops, plants and other soft sounds | -21 to -24 |
| panel open and close | -24 |
| interface clicks, button press and release | -26, -28 |

Frequent groups have 2-4 variants; rare one-off cues have one.

## Reversed pairs

A sound that is another one backwards is not authored: `reversed_group("ui_close", "ui_open", lufs)` in
`make_patches.py` writes the source group's patches again with `"master": { "reverse": true }`, and sfxer renders
the same samples mirrored (its quiet tail cut short, so the reversed clip speaks at once). The panel's close is its
open reversed and a button's release (`ui_release`) is its press (`ui_press`) reversed. Change the source group and
run both through `make_patches.py` and `render.py`.

## Voices and bodies

`voice(...)` in `make_patches.py` is a throat: a saw buzz with a little breath noise through a formant, either a
vowel (the player's grunt and groan, the small animals' squeak) or the script's own resonances (`BILL`, the duck's
quack). `thud(...)` is a body blow made of band-passed noise with nothing under 100 Hz. Use it instead of a swept
sine wherever something lands, hits or breaks: the sine under a hit is what makes a clip read as a drum.

## References

The glass break, the splash and plop, the eating crunch, the duck, the panel's bag rustle, the fire starter's
scrape and fizzle, the player's grunt, the body hits, the waystone whoosh and the button click were shaped against
measurements of CC0 recordings (their spectrum and envelope, through sfxer's `analyze`, and what its `judge` hears
in them). No recording is used as patch material and none is in this
repository: every clip here is synthesized from its patch.
