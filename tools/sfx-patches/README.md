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
   `docs/agents/entities.md`) or, for a sound code plays, add a constant to `SfxLibrary`.

## Loops and music

A patch in a folder renders into the same folder of `assets/sfx`: `ambience/glide_wind.json` is the wind past an open
glider, a loop (`"master": { "loop": true }`) one class plays by itself, outside the groups.

A loop of something in the world (`fire_crackle`, `grapple_reel`, `frost_wisp_hum`, the electric machines' hums) is an
ordinary group of one clip with that flag, 3 to 8 seconds long, and the game holds it (`WorldSounds.Hold`). The game eases it
in and out, so the clip has no fade of its own.

`music/<track>.json` is a boss's music: a whole looping track (`"loop": true, "loop_mode": "wrap"`, so the first beat stays
sharp and the last bar rings over it). `render.py music/<track>` writes `assets/sfx/music/<track>.mp3`, the loop and its
first second once more, and the loop's exact length into `tracks.json`; the game jumps back by that length, so nothing is
heard of it. An entity file names its track (`"music": "<track>"`). ffmpeg has to be on the PATH.

## Writing music

The tracks play recorded instruments: sfxer's `instrument` source, whose samples (CC0, from VSCO 2 Community Edition and the
Versilian Community Sample Library) are in its `instruments/` folder with their origin and license. None of them is in
this repository, only the rendered tracks.

A track is a score, `scores/<track>.py`, in the small language of `scores/orchestra.py`: chords by bar
(`p.harmony(8, "Dm | Gm A7")`), phrases as text (`p.horns.line(8, "D4:2 F4:1 [D4 A4]:3 r:1", (.6, .8), slur=True)`: key,
length in beats, chords in brackets, a comma to breathe; the velocities are spread over the phrase), drums as patterns, and
patterns that follow the chords in plain Python. The module adds what players do (small differences in time and loudness, slurs,
swells), their seats and the hall. Never edit `music/<track>.json`: it is written from the score.

1. `python -I tools/sfx-patches/make_music.py <track> --proof --sfxer <path>` writes it and lists the notes an
   instrument does not have and the semitones that sound together. A rub in the tune may be meant; one in the accompaniment is a mistake.
2. `python -I tools/sfx-patches/render.py music/<track> --sfxer <path>` (one to two minutes a track).
3. Judge windows of ten seconds, since sfxer's `judge` hears no more of a file, against `--alt "8-bit chiptune music"`,
   `"a synthesizer"` and `"a cheap keyboard playing midi music"`, and look at the loudness over time: it has to rise and fall.

A track is 1:20 to 2:30 long at -18 LUFS, with at least two tunes, a passage where most players rest, and an end that leads into
its beginning.

## Loudness

