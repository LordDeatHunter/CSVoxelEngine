---
name: visual-verify
description: Drive and screenshot the CSVoxelEngine game with VOXEL_SCRIPT scenarios to verify a visible change (rendering, worldgen, entities, trees, water, lighting). Covers env vars, run recipe, pitfalls and which scenario to use.
---

# Visual verification

**Animations, held items and models: start in DevStudio, not a scenario** - see the `dev-studio`
skill (modes, timeline, env vars, how to tune a pose from the sliders). Use a `VOXEL_SCRIPT` scenario
(below) only to see them in the real world, with the camera, terrain and lighting around them. When you add
or change an animation, give it a debugger mode.

Full scenario-op reference, every `VOXEL_*` variable and the profiler overlay: `docs/agents/dev-tools.md` (grep it, do not read it whole).

Build/test cannot prove a rendering or feel change. Use a scripted scenario, not ad-hoc input injection.

## Run recipe (PowerShell, Release)
```
dotnet build VoxelEngine.sln -c Release
$env:VOXEL_SCRIPT = "<abs path to scenario.json>"   # e.g. OpenGLTest/visual-examples/water.json
$env:VOXEL_TIME = "147"                              # optional, see table
Start-Process OpenGLTest/bin/Release/net10.0/VoxelEngine.exe -WorkingDirectory OpenGLTest `
  -RedirectStandardOutput <scratchpad>/run.log
```
- The working directory MUST contain `assets/` (`OpenGLTest/` or the output dir). Shaders load from `OpenGLTest/assets/shaders` source, not bin.
- A scenario saves numbered PNGs to `visual/<name>/` (gitignored; `"output"` overrides the folder; an absolute scratchpad path works). The window may not close itself when done: sleep, then `Stop-Process VoxelEngine`.
- Do not run `dotnet build` while an instance is running (locked exe).
- Read the PNGs with the Read tool and say what you actually saw. Never claim a visual result you did not look at.
- Copy screenshot folders into the scratchpad instead of deleting them in-repo (the PowerShell layer blocks recursive deletes on repo paths).

## Env vars
`VOXEL_SCRIPT` (scenario), `VOXEL_SEED=<n>` (the scripted world's seed, default 1337), `VOXEL_SPAWN=x,y,z`, `VOXEL_LOOK=yaw,pitch` (yaw 0 = +X, default -90 = -Z), `VOXEL_TIME=<s>` (added to the lighting clock), `VOXEL_DEBUG=1` (FPS + profiler lines in the log). SCRIPT/SPAWN/LOOK skip the menu and play a storeless world; TIME alone still boots to the menu.

The day is `SkyConfig.DayLengthSeconds` = 2400 s and the sun is up for `SkyConfig.DaylightShare` of it, centered on noon (`DayCycle`), so on the lighting clock noon is ~294, sunset ~1014, midnight ~1494 and sunrise ~1974. The lighting clock is the window time **plus** `VOXEL_TIME`, so a shot taken 50 s into a scenario is lit at `VOXEL_TIME + 50`; for short captures pick a time well inside the phase you want.

| VOXEL_TIME | look |
|---|---|
| 147 | high morning sun, day (default for most scenarios; noon itself is ~294) |
| 294 | noon |
| 360 | afternoon, still high (water.json) |
| 1014 | sunset (the glow, dusk fog) |
| 1494 | night (midnight; stars, moonlight) |

Older scenario headers and docs quote times for the former 1200 s day (700 "night", 440 "dusk"): at 2400 s those are afternoon and early afternoon, so a night or dusk run needs 1494 or ~1014 instead.

## Scenario ops
`teleport`, `look`, `wait`, `walk`, `mine`, `place`, `fly`, `creative`, `give`, `spawn`, `grow`, `screenshot` (`hideHud` optional). Parsing is covered by `VisualScenarioTests`. Existing scenarios live in `OpenGLTest/visual-examples/` (basic, water, flow-water, ponds, lava, trees, goblins, grass-tint, ores, sky, clouds, cloud-shadows, linear-lighting, colored-lights, night-lights, lod-horizon, cold, biomes, particles, ...). **Extend or copy a matching one before writing a new one.**

## Which world (the user's rule)
A block, machine, item, entity or animation that needs nothing from worldgen is filmed in a **flat test world**, never on natural
terrain, where tall grass, flowers and trees cover it, swallow the clicks and the ground moves with the next worldgen change:
`"testWorld": { "floor": { "top": 13 } }` beside `"steps"` (grass at y 13, blocks stand at 14; no natural mobs, loads in seconds;
more fields, shapes and structures: "Test worlds and the perf lab" in `docs/agents/dev-tools.md`). Use the real world only for what it
makes: biomes, terrain, structures, caves, the sky.

## Pitfalls (all hit before)
- Early waits: at `wait 5` the spawn is still embedded in unloaded terrain, so every `place` misses and shots are black. Wait ~12 s, `teleport` to a known open spot (`[0.5, 5.0, 0.5]`), wait ~2 s, then act.
- Gravity keeps acting after `teleport` (34 b/s^2). After an airborne teleport keep waits ~0.3 s, or `fly` first (`"op":"fly"`) to hover; hovering also makes the camera immune to mobs. A walking player dropped from a mid-air teleport dies of the fall in survival: add `{"op":"creative"}` (creative without flight: it still falls and lands, but takes no damage) first, and `{"op":"creative","on":false}` before a `mine` that should take real hits.
- `give {block, count}` selects the hotbar slot so `place` works without scrolling.
- A `screenshot` right after a `look` or `teleport` underground can show a chunk-shaped hole onto the sky and the far LOD: the
  Hi-Z occlusion cull still holds the previous view's depth for a frame. Put a `wait` of ~0.5 s between the turn and the shot
  before reading such a hole as missing terrain (it cost three reruns on the outposts and the jungle grove).
- Underground with no placed light, `give` a `torch`: a held torch lights the cave, and `place` often cannot reach a floor.
- `spawn` entity names and `grow` species are checked only when the step runs.
- Water spots (seed 1337): bay at `[228.5, 10.5, -138.5]` yaw 0 pitch -22; submerged at `[250.5, -3.5, -150.5]`.
- **Comparing drafts of a texture:** copy `OpenGLTest/assets` into a scratch folder per draft, swap the PNGs there and start
  the built exe with that folder as the working directory (absolute `output` paths). Nothing in the repo changes, and two or
  three runs can go side by side when only pictures matter (never for FPS). Copy nothing over a build output you do not restore.
- The window takes the mouse, so a nudge turns the camera: repeat the `teleport` (with yaw and pitch) right before each shot.
- Shots are numbered by step, so an edited scenario leaves the old shots beside the new ones. Empty the output folder or
  pick the newest file, or you will judge last round's picture.
- A term that should show (a glow, a tint) is proven by filming it on and off side by side, not by one nice shot.
- FPS: measure only after `chunks N/M` stops changing; see the `perf-capture` skill.
- Temporary debug output: tag it `// TEMP-DIAG` and verify `grep -rn TEMP-DIAG OpenGLTest/src` is empty before finishing; back up and restore any shader you patch (`git diff` must end clean).

## Reporting
State which scenario and VOXEL_TIME ran, which PNGs you read, and what they showed (including anything wrong).
