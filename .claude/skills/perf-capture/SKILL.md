---
name: perf-capture
description: How to measure CSVoxelEngine framerate and frame-time honestly - Release only, the X profiler overlay, interleaved before/after runs in a git worktree, temporary diagnostic counters. Use for any performance work or claim.
---

# Performance capture

Tracking lives in `plans/PERF.md` (ranked items with their measurements) and `plans/TODO.md`. Read the next open item before starting.

## Ground rules
- **Release only.** Debug is several times slower in the voxel loops and says nothing. `Directory.Build.props` defaults project builds to Release, but a solution build needs `-c Release`. The startup line `Build: Release | ...` confirms it.
- The knobs are in the per-domain config classes under `OpenGLTest/src/Config/` (budgets and thread counts in `StreamingConfig`, worldgen cache capacities and generation counts in `WorldGenerationConfig`). **Do not move a re-pricing lever (cache capacities, generation counts, budgets) blind**; only against a real capture.
- Wrap new work in `FrameProfiler.Begin/End` (main thread only) rather than a private stopwatch.
- Run-to-run swing at rest is ~0.4 ms and every CPU section moves together, so **compare interleaved pairs, never single runs**.

## Start here
`python tools/perf-bench.py run` (about a minute) is the measuring tool: fps, 1% low, percentiles, CPU and GPU rows, whether the CPU or the GPU held the frame, and what the slowest frames did, for a settled, a streaming and a cave phase. See "Benchmarking" in `docs/agents/dev-tools.md`.
- **Prefer arms to builds.** The same build can read 208 and 302 fps in two runs, so branch the prototype on `FrameArms.Current` (`// TEMP-DIAG`) and run `--arms 2`; it resolves about 0.1 ms. Two builds need `--exe before=<root> --exe after=<root> --rounds 4` or more.
- **Price before building.** An arm that skips the work entirely gives the ceiling in one run. Stop if the ceiling is small.
- **Check that the arm did what you think**: a pass it cannot touch must not move, `visible` must match when the picture should, and the log must show the option applied (`renderscale` takes a level, not a percentage).
- **Say which regime an entry pays in.** A CPU win gives no fps while the GPU holds the frame, and the other way round.

## What to read
`X` (or `VOXEL_DEBUG=1`, which also works in scripted runs, where pressing X never does) prints the profiler snapshot once a second: frame ms, FPS, CPU sum vs GPU `TIME_ELAPSED`, GC collections/s, loaded/visible chunks, one row per section (`chunk*`, `lod`, `entities`, `fluidTick`, `lighting`, `shadowNear`, `shadowFar`, `reflect`, `worldPass`, `aoPass`, `waterPass`, `postPass`, `uiPass`, ...) as avg/worst ms. Notes: `other` is unclaimed wall time; `shadowNear` + `shadowFar` is the whole shadow pass, and either one's GPU suffix can be dropped on a line independently (`shadowFar` more often), so sum them only over lines where both report; GPU passes that do not run every frame (`selectPass`) can read `--`; the overlay's own glyphs land in `uiPass`.
Worker-thread costs (meshing, worldgen) never show in the per-frame profiler.

## Isolating a feature
`pwsh tools/perf-lab.ps1 [-Scenario void,flat,water]` runs the perf-lab scenarios (`OpenGLTest/visual-examples/perf-lab/`): each plays in a `testWorld` (void, flat floor, pool, grove, mob crowd, big shapes; see "Test worlds and the perf lab" in `docs/agents/dev-tools.md`) and prints one row per `mark`ed phase. Start there to find *which* feature costs, then add a scenario for a new suspect (a shape list, a `grow`/`spawn` grid) instead of guessing from the full world. `worldgen.json` is the reference row: when it is far heavier than the isolated rows added up, the cost is in what worldgen adds (terrain detail, LOD, sea reflections), not in any one lab feature.
A large `lighting` row is the GPU fence wait in `light.fence`, i.e. a GPU-bound frame; read the GPU column instead.

## Before/after recipe
1. `git worktree add --detach <scratchpad>/before HEAD`, build it Release.
2. Build your change Release.
3. Run **both** exes the same way, interleaved, so they share GPU clock state:
   `Start-Process <root>/OpenGLTest/bin/Release/net10.0/VoxelEngine.exe -WorkingDirectory <root>/OpenGLTest` with `VOXEL_SPAWN=0,30,0 VOXEL_TIME=60 VOXEL_LOOK=...` (spawn high so the player lands on loaded terrain), stdout redirected to a file.
4. Wait until `chunks N/M` stops changing (~20 s), then read the last 3 `perf` lines. For a fly capture, use a scenario with `fly` (`perf-fly.json`, `tree-perf.json`, `lod-horizon.json` exist) rather than injected keys.
5. Report both numbers per pair plus GPU/CPU ms, GC/s and frame ms. Record the numbers on the item in `plans/PERF.md`.
6. `git worktree remove --force <scratchpad>/before` afterwards.

## Allocation / worker-side numbers
A headless stage probe (`WorldgenCostProbe`, `MeshBuildCostProbe`) calls a new stage only a few dozen times a process, so it mostly times tier-0 JIT code: rerun it with `DOTNET_TieredCompilation=0` (the optimized code a long-running game settles on) before judging a ceiling, and report which set a number comes from (the cave biomes read +54 % on the default probe and +27 % optimized). Machine speed drifts between sessions, so only interleaved runs compare.
Add temporary counters tagged `// TEMP-DIAG` (build ticks, `GC.GetAllocatedBytesForCurrentThread` around a build, pool misses) to the debug line, read them from the log, then strip them: `grep -rn TEMP-DIAG OpenGLTest/src` must be empty and the solution rebuilt before finishing.

## Report
State the hardware context (GPU), build config, scene (spawn/look/time), pair counts and spread. Say plainly when a change is within noise or regressed (as the reverted early-Z split did).