Clips are leveled against the hand-made ones (integrated LUFS, as sfxer's render report measures it), so a
new sound sits in the mix without a per-group volume:

| kind | LUFS |
|---|---|
| explosion | -14 |
| player death, player hurt | -15, -16 |
| block break, mob hit and death, a shield's block, a blade's parry | -17, -17, -17, -18 |
| a multiblock forming, an anvil hit and its finishing blow | -17, -17, -18 |
| pickups, chimes, station and waystone cues, a finished hide, a yarn or a cloth done, a jellyfish's bounce, a fuse put out by water | -18 to -20 |
| block place, landings (`land_*`, played at 0.3 to 1 of this by the fall), a quern's product | -19 to -20 |
| a body leaving the water, an item put into a station (`insert_*`), a quern's, a spinning wheel's and a loom's turn | -21 to -23 |
| duck hit and death, duck quacks | -18, -21 |
| item uses, a fire starter's strike and fizzle, plops, plants and other soft sounds, salt, a bellows' return | -21 to -25 |
| a common mob's attack and its wind-up | -19 to -24 |
| a mob's idle call, a rope's creak | -21 to -24 |
| a felled tree: giving way, breaking and crashing; the ground's boom under it; its groan and its crown's rush (loops, a second or so) | -15; -19; -19, -17 |
| world loops (fire, reel, hums) | -23 to -25 |
| a flyer's wings; an angry wasp's | -22 to -23; -19 |
| thunder overhead, far off | -15, -20 |
| beds: open wind, cave draft | -21, -24 |
| panel open and close | -24 |
| interface clicks, button press and release | -26, -28 |
| footsteps (`step_*`) | -34 to -36 |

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

A low throat (`moo`) holds and glides a note, so it is cattle at any depth. A reptile must not: `croc` is a saw at 15 to 36 Hz
whose rate jumps by a third all the time, heard as beats, and `torn` is a scream out of grains of a recorded squeal, each at a
pitch of its own. Clicks alone (`rattle`) read as a zipper: keep a recorded grunt (`rumble`) under them. Wings (`wings`) are a saw
with a trembling rate and its fundamental cut, since the harmonics are the buzz; shorter than half a second it needs both pairs
and the torn air (`burst_of_wings`), or it is a rude noise. `judge` calls a cry the user hated a "monster growl" and a roar they
like "a riser", so for voices use it only to rule things out.

`modes(...)` is a struck body given as its own partials (the anvil's `IRON` and `ANVIL` tables, measured off
recordings) where a material preset rings too long or too sweetly: a `bell` or `metal` preset under a hammer is a
chime, hot iron is a clank that dies in a tenth of a second. `creak(...)` is stick-slip, an uneven train of low
noise puffs (leather under strain, a board taking weight); it has no resonator behind it on purpose, a ringing body
made it a drum. `feet(...)` and `settle()` build a landing: two feet a few hundredths apart and the clothes and the
weight catching up after them, which is what keeps a landing from being one dry hit.

Broken glass (`break_glass`, `hit_glass`) is short noise through `scattered(...)`, a resonator whose 8 to 33 partials are in no
ratio to each other, so a piece starts on all of them at once: a dry clack. `shard_times(...)` lands the pieces, a few at a
time and bouncing, with silence between them. What it must not be made of, each tried in an earlier version:

- `modal` `glass` bodies or any partial that rings past 50 ms: a chime. So are the pieces on their own, however short: the
  crack needs its dry 20 ms knock around 650 Hz.
- `ping` particles, one decaying sine each: droplets, and the whole break sounds wet. A thud or a crackling sheet of noise
  under the crack adds to it (the shape of a splash).
- `modal` partials struck by themselves: they all start in phase, one lone tick, and many of them are gravel.
- a saturated crack: it reaches the loudness, but as a block of noise (a snapped stick). The pieces have to carry it.

Judge a new take against both sets of rivals, the wet ones (`"dripping water"`, `"something wet squelching"`) and the
ringing ones (`"a crystal chime"`, `"wine glasses clinking"`): curing one brought the other back. Measured on the recordings,
dry glass has a crest factor of 15 dB and more, a spectral flatness near 0.2 between 1 and 14 kHz (single sines have half of
that), about a tenth of its energy or less below 1 kHz, and has lost 15 dB 70 ms after the crack. `place_glass` is still a
`modal` glass body, on purpose: a pane set down may ring.

Solid wet wood (`tree_*`) does not ring. The first felled tree was `break_wood` and `sticks(...)` under a resonator, 17 to 24 dB peaks at
470-610 Hz that were gone in 100 ms: cardboard tubes. `crack(...)` and `tearing(...)` are only broad noise (no resonator, no `q` over 0.8) with weight at
34-105 Hz and 85-270 Hz, `uneven(...)` keeps any two moments from being alike, and the tail lasts seconds. Keep every peak within about 8 dB of its surroundings.

`friction` (sfxer's stick-slip source) is anything rubbed or ground: slips of one surface catching on another and
letting go, in clusters, with no hiss between them. The quern's grind is that through `stone_body(...)`, the stones'
own resonances as a `resonator` with explicit `modes`, and its only noise is the rumble under 250 Hz. A scrape made of
band-passed noise with a wobbling level is what cloth measures like (a flat band up to 10 kHz, a few onsets a second;
real stone on stone has twenty and more and next to nothing above 2 kHz), and it is what the first grind was.

## Timed clips

`quern_grind` is exactly as long as the game waits before it plays the next one on a driven quern
(`QuernManager.GrindSeconds`, 2 s, set by the patch's `duration`), so the grinds run on from one into the next. Change
the two together. Its judder is a whole number of beats a clip (6 Hz, twelve rasps), so chained grinds stay in step.

`wheel_turn` and `loom_turn` are one turn at speed 1 long (`QuernManager.FullRotationSeconds`, 4/3 s; `TURN_MS` in
`make_patches.py`) and follow each other the same way. A loom's batten is dry sticks a few milliseconds apart: one large
wooden body with weight under it is what `judge` calls a drum.

## References

The glass break, the splash and plop, the eating crunch, the duck, the panel's bag rustle, the fire starter's
scrape and fizzle, the player's grunt, the body hits, the waystone whoosh and the button click were shaped against
measurements of CC0 recordings (their spectrum and envelope, through sfxer's `analyze`, and what its `judge` hears
in them). So were the station sounds: the anvil hit and the finishing blow with its quench, the multiblock locking
into place, the three insert groups, the bellows' return, the water run-off of a body leaving the water, the
jellyfish's bounce, the four landings, the leather finish, the salt and the quern's grind and product; each group's
comment in `make_patches.py` names the freesound ids it was measured against and the numbers it took from them.
`judge` is a poor witness for short dry impacts and for synthesized water (it calls the recordings of a landing
"footstep" and both this splash and its run-off "magic spell"), so those were matched on spectrum, envelope and
tonality, with `judge` only as a check against the tones to avoid ("drum hit", "bell chime", "video game beep"). It also hears a "wet splat" in recorded wood and bone.

No outside recording is used as patch material, but `recorded(...)` in `make_patches.py` takes the game's own recorded clips
(`CREDITS.md`) through a `sample` source at another pitch and length. A synthesized throat read as a laser in every version,
so the voices of the moss boar, buffalo, moose, yeti, frost stalker and mummy are the dire boar's, and those of the vulture and the
galeraptor the crow's; the scarab, the mummy's bones, the yeti's slam, the sky jellyfish's end and some trap and fire knocks use the
bone, wood, rock, sand, snow, swoosh and squish clips. Replacing one of those source clips changes these groups at their next render. The music has its own
instruments (see "Writing music").
