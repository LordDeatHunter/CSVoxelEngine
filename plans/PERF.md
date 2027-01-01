# Performance

> Guide: plans/README.md

## Status

Tests cited by name here may be gone: the 2026-12-27 test cleanup kept only what a bug would really hurt
(`git log -S <name> -- OpenGLTest.Tests` finds a removed one).

Frame time (F#), worldgen, meshing and streaming (G#). Ids F4, F5 and F13 (and the early C#/R# ids code
comments still cite) exist only in git history or under Ruled out. Every number names its machine and
date; a win not yet measured is labeled *estimated*. Landed items are summarized under Reference;
`git log -p -- plans/PERF.md` has the full write-ups (history was trimmed on 2026-10-28, 2026-10-31
and 2026-11-05). Last updated 2026-12-31 (the whole-game pass on the laptop); on 2026-12-22 the FPS audit's entries (F57-F93, G21-G25) and every older open one were worked through on the
desktop: landed, ruled out with numbers, or left below because they need another machine or a new renderer.

## In progress

Nothing.

## Open

**Where the frame stands (2026-12-22, desktop RTX 3070 and i5-12600KF, 1920x1080, High, `perf-bench`, 2 plays).** An entry only gives
fps in the part that limits the frame:

| | fps | 1% low | main thread | GPU | GPU held the frame | GPU at 1440p | at 4K |
|---|---|---|---|---|---|---|---|
| Standing outdoors | 380 | 226 | 0.9 ms | 2.55 ms | 100% | 3.54 ms | 5.92 ms |
| Flying | 265 | 104 | 2.2 ms | 3.40 ms | 80% | 4.19 ms | 6.31 ms |
| Caves | 674 | 257 | 1.0 ms | 1.34 ms | 78% | 1.88 ms | 3.15 ms |

So the GPU is what is left, and most of it is `worldPass` (1.1 ms), then `shadowNear` (0.4). Trees are 29% of a settled generated view
(F25); the Balanced leaves of F76 take 0.2 ms of that, Fast 0.55, and what is left beyond them is a new renderer.

### A. Frame time (FPS)

#### GPU

- [ ] **`F24` The generated world on a low-end GPU** - P1, M. A loaded world is GPU-bound on a Quadro T1000 Max-Q: 34-35 fps
  standing, GPU 28.6 ms at High (2026-12-31, "Landed results"). The mirror is gated (F26), the far land is real blocks (F27)
  and a 4 GB card is recommended Medium.
  - **Next**: split that 28.6 ms by pass with `tools/perf-lab.ps1` (`perf-lab/worldgen.json`), at High and at Medium, before
    picking a target.
    **Verify**: interleaved pairs, GPU column. **Invariant**: no visual change at the default quality on a desktop GPU.

#### Large or last

- [ ] **`F18` 16-byte face records instead of vertices** - P3, XL. A merged cube face fits one 16-byte record that the vertex shader reads
  from a buffer (128 B a quad today); models, fins and tree wood keep vertices.
  - **Files**: `Data/Vertex.cs`, `ChunkGeometryPool.cs`, every chunk shader (`shader-sync`), the mesh builders.
  - **Measured ceiling** (2026-12-22, RTX 3070, in-process arms that wrote only a share of each mesh's bytes, 27 pairs, flying): 15% of the bytes
    takes `chunkApply` from 0.50 to 0.13 ms (-0.37 +-0.10) and the frame -0.34 +-0.38; nothing settled, where a vertex padded to 48 B cost
    +0.03 +-0.03 ms of GPU. 75% of the bytes, i.e. a plain 24-byte vertex, saves 0.08 +-0.11 ms: not worth its format change.
  - **Why keep it**: memory. The opaque pool is 2-2.5 GB, which matters on a 4 GB card.
  - **Verify**: `perf-bench` arms, every visual scenario. **Invariant**: cube faces stay exact; models may round by a fraction of a texel.
- [ ] **`F86` Visibility buffer** - P3, XL. Draw face ids first, then shade each pixel once.
  - **Measured ceiling** (2026-12-22, RTX 3070, 1080p, in-process arms with the chunk fragment shader cut to its alpha test): `worldPass` -0.41
    +-0.01 ms settled, -0.35 +-0.13 flying, -0.08 +-0.01 in caves, before paying for the pass that shades the ids. The settled view shades 5.5 fragments a
    pixel (3.5 flying, 1.1 in caves), so that pass costs at least a fifth of the 0.41: *estimated* net -0.2 ms (8%) settled, more at 4K.
#### Hitches

- [ ] **`F97` The first block broken after launch** - P3, S. 8-14 ms in `breaking` on a release publish, 2-3 ms for every later one: first
  use of code and assets. The first frame that aims at a block is the same kind: 17-22 ms, `selectPass` 9-10 and `uiPass`
  6-7 of it (2026-12-27, every run). The crumble pieces are warmed as a world opens (`BlockCrumbles.WarmUp`), the first felled tree
  at startup (`FellWarmUp`, "Landed results"), which also compiles `LeftClickAction`, `BlockEditor` and the crumble code. **Left:**
  re-measure the first break, and warm the first aimed-at block (`selectPass`, `uiPass`). **Hook:** `FellWarmUp.LiveOnly`.

### B. Worldgen, meshing and streaming

No open items. The last pass (2026-12-31, "Landed results") halved the ring fill; re-rank with `WorldgenCostProbe` before adding one.

## Reference

### How to measure

**A local build hitches where a release does not** (F93, 2026-12-22, RTX 3070, 2 pairs of `perf-bench` plays): `dotnet build` output starts
every method unoptimized, and the runtime swaps a busy loop method for optimized code *on the thread running it* (on-stack replacement), 1 to 10 ms
a method on the main thread. While flying that was 37-40 ms in 10-14 frames; the ReadyToRun publish that `release.yml` makes had 3-5 ms in 2-3
frames, worst 2 ms, and a third of the JIT time at load. So a rare 3-8 ms spike in a local run, in a different section each time (`fluidWake`,
`entities`), is likely this: check `System.Runtime.JitInfo.GetCompilationTime(currentThread: true)` around it before looking for a cause, and
judge worst frames on a publish (`dotnet publish OpenGLTest/VoxelEngine.csproj -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true
-o <dir>`, scenario given as an absolute path). `DOTNET_TC_QuickJitForLoops=0` and `DOTNET_TieredPGO=0` do not remove them.

**Use `python tools/perf-bench.py run`** (about a minute; see "Benchmarking" in `docs/agents/dev-tools.md`): fps, 1% low, percentiles, CPU
and GPU rows and what the slowest frames did, for a settled, a streaming and a cave phase. Compare with `--arms` (inside one process)
whenever the change can be switched at runtime; two builds need `--exe` pairs and at least 4 rounds. The older recipe:

Follow `.claude/skills/perf-capture/SKILL.md`: Release only, interleaved before/after pairs in a git
worktree, `// TEMP-DIAG` counters stripped before commit. The fly, run from `OpenGLTest/`:

```powershell
$env:VOXEL_DEBUG='1'; $env:VOXEL_TIME='60'; $env:VOXEL_SCRIPT='visual-examples/perf-fly.json'; dotnet run --project VoxelEngine.csproj -c Release --no-build
```

Scenarios: `perf-fly` (10 s settle at spawn, sprint legs over land, the bay near (228,-138), a far
teleport to (-120,100)), `tree-perf`, `lod-horizon`. Headless probes, one per invocation (two in one
filter run in parallel collections and inflate the mesh probe by ~25%), from the repo root:

```powershell
dotnet test OpenGLTest.Tests/VoxelEngine.Tests.csproj -c Release --filter "FullyQualifiedName~<Probe>" --logger "console;verbosity=detailed"
```

The probes assert no timing, print through `ITestOutputHelper` and carry `[Trait("Category", "Probe")]`, so a
`--filter "Category!=Probe"` run skips them:

- `MeshBuildCostProbe` (Chunks/Meshing): warm single-thread `GenerateMeshData` over a cube-and-lamp soup, seed 26.
- `LodBuildCostProbe` (Lod): regions per level; the first builds are biased by the cold column prefetch.
- `ColumnCacheReplayProbe`, `ChunkRekeyReplayProbe`, `PlayerPlacedUnloadReplayProbe` (Chunks).
- `GeometryLayoutReplayProbe` (Rendering/Geometry).
- `WorldgenCostProbe` (WorldGen): `TerrainGenerator.Compute` per column category (all, land, ocean, lake/river,
  highland, massif, great lake), cold and warm; per-stage `ChunkTerrainFill.GenerateBlockData` through
  `WorldgenStageTimer` on surface, above-surface, sky, deep-stone, cave-heavy and sea-floor chunks, cold and warm.
  See the G1 entry under Landed results; cold and warm bracket the in-game rate.

Traps:

- The `lighting` CPU row is the `ChunkDrawBatch` fence wait (`RenderManager.BeginFrame` ->
  `ChunkDrawBatch.BeginFrame`), so a fat row means GPU-bound. Old sub-timers: `SetLighting` 0.03 ms,
  clear + sky 0.03 ms, the wait 0.5-20 ms.
- The `gpu` header is partial on gated frames (`GpuTimingGate`), and once GPU-bound most late lines
  carry no per-pass suffix. Average only lines with non-zero `shadowNear`/`shadowFar`/`worldPass` GPU
  suffixes, and remember those lean toward early, lighter frames. The two shadow rows drop their GPU
  sample independently (`shadowFar` more often, ~40 of 58 lines against every line for `shadowNear`), so
  sum them only over lines where both report.
- The T1000 throttles its SM clock from 1530 to ~1080 MHz at ~74 C, so late lines run ~30% slower.
  Log `nvidia-smi` clocks, cool down between runs, compare interleaved pairs only.
- Worker costs never appear as rows: worldgen shows only in the `wgen` token (`WorldgenStats`), which is
  one whole-chunk figure; `WorldgenCostProbe` splits it by stage headlessly. The mesh build shows only in
  `MeshBuildCostProbe`.
- `uiPass` includes the X overlay's own glyphs (0.06 -> 0.20 ms CPU, up to 0.3 GPU on the desktop). `perf-bench` runs without it.
- GPU times are wall time on the GPU, idle gaps included. Until 2026-12-21 the fence wait sat inside the `lighting` range, so that row
  read 1-2 ms too long in CPU-bound scenes (8-18 while a world loads) and fed Auto Render Scale. Older `gpu` sums there are too high.
- "Settled" is not idle: the far scanner generates 3,000-4,000 chunks a second for minutes after the ring is loaded (G22).
- An arm can leak into the next one when switching rebuilds something (render scale rebuilds its targets, and the arm after it read
  changes in passes it cannot touch). Confirm a surprising arm alone. `renderscale` takes a level, 1 for 50% up to 6 for 100%.
- The cave phase drifts while it runs: trust its section rows, not a change of the whole frame.

### Measured baselines

#### 2027-01-01 Alpine region column cost (headless, branch alpine-ranges, a busy shared desktop, rough)

Warm `TerrainGenerator.Compute` over 16x16 chunk columns (best of 3 passes), seed 1337 Dynamic, one build with the regions and
meadows on and off (`VOXEL_WORLDGEN_OFF=Alpine,AlpineMeadow`), five interleaved pairs, best run of each, off -> on: inside a region
at (-2694, -2100) 1.15 -> 1.17 ms a chunk column, near the spawn at (400, 400) 0.82 -> 0.80, on a great range with a meadow at
(-67, -1051) 1.11 -> 1.15. Single runs spread by up to 80 %, so this only says that the difference is too small to see there. The
verdict is the real work, once per 5000-block cell on a worldgen thread. Cold, every cache empty: under 0.2 s in the 51 of 64 cells
without a region, 0.25-0.7 s of CPU time in eight of those with one, 1-4 s on the clock while other sessions hold the cores. The
climate, the spacing and the land are asked first and cost under 0.1 s; the rest is the bodies of the mid trailed ranges round each
compared spot (`MountainsAcrossRim`). Asking a range's body before its trail, and ending the count at the best spot so far, saved
nothing measurable (2.9 against 3.0 s for the eight). Cheaper needs another rule, such as leaving the mid ranges out of the count,
which re-lays the regions.

#### 2026-12-30 Wheat fields (branch wheat-fields, a busy shared desktop, rough)

A field adds nothing to a column's `Compute`; it is a stamp. Headless, seeds 1337 and 424242, a throwaway timing test:
`WheatFields.Stamp` costs 0.12-0.4 ms a chunk column inside a field, a chunk without one a cached cell lookup, and a cell's
verdict about 5 ms cold, once per 384-block cell. Standing in the field at (275, 9, -3052), 1080p, one run each with the
fields on and off (`VOXEL_WORLDGEN_OFF=wheatfields`), the world still streaming in: GPU frame about 15.4 ms against 14.2 ms.
The difference is small because the same ground grows nearly as much meadow grass without a field.

#### 2026-12-28 The jungle's river country (branch jungle-surface, a busy shared desktop, rough)

Seed 1337, Dynamic, Release, headless, process CPU time, one build with the feature on and off (`VOXEL_WORLDGEN_OFF=RiverCountry`), two
interleaved pairs, the second (warm code, cold caches) round of each, 9 x 9 chunk columns from (480, -8780), all river country.

- **Column data**: 6.6 and 8.3 ms a chunk column off -> 10.6 and 9.7 on: the country's weight grid and the river's bends are built there.
- **Chunk fill** (3 chunks up from y 0, trees included): 104 and 104 ms off -> 100 and 100 on; the fewer trees pay for the plants. Frame time was
  not measured.

#### 2026-12-27 The far land (branch far-render, RTX 3070, i5-12600KF, 1920x1080 High, Release, seed 1337)

- **What the new sky cost** (the batch owner's run, OpenGL, quiet machine, 3 interleaved pairs, 52030631a -> 17f5dc8ee), fps: landmass 573 -> 427,
  mesa 599 -> 500, between islands 661 -> 478, high up 753 -> 557, flying through the sky 631 -> 402, ground 277 -> 254 (noise). GPU bound
  everywhere; flying, `lodPass` +0.26 ms, `worldPass` +0.25, `shadowFar` +0.15, `shadowNear` +0.08.
- **The even ladder** (cells of 2, 4 and 8 blocks to 512, 1024 and 2048 blocks, against F27's 320, 768 and 2048), every ring filled:
  OpenGL, 3 interleaved rounds, F27's edges at 2048 -> the ladder at 2048 -> the ladder at 4096. The ladder costs 7% on the ground and 14% in the sky.

  | | frame ms | fps | 1% low | `lodPass` | `shadowFar` |
  |---|---|---|---|---|---|
  | Ground | 3.21 / 3.44 / 4.67 | 312 / 291 / 215 | 182 / 170 / 89 | 0.36 / 0.55 / 0.72 | 0.12 / 0.16 / 0.22 |
  | High up | 2.76 / 3.13 / 3.77 | 362 / 319 / 265 | 214 / 195 / 171 | 0.99 / 1.35 / 1.70 | 0.05 / 0.06 / 0.07 |
  | Flying | 3.39 / 3.88 / 4.61 | 295 / 258 / 217 | 100 / 100 / 71 | 1.03 / 1.36 / 1.68 | 0.19 / 0.26 / 0.26 |

  Peak memory 5.7 / 6.1 / 6.2 GB; the LOD pool's vertices grow to 448 / 672 / 832 MB, which a 4 GB card will feel. The third column still has the
  needless mirror (Landed results, the sight query). One later play at 4096 without it: high up 319 fps, flying 222; Vulkan 309 on the ground, 382, 262.
- **Distance steps**, on F27's edges (OpenGL, 2 rounds, rings filled; the ladder adds the cost above to each), fps at 2048 / 4096 / 6144 / 8192:
  landmass 322/287/267/208, high 437/357/297/227, ground 211/191/164/150, flying 318/270/226/187. 1% low: 196/147/104/38, 278/244/217/163,
  155/136/126/115, 125/103/96/80. Peak memory 6.0/6.24/6.55/6.79 GB. Vulkan fps: 375/332/293/257, 523/422/347/290, 255/224/202/171, 363/311/268/221.
- **Filling the outermost ring** (headless, four lowest-priority threads): 3 minutes to 4096 blocks, 7 to 6144, 12-13.5 to 8192, some 210 MB allocated a
  tile, so a 30-53 ms collection every 7-10 s meanwhile (F96).
- **A new world, seconds until 95% of a band shows its own size** (4096 blocks, one run each, before -> after the far threads record the near rings first):
  2-block cells 34 -> 21, 4-block cells 135 -> 45, a chunk a block 141 -> 182. The 8-block band was not done within the 200 s watched: chunk-sized blocks,
  one step too coarse, stand in for it from 1 to 2.5 minutes on. No cell was ever two steps too coarse. Flying at 80 blocks a second outruns the
  generator after some 1,300 blocks and the rings go empty; the 2-block band is whole 5 s after stopping.
- **Trap**: a bench of a new world measures how much has filled, not what the land costs (the same build read 414 and 287 fps at 4096). Fill the
  rings first.

#### 2026-12-27 Bigger and deeper sky islands (branch island-shapes, a busy shared desktop, rough)

Default seed, Dynamic, Release, headless, one run each of before and after, the best of four rounds an island.

- **Body build**, every island in 900 x 900 blocks round the origin: 616 bodies, mean 1.73 ms, 1067 ms in all -> 583, 2.28 ms, 1327 ms. By
  reach, 0-24: 0.28 -> 0.45 ms, 24-48: 1.86 -> 2.29, 48-72: 6.4 -> 6.2, 72-96: 14.2 -> 9.9, and the new giants 16.0 (96-120) and 24.1
  (120-138, worst 29.9). A lobe's column terms are now worked out once a column (`SkyLobeColumn`), which pays for the deeper hulls.
- **Land**: 0.63 -> 0.81 of the plane in summed area, 1.24% -> 2.36% of the sky's volume solid. Frame time was not measured.

#### 2026-12-27 The strange sky islands (branch sky-wonders, a busy shared desktop, rough)

Seed 1337, Dynamic, Release, headless, against the parent commit, two interleaved pairs.

- **Worldgen**, 40 x 40 chunk columns round the origin over 20 rows of the sky (32,000 chunks on one thread): the best of five rounds 104/102 ->
  114/113 us a chunk, the first round (cold code and caches) 265/255 -> 265/251.
- **Per island**: the body build as before (about 2 ms in the mean; a hollow one 4.2, a spilling one 3.0, a grove 3.2). What it carries is
  built once, on first use, and cached: a hollow's garden 0.4 ms, a grove 16 ms, a fall 0.2 ms.

#### 2026-12-27 The sky's ground (branch sky-ground, a busy shared desktop, rough)

Seed 1337, Dynamic, Release, against the organic islands below.

- **Worldgen**, the same sky volume at chunks (-60, -70), (3, 3), (40, -28) and the frost and stones at (28, 190), mean per chunk: first
  fill 0.107/0.040/0.025/0.048 -> 0.150/0.046/0.035/0.096 ms, again 0.031/0.010/0.010/0.015 -> 0.040/0.011/0.012/0.024 ms (a pair run back to
  back; an earlier one agreed). The balancing stones cost the most: their gravel asks the ground three blocks away.
- **Frame** (RTX 3070, `VOXEL_TIME=147`, two interleaved pairs) over the thickest wood, (-1660, 540, 1700) yaw 45 pitch -30: GPU 3.4 -> 5.4 and
  3.4 -> 5.7 ms. It is foliage: the same view held hardly a tree before. A cell bears at most `SkyGroundConfig.TreeTries` trees.

#### 2026-12-27 Organic sky islands (branch sky-shape, a busy shared desktop, rough)

Default seed, Dynamic, Release, before (the disc islands) and after builds interleaved twice.

- **Worldgen**, the whole sky volume over 12 x 12 chunk columns at chunks (-60, -70), (3, 3) and (40, -28), mean per chunk (the after
  column is the better of two runs, one was loaded): first fill 0.065/0.048/0.038 -> 0.029/0.024/0.022 ms, again 0.044/0.041/0.039 ->
  0.013/0.013/0.011 ms, with about four times the solid cells. An island's body is built once (mean 1.6 ms, great ones 7.8) and read by
  every chunk, where a disc's columns were worked out in each. `WorldgenCostProbe.DynamicSkyVolumeCost` measures the same.
- **Frame** (RTX 3070, Ultra, `VOXEL_TIME=147`, median of eight seconds): over the landmass at (-600, 520, 770) 2.31 -> 2.67 ms (433 -> 375
  fps, one pair), between islands at (-200, 700, 200) 1.09 -> 1.80 ms (915 -> 555 fps, two equal pairs). All of it is GPU time and follows the
  land in view (54 -> 192 chunks drawn between the islands, where the old view was nearly empty sky): `lodPass` +0.24 ms, `shadowNear`
  +0.22, `worldPass` +0.15. Thinning the islands over y 640 (`SkyIslandBodyConfig.ThinFromY`) had taken it from 2.12 to 1.80 ms.

#### 2026-12-25 OpenGL against Vulkan (dev desktop, branch vulkan-backend)

RTX 3070 (driver 621.47), i5-12600KF, 1920x1080, High, VSync off, `VOXEL_TIME=147`, Release on .NET 10, `tools/perf-bench.py`, 4 interleaved
pairs, warm shader caches. Mean of the rounds, with the 99% interval of the frame-time difference:

| phase | OpenGL fps | Vulkan fps | frame ms | 1% low fps | main thread ms | GPU ms |
|---|---|---|---|---|---|---|
| settled at spawn | 384 | 422 | 2.60 -> 2.37 (-0.23 +-0.05) | 250 -> 281 | 0.99 -> 1.22 | 2.52 -> 2.27 |
| sprint flight, streaming | 304 | 342 | 3.29 -> 2.92 (-0.36 +-0.05) | 134 -> 141 | 1.99 -> 2.03 | 3.02 -> 2.70 |
| cave biomes | 733 | 825 | 1.37 -> 1.21 (-0.15 +-0.12) | 315 -> 270 (noise) | 0.98 -> 1.07 | 1.26 -> 1.03 |

- Peak memory 5.5 -> 5.8 GB. Start to first screenshot and exit 5.2 -> 4.8 s (4 pairs), 6.3 s once with an empty `vulkan-cache`.
- The gain is the GPU's; the main thread does slightly more on Vulkan (`worldPass`, `entityPass`, `bloomPass`), so a scene the CPU limits gains less.
- `uiPass` reads 0.005 ms against 0.05 on the GPU: the two timers bound short passes differently, so compare frames, not small passes.
- What mattered while building it: `vkQueuePresentKHR` costs 0.2 ms of the calling thread, so it runs on `PresentThread` (caves 643 -> 820
  fps, one run each); uniforms are copied into the card's memory at about 1 us per 3 KB, so arrays sit in a block of their own (`entityPass`
  while flying 0.40 -> 0.22 ms).

#### 2026-12-24 Cave chambers (headless, branch cave-shapes, a busy shared desktop)

- `CaveOpennessProbe` (3 seeds, 144 chunks per band, `DOTNET_TieredCompilation=0`), before the chambers -> the first
  chamber build: open share 17.0 -> 13.2 % (0..-64), 17.0 -> 13.1 (-64..-160), 26.4 -> 21.6 (-160..-264), 31.8 -> 22.7
  (-264..-400), 38.7 -> 25.4 (-400..-496); the whole fill 0.64/0.55/0.50/0.49/0.44 -> 0.92/0.75/0.78/1.25/0.77 ms per
  chunk, of which the chamber stage 0.15/0.19/0.26/0.51/0.28. The after run took 31 minutes against 11 for the
  baseline, so load inflated it; treat the cost as an upper bound. Since then the stamp opens or skips whole lattice
  cells whose corners lie surely to one side (`ChamberField.SureMargin`), pre-filters the forms per chunk and caches the
  passage bounds, and the site chance rose a little to win back open space; neither was measured again (the user
  stopped the measuring rounds). The probe source lives outside the repo (the session's tools folder).

#### 2026-12-21 FPS audit (dev desktop, branch perf-audit)

RTX 3070, i5-12600KF (6 fast and 4 slow cores), 1280x720 (the benchmarks from 2026-12-22 on ran at 1080p, the saved setting), High, `VOXEL_TIME=147`, Release on .NET 10.0.5, `tools/perf-bench.py`, no
overlay. One run; the machine drifts a lot between runs (the same build read 208 and 302 fps settled), so compare arms inside one run.

| phase | fps | 1% low | p99 ms | CPU ms | GPU ms | GPU held the frame |
|---|---|---|---|---|---|---|
| settled at spawn, 1,189 chunks drawn | 304 | 178 | 5.0 | 2.23 | 3.22 | 89% |
| sprint flight, streaming | 183 | 74 | 12.0 | 4.42 | - | 20% |
| cave biomes, 1,941 chunks drawn | 311 | 111 | 8.1 | 3.10 | - | 1% |

- **CPU, settled** (ms): `worldPass` 0.65, `shadowNear` 0.49, `entityPass` 0.28, `entities` 0.22, `lod` 0.19, `uiPass` 0.06.
- **GPU, settled** (ms): `worldPass` 1.34, `shadowNear` 0.70, `postPass` 0.27, `bloomPass` 0.17, `lodPass` 0.14, `cloudPass` 0.13, `aoPass`
  0.11, `waterPass` 0.10.
- **What each thing costs** (arms, frame unless named): shadows off -0.90 +-0.21 and -0.55 CPU; bloom off -0.22 +-0.18; `contactao` off
  -0.12 of `aoPass`; clouds off -0.14 of `cloudPass`; godrays and water reflections off: noise at this pose.
- **`worldPass` is about half geometry.** At half resolution (a quarter of the pixels) it fell 1.84 -> 1.21 ms settled and 0.74 -> 0.54 in
  caves, so roughly 45% and 35% of it follows the pixel count at 720p. Higher resolutions shift that toward pixels.
- **.NET 9 against .NET 10**: no consistent difference over two pairs (the sign changed between rounds).
- **ReadyToRun** (three interleaved startup pairs): 21-26% less frame time over seconds 3-11 of a new world, see F77.

#### 2026-12-13 Funky features made common (headless, branch funky-common, a busy shared desktop)

Release, single thread, default seed, Dynamic, `TerrainGenerator.Compute` warm over four 16 x 16 chunk-column squares
(1,024 columns, best of three rounds), interleaved with a baseline worktree: before 1.565, 1.551 ms; after 1.810, 1.552 ms a
chunk column (0 to 15 %, within the noise of the shared machine). Funky terrain now covers 6 % of chunk columns (2.4 %
before), each paying the patch's usual ~0.2-0.5 ms; the new `FunkyTerrain.Reshapes` sample in the spire, arch and anomaly
verdicts runs once per cached cell.

#### 2026-12-20 Frozen wasteland column cost (headless, branch frost-terrain, shared with other sessions)

Release, warm, default seed, `TerrainGenerator.Compute(waterfalls: false)` over 24x24 chunk columns: frozen strip
(chunks -118..-95, -20..3) 1014 ms after against 930 ms before (+9%), forest (10..33, 10..33) unchanged (~470-500 ms).
The crack water guard (`FrostCracks.ClearOfWater`, a 9x9 square of `WaterLevelAt` per crack column) cost +60% sampled
per column; the per-chunk `CrackWaterMemo` brought it down to the +9%.

#### 2026-12-27 Great range and trail column cost (headless, branch craggy-mountains, a busy shared desktop)

Warm `TerrainGenerator.Compute` over 14x14 chunk columns (the best of 25 passes, since other sessions loaded the machine),
seed 1337 Dynamic, before and after builds interleaved three times, best run of each: on a craggy range at (540, -4760)
1.22 -> 1.27 ms per column, off the ranges 1.35 -> 1.38 ms at (-4000, 5000) and 1.28 -> 1.30 ms at (2000, -9000), on the
great range at (-180, -1160) 0.98 -> 0.97 ms: +2 to 4 % off it, nothing on it. The verdicts are the real work and run once
per cached cell: all 400 great cells within +-10000 took about 2 s for the bodies and 2.6 s with their trails, some 0.1 s
for a range that stands.

#### 2026-12-31 Grand lake column cost (headless, branch grand-lakes, shared and loaded desktop)

`TerrainGenerator.Compute` over 10x10 chunk columns at seed 1337, best of 12 rounds, with
`VOXEL_WORLDGEN_OFF=GrandLakes,ShoreForms,RollingGreatLakes` and without, both processes side by side so they share the load; the best
of three such pairs. In a grand lake 1.51 -> 2.27 ms a column, on its raised side 2.22 -> 2.80, far from any (3000, 3000) 2.38 -> 2.39.
Near the spawn the difference stayed inside the noise. A cell's verdict costs 5 to 90 ms, up to about 0.9 s where it has to ask for
many mountain range verdicts, which the ranges then find cached.

With twice the lakes (2027-01-01: a second grid, every lay judged) and the trees of their heads, two such pairs, one after the other: in a
lake 1.24 -> 1.26 ms, on a wooded head 0.86 -> 1.12, on a raised side 0.94 -> 1.12, far from any 0.67 -> 0.75, at the spawn 0.48 -> 0.53.
A cell's verdict costs some 20 to 75 ms at the median and 1 to 4 s at worst, once: the first 100 columns at the jungle lake (1345, -9487)
took 2.9 and 3.5 s without the lakes and 4.9 and 5.5 s with them, those far from any no longer than before. Measured again over the
alpine regions on a busy machine: no steady difference per column, the jungle lake's first 100 columns 5.1 and 8.0 s without, 6.7 and 14.5 s with.

#### 2026-12-30 Mountain passage column cost (headless, branch mountain-passages, shared and loaded desktop)

Warm `TerrainGenerator.Compute` of the chunk column in the middle of a passage against two plain ones 12 chunk columns away,
best of 60 passes, seed 1337 Dynamic: at (96, -1940), longer than the final rules allow, 6.3 ms against 3.4 and 3.7, at (-176, -1452) 3.1 against 3.7 and 2.6, at
(-1724, -392) 2.7 against 2.3 and 3.5. Other sessions kept every core busy, so only the order holds: a passage column costs
about what a neighbor does, twice as much at worst. The verdict is the real work, once per 512-block cell on a worldgen thread:
0-1 ms where the cell has no mountain, 46-193 ms warm where it has one (four such cells). Cold, with everything the land reads
still to be made, 0.2-2.4 s in those cells, and about 0.17 s on average over 576 cells of each of two seeds (at worst 3.2 s).

#### 2026-12-27 Craggy range column cost (headless, branch craggy-mountains, shared desktop)

Warm `TerrainGenerator.Compute` over 14x14 chunk columns (median of 25 passes), seed 1337 Dynamic, before and after builds
interleaved three times (middle run): on the range at (540, -4760) 1.08 -> 1.29 ms per column (+20 %), off the ranges
1.41 -> 1.46 ms at (-4000, 5000), 1.30 -> 1.35 ms at (2000, -9000) and 1.38 -> 1.45 ms at (6000, -6100) (+3 to 5 %: the
two cell windows and the river clearance). Ranges cover about 4 % of the land.

#### 2026-12-20 Wild massif column cost (headless, branch wild-mountains, shared desktop)

`TerrainGenerator.LandHeight` over a 128x128 block patch, 3 warm passes, seed 1337 Dynamic: 3.74 us per column on the
frozen twin massif at (-8330, 6469), 3.05 us on plain land 1200 blocks east of it, so about 0.7 us (+23 %) per column
inside a massif (one warp pair, one crag read and a pow per horn), and off every massif only the cell range and the
per-thread verdict window. Massifs cover well under 1 % of land, so the world-wide cost is noise.

#### 2026-12-19 Rock tower column cost (dev desktop, branch blocky-mountains, shared with other sessions)

Release, warm, default seed, 250k columns of `TerrainGenerator.LandHeight` over a dense Dolomite field (-1500..-1000,
0..500): 1314 ms in all, of which `RockTowers.Sample` 345 ms (about 1.4 us per column, a quarter of `LandHeight` there).
Before the per-thread verdict window and the lobe cull ahead of the noise reads it was about 7.5 us per column. Outside a
field the only new work is one region noise read per column (and per tree candidate and per surface strata column).

#### 2026-12-12 Extreme range column cost (dev desktop, branch mountains, shared with other sessions)

Release, single thread, default seed, warm `TerrainGenerator.Compute` over 200 range chunk columns (profile over 0.3)
and 200 plain land chunk columns, three passes, two runs: range 2.5 and 8.1 ms per column, plain 1.4 and 6.3 ms (the
machine was loaded by other sessions, so read the ratio, about 1.3-1.7x, not the absolutes). Off a range the only new
work is `ExtremeRanges.Profile`, 0.2-0.6 us per call (one region noise read, early out), about 50-150 us per chunk
column, plus one more `Profile` per funky column for `FunkShare`. A range column is taller (up to ~180), so its fill,
skylight and far-LOD scan touch more solid cells than a plain one; in game near a red range crest the run held 31-53
FPS while streaming (VOXEL_DEBUG, not an A/B).

#### 2026-12-12 Dynamic coasts (headless, branch coasts)

A throwaway probe over 148 coastal chunk columns of seed 1337 Dynamic (centers at folded ocean weight 0.3..0.5,
all inside the shore band): `TerrainGenerator.Compute` 1.59 ms per column including the shore hook, whose own work
(`LandBiomeAt` plus `KindAt`, measured with an extra ocean-weight read per cell) is at most 0.32 ms per column. The
`CoastFeatures` stamp costs about 0.2 ms per coastal chunk on a cold site cache (site verdicts build neighbor
columns) and about 1 µs warm, after the 2D footprint bound (`CoastFeatureShape.Covers`) skips columns the shape
cannot reach. Off the shore band and in Legacy both are a weight compare.

#### 2026-12-12 Big water column cost (dev desktop, branch big-water)

Release, single thread, default Dynamic seed, cold caches (`WorldSeed.Apply` + GC before each pass), against a detached
worktree of the parent commit, three passes each. A dense 48x48 block of chunk columns (the streaming case: a
64-block waterfall cell's verdict serves about 16 chunk columns): 0.81, 0.82, 0.85 ms per column before, 0.94, 0.94,
1.02 after (about +15 %). A sparse sample (one chunk column in every 21, so every column pays for fresh cells' verdicts,
the worst case): 0.86-0.88 before, 2.7-2.8 after. The cost is the waterfall verdict (`WaterfallSites.Build`: per
candidate a `LandHeight` walk, then `TerrainGenerator.Compute` probes of the real columns near a cliff) plus one site
lookup per column for `ShapeColumn`; Legacy returns before any of it. If it shows in streaming, cache the probe's
columns in `ColumnCache` or prefilter more candidates on `LandHeight`.

#### 2026-12-12 Stacked hills (headless, branch stacked-hills)

Release, single thread, default seed, Dynamic: `DoubleHills.HeightDelta` (mask, base, back hill and hump, at most four
one-octave noises; it returns at the mask, and off the base's crest after two) costs about 73 ns a call, about one `HillNoise`
sample, i.e. under 0.1 ms over a chunk column's 1,024 `LandHeight` calls. The old two-noise term (mask plus a two-octave back
hill) cost about the same; next to a chunk's fill (milliseconds) it is noise.

#### 2026-12-12 Hill outcrops (headless, branch boulders)

Release, single thread, default seed, Dynamic, column cache warmed over an 880-block square round the origin (6561
outcrop cells, 65 accepted sites, 3050 rock cells): the cold site verdicts (`HillOutcrops.SiteAt`, voxelization included)
cost 115 ms in all, about 38 us per chunk column; `HillOutcropStamp.Stamp` with the sites cached about 10 us per chunk
(5796 chunks, most leave at the field test); `HillOutcrops.IsNear` (the tree, boulder and log gate) about 0.75 us per call
warm. Next to a chunk's fill (milliseconds) this is noise.

#### 2026-12-20 Desert rock formations column cost (headless, branch desert-rocks)

Release, single thread, default seed, Dynamic, `DesertRockTests.ReportCostAndPlaces`: the chunk column at the center of
each formation site against a plain one off it, `TerrainGenerator.Compute` warm: formation 2.6 ms, plain 1.1 ms a chunk
column (the forms' band bits over their boxes, the per-column tidy and the `FunkyCleanup` flood of a tall butte's layers).
Every other column pays one cached site lookup per chunk column. The cell verdict (the kind's builder over up to
`SpotTries` spots, the other features' `Meets`) averages about 0.4 ms per 160-block cell, once.

#### 2026-12-30 Cliff prows column cost (headless, branch cliff-prows)

Release, single thread, seed 1337, Dynamic, `TerrainGenerator.Compute` warm over five prows' chunk columns and the plain ones up
to four chunks round them, three passes, medians: prow 2.43 ms (645 samples), neighbor 2.46 ms (2520), so no difference
above the noise. The site verdict is the cost: about 85 ms per 320-block cell, once per cell, measured with every core
busy, so roughly 0.2 ms spread over each of its 400 chunk columns.
The openness rule added later that day costs nothing measurable: over 144 cells on one thread the scan took 45.6 ms a cell cold and 8.7
warm with it (`LandHeight` at 6.1 us) against 51.5 and 17.7 without (at 12.0 us, the machine busier).

#### 2026-12-31 Desert hollows column cost (headless, branch desert-slots)

Release, single thread, seed 1337, Dynamic, `ColumnCache.Get` cold over 361 chunk columns (19 x 19) round a site, the switch on
against off (`VOXEL_WORLDGEN_OFF=DesertHollow`): 7.23 against 6.70, 5.44 against 4.05 and 2.92 against 2.20 ms a chunk column at three
hollows; 2.75 against 2.69 in red desert without one, 1.80 against 1.67 at the spawn. One run each on a busy machine, the cold verdicts
included. Asking the neighbors' shapes afresh for every hanging run cost 6-9 ms more, hence the kept ones in `DesertHollow`.
Again on 2027-01-01 with the broken-up and raised rims, 625 chunk columns (25 x 25) a site: 5.07 against 4.35 and 7.31 against 6.49 at two
raised hollows, 4.99 against 4.38 and 3.92 against 3.61 at two level ones, 3.09 against 3.18 at the spawn.

#### 2026-12-31 Dry towers column cost (headless, branch dry-towers)

Release, seed 1337, Dynamic, on a machine busy with other sessions, two runs with `VOXEL_WORLDGEN_OFF=DryTowers` and two without.
Filling the 2109 chunks round (3361, 24, 4265), beside a group, on four threads as the workers do, warm: 1.7-2.1 s with the towers,
1.7-1.9 s without, so they cost nothing measurable per chunk. The site search is the cost, once per 1536-block cell (2304
chunk columns) that holds dry land, and the workers that need the cell wait for it: from cold the same chunks take 17.5 and 18.4 s
against 16.5 and 16.6, the 60th of them 12.9 and 13.8 s against 12.5 and 12.5. The search asks its tests by price (climate, heights,
then lakes, then the other landforms) and lays every sample on one world grid, so a cell's candidates share the cached ones.
`FunkyTerrain.Reshapes` no longer asks a lake verdict where the dry land would not be funky anyway: the same answer, for every caller.

#### 2026-12-30 Giant leaning rocks column cost (headless, branch leaning-rocks)

Release, single thread, Dynamic, on a machine busy with other sessions: `TerrainGenerator.Compute` warm on a rock's own chunk
column against a plain one 7 chunks off, up to 40 sites: seed 1337 2.54 against 2.68 ms, seed 304621033 3.24 against 4.03 ms,
so no difference shows. `LeaningRockColumns.Apply` alone is 0.02-0.08 ms a chunk column on a site. Carving a rock's runs, once
a rock, takes 3-5 ms. The verdict of a 384-block cell (144 chunk columns), once and every other feature's cold verdicts
included, averages 21-27 ms of CPU; the slowest cells, open land where all 200 spots fail late, take 0.3-0.6 s warm.

#### 2026-12-23 Rock monoliths column cost (headless, branch rock-monoliths)

Release, single thread, seeds 304621033 and 1337, Dynamic, a throwaway timing test: `MonolithColumns.Apply` over every
chunk column of a group's box, 20 repetitions, costs 0.1-0.3 ms a chunk column (the per-level tables are built once per
monolith, the angle terms once per column), on top of the plain `Compute` (1.5-3.7 ms on the shared, loaded machine
that day, too noisy to split further). Every other column pays one cached group lookup per chunk column. The cell
verdict (land gates, each form's footprint sampled every 3 blocks, the other features' `Meets`, the funky sample and
`SeaReach` over each footprint) averaged about 4 ms per 384-block cell cold, once per cell.

#### 2026-12-13 Worldgen anomalies column cost (headless, branch anomalies)

Release, single thread, default seed, Dynamic, `AnomalyTests.ReportCostAndPlaces`: the chunk column at the center of 60
anomaly sites against a plain one 9 chunks off each, `TerrainGenerator.Compute` warm: anomaly 1.8..2.0 ms, plain
1.2..1.3 ms a chunk column (the forms' band bits over their boxes and the `FunkyCleanup` flood of a tall needle's
layers). Every other column pays one cached site lookup per chunk column (`AnomalyColumns.Gather`, before the column
loop) and nothing per column cell. The cell verdict (land class, the kind's builder over up to `SpotTries` spots, the
other features' `Meets` and the funky sample of the box) averages 1.2..1.5 ms per cell, once per 176-block cell.

#### 2026-12-13 Shattered scorchlands column cost (headless, branch scorch-wasteland)

Release, single thread, default seed, Dynamic, `ScorchTests.ReportCostAndPlaces`: 64 chunk columns deep in the Charred
province (strength 1) and 64 temperate columns, `TerrainGenerator.Compute` warm (caches filled by a first pass, shared
with other sessions' load): scorched 1.86..2.17 ms, temperate 0.99..1.22 ms a chunk column. The extra ~0.9 ms is the
relief's ten noise reads per column cell (districts, fissures and their warp, plateau, ridge, dunes, scars, lava) plus
the form bits and the forms' `FunkyCleanup` pass on the columns a form crosses; outside the province a column pays one
strength read (the province noise is already sampled for the biome). If it shows in streaming, the first cut is to skip
the noises whose district weight is 0 for the whole chunk column.

#### 2026-12-12 Mega arches column cost (dev desktop, branch mega-arches)

Release, single thread, default seed, Dynamic: the chunk column under each of the 25 arches of a 24x24 cell square
(6912 blocks a side) and 25 plain land chunk columns one cell over, each timed cold (every cache cleared by
`WorldSeed.Apply`, then a GC) and warm (five repeats). `TerrainGenerator.Compute` warm: arch columns 1.46 ms, plain
columns 1.20 ms; `MegaArchColumns.Apply` alone 0.28 ms on an arch column (each cell tests every arch's roof
superellipse, its two value noises and the pillars' sections) and 0.0006 ms elsewhere (one or two cached cell
lookups). Cold, the arch verdict (its probe of the real columns under the pillars, or the land footprint on a 4-block
grid) is lost in the other caches' rebuild (7.1 ms arch columns, 12.1 ms plain, both dominated by the shared
caches). The arches cover a tiny share of land (about one 288-block cell in 18 holds an arch on the default seed, most of them small).
If it shows in streaming, tabulate the roof's per-column span once per chunk column.

#### 2026-12-12 Funky spires column cost (dev desktop, branch funky-spires)

Release, single thread, default seed, `TerrainGenerator.Compute` over the chunk columns of four clusters and the plain
chunk columns within three chunks of them, two warm passes: spire columns 1.63, 1.17, 1.30, 1.01 ms; plain neighbors
0.82, 0.41, 0.40, 0.48 ms. A spire chunk column pays about 0.6 to 0.8 ms more (each column evaluates every covering
form's section per cell, three `Pow` and a `Sqrt`, then the cleanup flood); the clusters' boxes cover well under 2 % of
land, and every other column pays one or two cache lookups for the cluster cells near it. The cluster verdict (with its
water search, which probes a few real columns) costs under 1 ms warm and the fall verdict under 2 ms, once per cluster.
If it shows in streaming, tabulate each form's per-level spine, radii and stretch once per chunk column.

#### 2026-12-12 Funky terrain column cost (dev desktop, branch funky-terrain)

Release, single thread, default seed, `TerrainGenerator.Compute` over 150 funky chunk columns and 150 plain land chunk
columns (min height over 20) round the origin, three passes: funky 0.50, 0.50, 0.72 ms per column; plain land 0.27, 0.28,
0.54 ms. A funky chunk column pays about 0.2 ms more (the 3D lattice, ~1000 noise samples); about 11 % of chunk columns
hold funk, and every land column pays one more 2D noise for the mask.
Rework (branch funky-shapes, same method, a busier desktop): funky 1.06, 1.21, 0.93 ms; plain land 0.86, 0.71, 0.74 ms.
The cleanup flood (FunkyCleanup) keeps a funky column's extra cost at about 0.2 to 0.5 ms, and only about 4.6 % of
chunk columns hold funk now.

#### 2026-12-05 GPU cost by pass and inside the passes (T1000, branch perf-gpu-profile)

Quadro T1000 Max-Q 4 GB laptop, driver 597.06, Release, `VOXEL_GRAPHICS=high`, 1280x720, perf-lab worldgen settled
(hovering at (0.5, 110, 0.5), `VOXEL_TIME` 147), GPU lock held. By pass: the `GpuPassTimer` rows (whole-process, one
run, after F45 and before F46-F48 and the master merge of F38/F43/F44); inside the passes: `// TEMP-DIAG`
`GL_TIMESTAMP` queries around the opaque chunk run and the near chunk casters, with a per-frame round robin of
variants in one process (~100 frames a variant per 5 s window), so every variant shares the clock state.

| Rank | Pass | GPU ms | What inside it costs |
|---|---|---|---|
| 1 | `worldPass` | 11.05 | Opaque chunk run ~10.4 + Hi-Z culls 0.36 (two splits). Vertex stage ~3.2 (every vertex pushed off screen), fragment shading ~4.2 before F45 (a fragment stage cut to its albedo: 8.2 of 12.4), of which point lights 2.1 (F45 removed them where no light reaches), the PCF shadow taps 0.8, the leaf backlight 0.25, the cloud shadow 0.2, fog and grass shimmer ~0; the water code compiled in 0.75 (F47). Not per-fragment: blending off, the glow target (F44 notes) and anisotropy 1/4/16 changed nothing. Without the Hi-Z cull the run costs 23.5 instead of 12.4 |
| 2 | `shadowNear` | 6.63 | Chunk casters ~6.2: fill-bound, not vertex-bound (vertices alone 2.35; a quarter-size viewport 2.8; no alpha-test fetch 3.75). The fetch is the anisotropic atlas sample (F43, below High now), the order costs ~0.2-0.6 (F48) |
| 3 | `shadowFar` | 2.01 | The far map's re-render frames (chunk and LOD casters; spread over the frames since, see F33) |
| 4 | `lodPass` | 1.15 | The far LOD through the chunk program; the water code 0.13 of it (F47) |
| 5 | `postPass` | 0.98 | Tonemap + FXAA; a two-pass display image was slower (Ruled out, perf-gl-driver) |
| 6 | `uiPass` | 0.63 | HUD and the profiler's own glyphs |
| 7 | `aoPass` | 0.49 | Per pixel (scales with Render Scale, F44) |
| 8 | `bloomPass` | 0.47 | Per pixel (F44) |
| 9 | `cloudPass` | 0.28 | |
| 10 | `lighting`, `waterPass` | 0.26, 0.24 | |

Underground (`perf-explore-underground`) the near cascade is idle (0.00-0.45 ms) and the opaque run is the frame.

#### 2026-10-31 (branch biomes, c8e0f3c6)

`Build: Release | debugger False | serverGC False | latency SustainedLowLatency | cpus 12`;
`GPU: Quadro T1000 with Max-Q Design/PCIe/SSE2 | NVIDIA Corporation | GL 4.6.0 NVIDIA 597.06`;
`LodGen: 1 workers`. `perf-fly` x3 (58 lines each), `VOXEL_TIME=60`; SM clock 1530 MHz at start,
last-10-s average 1086-1292 MHz (min 765) at 74-75 C. GPU table over the 68 full-timing lines
(frame mean 16.7 ms, pass sum 15.0 ms):

| Pass | GPU avg ms | share | worst |
|---|---|---|---|
| shadows | 5.35 | 36% | 15.9 |
| worldPass | 3.90 | 26% | 11.8 |
| reflect | 2.36 | 16% | 14.1 |
| cloudPass | 1.08 | 7% | 1.9 |
| lodPass | 0.91 | 6% | 10.7 |
| postPass | 0.43 | 3% | 0.95 |
| uiPass | 0.36 | 2% | 1.0 |
| waterPass | 0.34 | 2% | 1.5 |
| aoPass | 0.26 | 2% | 1.9 |

`shadows` is the one shadow row before F1 split it into `shadowNear`/`shadowFar` (landed; see Landed results).
Averaging every line that carries a pass instead: shadows 5.85 ms (n=137; settle 3.2, land legs 7.7,
bay 6.7, far 4.3), worldPass 3.79, reflect 2.26, lodPass 0.99. `godPass`/`raysPass` were 0 at this time.

- Frame (avg ms): settle 10.3 (60-264 fps), land legs 24.2, bay 22.1, far 17.1; settled with 17077
  loaded / 1214-2101 visible chunks 21.6 ms (~46 fps), of which the fence wait is 15-19 ms. GPU-bound throughout.
- CPU (avg~worst): `chunkApply` 4.1-5.1~530 (5-12 sustained on the land legs), `lod` 0.8~30, `fluidTick`
  0.25~15, `entities` 0.32~11.5. One 450-740 ms frame per run on the bay teleport (`chunkApply` 530/454
  ms, or the fence wait 737 ms). The old 1306 ms `lod` spike did not reproduce.
- GC gen0/s: 10-45 streaming (phase means 16-25), 3-7 settled.
- `wgen`: 143-5430 chunks/s (~1700 avg), median 1.31 ms/chunk; cold first second 29-34 ms/chunk (tree
  batches 17.7); full 17077-chunk ring ~12 s after launch.
- Probes (alone): mesh 5475 us/build, 6223 with blue lamps (+14%; 25188 opaque + 7052 translucent
  vertices). LOD median/min/mean ms: L0 28.2/17.8/48.1 (cold firsts ~145), L1 22.3/10.0/20.4, L2
  80.3/3.9/78.6 (max 168); medians swing between invocations with the cold prefetch.

#### 2026-10-28 reference (T1000, throttled, perf-fly x3)

| Pass | GPU avg ms | share | worst |
|---|---|---|---|
| shadows | 6.65 | 42% | 19.7 |
| worldPass | 3.64 | 23% | 7.1 |
| reflect | 2.54 | 16% | 10.0 |
| cloudPass | 1.20 | 8% | 2.7 |
| lodPass | 0.72 | 5% | 1.9 |
| postPass | 0.46 | 3% | 1.4 |
| waterPass | 0.35 | 2% | 1.6 |
| uiPass | 0.35 | 2% | 1.0 |
| aoPass | 0.25 | 2% | 0.8 |

Mean frame 18.1 ms, GPU sum 15.9. GPU-bound throughout; `chunkApply` avg 7 / worst 46 ms; one `lod`
spike of 1306 ms on a far teleport (once in three runs); `fluidTick` up to 18 ms; first-frame
`cloudPass` 16 ms CPU / 33 ms GPU. GC 20-45 gen0/s streaming, 4-11 settled; ~2x slower than the
2026-09-11 snapshot (settled 9-10 ms), partly thermal.

#### 2026-11-22 Dynamic desert mesas (headless)

Release, seed 1337, four interleaved processes (master `c981b47c`, mesas, mesas, master).
A probe warmed 25 origin columns, then directly computed 25 origin columns, 121 columns
around the natural mesa and 49 columns around the existing dunes. Timed work was
`TerrainGenerator.Compute` only, with no mesh, GL or voxel fill:

| Dynamic area | Columns per process | Milliseconds (master / mesas / mesas / master) |
|---|---:|---|
| Origin | 25 | 28.4 / 12.4 / 9.9 / 28.1 |
| Mesa | 121 | 219.0 / 105.6 / 94.2 / 274.2 |
| Existing dunes | 49 | 27.4 / 36.5 / 33.0 / 120.2 |

Legacy controls shifted too, and the timings varied enough to leave overhead inconclusive.
The output comparison found 8,045 changed fine columns within the sampled mesa footprints.
Sampled origin and existing dunes, all sampled Legacy cells, and sampled water levels and
oasis flags matched. This checks locality on the measured windows.

#### 2026-12-05 Dynamic coast warp (headless)

Branch coast-warp, Release, seed 1337, a temporary probe (deleted). The coast warp is two progressive
OpenSimplex2 domain-warp octaves inside `BiomeClassifier.PreIslandOceanWeight`, so its cost is that read's:

| Measure | Warp off | Warp on |
|---|---:|---|
| `PreIslandOceanWeight`, ns per read (2M reads, `DOTNET_TieredCompilation=0`, 3 runs) | 61-74 | 171-181 |
| Reads per chunk column, cold `Compute` (counted) | 330 inland / 459 coastal | same |

So about +110 ns a read, +36 us an inland and +50 us a coastal chunk column against a `Compute` of
about 0.9-1.0 ms a column: roughly +4-5 %. The interleaved `Compute` A/B (9 pairs of 245 columns
around five coasts and five inland points) ran while other sessions loaded the machine and only
bounds it: inland medians matched within noise, coastal ones read 10-30 % higher, but the warp also
moves which coastal columns are ocean, so that window computes different terrain. A single octave
would halve the read's extra cost but only rounds the contour (no inlets); the spawn clearing
skips the warp entirely.
#### 2026-12-05 Scree slope probe (headless, branch scree-cost)

`IsScree` (ace1e30b) re-ran `LandHeight` at four neighbors for every bare-rock column in the scree band on a gravel
patch. Measured over 48 Dynamic massif chunk columns (every chunk layer of each, warm column cache, only
`ColumnCache.GenerateColumn` timed, seed `WorldSeed.Default`, a temporary probe, not kept): 318 columns reach the probe
per pass, so 1,272 extra `LandHeight` calls (about 6.6 columns, 26 calls per chunk column) and ~34 KB of allocation.
Time on a contended shared machine (T1000 box, 5 interleaved pairs of fresh processes): fill median 16-22 ms probing
against 11-13 ms reading `ColumnData.Land`, about 3 us a call. Against 07ae5997 (before the band) the fill was ~7-10 ms,
so the probe was most of the band's cost. The neighbor heights now come from `ColumnData.Land` (stored by
`TerrainGenerator.Compute`, one float a column; a neighbor chunk column's at an edge), 0 extra calls, 0 B; the generated
blocks hash identically to before (FNV over all 48 columns' chunks). Rule locked by
`DynamicReliefTests.ScreeFromTheColumnsLandHeightsMatchesProbingTheNeighbors`.

#### Worldgen and LOD (headless)

Method: a temporary `Compute` probe, 64-column warm-up, median of 5 interleaved pairs in fresh
processes. Absolute cost drifts between sessions (0.18-0.40 ms per chunk column); only pairs compare.

| Phase | feature | `all` | land control | worst category |
|---|---|---|---|---|
| B (2026-10-29) | massifs and peaks | +6.8% | +6.8% | massif +16.2% |
| C (2026-10-30) | islands | +16.4% | -1.7% | island +39.8% |
| D (2026-10-30) | great lakes | +3.5% | +5.2% | lake +23.5% |
| E (2026-10-31) | great-lake rivers | +5.3% | +0.9% | outflow +7.5% |

- The tax is the site scans (`TerrainSites.CellRange` + `TryRoll`), paid before any distance cull.
- Archipelago shelf (2026-12-05, Dynamic only, a temporary in-process probe on the default seed: the
  minimum of 5 reps of `ArchipelagoShelf.Lift` against `LandHeight` over the same columns of a ±12000 grid,
  two runs): +1.7..1.9 % of `LandHeight` over all columns, +3.5..4.0 % over ocean columns, +4.5 % inside a
  footprint. Land and water shallower than 3 pay one compare; deeper water pays one `CellRange` scan of the
  archipelago cells and one `IslandSmallNoise` read inside a footprint. The sea-stack gate adds a shelf
  scan per stack candidate only for columns already in the stacks' shallow band.
- `GreatLakes.BuildSite` (cached per cell): warm accepted ~2.1 ms, rejected ~0.005 ms; the +-16000
  box ~61 ms cold / 23 ms warm.
- LOD build medians 17.7 / 17.6 / 65.3 ms at levels 0/1/2, tracking the 36/100/324 prefetched
  columns; cold sweep of 203 coarsest regions ~41 s; first finest region cold 1.1-1.5 s, warm ~7 ms;
  full 17,077-chunk ring ~5.0 s with 4 generation threads (headless).
- Hell chunks (`L-6`, 2026-11-07, `WorldgenCostProbe` `hell` class): a wholly-hell chunk skips the
  overworld pipeline, warm 0.024 ms (the stamp 0.019 ms) against deepStone's 0.92 ms; cold 0.33 ms.
- Sky chunks (`L-12`, 2026-11-07, `WorldgenCostProbe` `skyIsland` and `cloudSea` classes): a chunk in
  the island band or the cloud sea takes the sky short path, warm 0.031 ms (island stamp 0.030 ms) and
  0.05-0.11 ms (sea stamp); cold 3.9 / 7.8 ms, all but the stamp being the column-cache neighborhood
  scan every chunk pays. Open sky in the island band costs a few zone hash rolls (the zone gate).
  With the biomes and skins (`L-7`/`L-8`, same probe and 6 chunks, two runs each against a HEAD
  worktree): the stamp warm 0.15-0.16 ms mean against 0.019-0.022 ms before, cold 0.25-0.30 ms against
  0.03; whole chunk warm 0.16-0.17 ms, still under a fifth of deepStone's ~0.7 ms. The open field now
  covers a one-cell ring and the skin reach (up to 7^3 lattice points, 18x18x21 blends) and every cell
  near open cavern is classified; the biome and pool noises sit on per-layer 2D lattices (4 and 9
  points a chunk), which made no measurable difference, so the halo field and the per-cell classify are
  the cost. Untried: a halo only where a wall test can reach it.
  With the flora (`L-9`, same probe, two runs each): the stamp warm 0.26 ms mean (0.14-0.18 with the
  flora rule stubbed out: the vine scan reads up to 6 mask cells over every air cell and the mask
  grew 3 rows for it), the `HellTrees` stage warm 0.003 ms and cold 0.6-0.75 ms mean (a cold sample
  regrows every tree it crosses; in game a tree is grown once per cell and layer and cached). Untried:
  a per-column vine pass in the stamp instead of the per-cell scan.
- Sky biomes and flora (`L-13`, 2026-11-07, `WorldgenCostProbe` `skyIsland` class, one run each): a
  sky-island chunk warm 0.065 ms against 0.034 before (the island stamp 0.061 ms, now asking the flora
  rule per cell, and the `SkyTrees` stage 0.006 ms); cold 4.1-4.3 ms against 3.9, of which `SkyTrees`
  0.33 ms mean (a cold sample regrows every tree it crosses; in game a tree is grown once per cell and
  cached). Untried: the stamp asking the flora rule only at the top, the plant cell and the vine run.
- Sky islands everywhere (2026-11-07, `IslandOpenSkyWeight` 0.7, 112-block island cells, `TouchesLand`, the
  zone gate gone; `WorldgenCostProbe` `skyIsland` class, one run each, different island samples since the
  layout moved): a sky-island chunk warm 0.14 ms against 0.34 ms at the previous commit (island stamp 0.10
  against 0.22, `RuinsSky` 0.018 against 0.077), cold 5.0 against 12.1 ms (the column scan). Over a grid of
  6400 band chunks at y 352 around the origin the island stamp averages 17 us a chunk (three passes) against
  10-25 us at the previous commit, though the band now holds about 30x as many islands: the old zone and
  landmass gate cost about what the 2 x 2 island rolls cost now.
- Tablelands (2026-12-05, branch terraces, `TerrainShelves.TablelandMask`/`WithTablelands` in `LandHeight`):
  no allocation; one 1-octave OpenSimplex2 sample per Dynamic land column off the coast band and the
  spawn clearing, plus `CordilleraSupport` only inside the region (11 % of land). Same-process share of
  `LandHeight` (25600 points per set, best of 5, `DOTNET_TieredCompilation=0`, two runs): 2.0-2.3 % on
  ordinary land (0.07-0.09 of 3.7-3.8 us), 6.4-6.6 % in a forest tableland and 8.2 % in the desert one.
  Whole `Compute` against a HEAD worktree (400 land and 100 tableland chunk columns, 5 interleaved pairs)
  stayed inside the shared machine's noise: median pair ratio 0.97 land, 0.96 tableland, spread +-50 %.
- Identity recipe: dump `LandHeight`, `WaterLevelAt` and `SurfaceWaterWeight` bits before and after
  on a +-20000 grid at stride 37, plus `Compute` on 1000 random chunk columns; zero changes allowed
  outside the intended footprint.

### Landed results (kept for the numbers and the traps; the designs live in `docs/agents/`)

- **F95 A fell's chunks rebuild on the mesh workers** (2026-12-31, Quadro T1000 Max-Q, i7-10750H, 1920x1080 Medium, OpenGL, branch fell-remesh). The
  standing tree's chunks are built behind the meshes they show and swap with the falling copy in one update (`FellRemesh`,
  `HeldMeshes`). Mahoganies of 1,100 to 1,800 cells on the flat floor, 7 chunks each (a `VOXEL_TRACE` zone around the swap): the main thread's
  part of a swap 1.2 and 5.3 ms to 0.13-0.30 (4 fells), the first after launch 14.6 to 2.3 and 4.1; chunk builds on the main thread 7 to 0.
  The swap still comes 1 to 5 updates after the fell. **No frame time**: other sessions had the machine at 100% CPU with collections of
  seconds in both builds, so the wall times say nothing; only the main thread's own work was compared.
- **The whole-game pass on the laptop** (2026-12-31, Quadro T1000 Max-Q 4 GB, i7-10750H, 1920x1080 High, OpenGL, branch perf-pass). Every worldgen
  and mesh change is exact: the `RingFillProbe` hashes at depth 0 and 12 and 1,464 hashed mesh builds equal the old build's.
  Whole builds against each other (5ee4b6d61 and the branch):
  - **Launch** to playing: 9.8 and 10.1 s to 5.0 and 5.0 s. **Ring fill** (`RingFillProbe`, 4 threads): 11.4 to 6.0 s cold, 6.5 to 3.0 s warm, 400 to
    185 MB allocated.
  - **Frames** (`perf-bench`, 2 pairs, 1% low / p99): after a teleport 12 to 29 fps / 76 to 33 ms, streaming 10 to 22 fps / 80 to 42 ms, caves 17 to
    25 fps / 50 to 27 ms. The mean goes 31.2 to 24.8 ms, 21.0 to 23.1 and 15.1 to 13.6.
  - **The mean fps of a fast flight falls** (four minutes, 69 to 55 fps; frames over 45 ms 52 to 8) because the old build never had the world
    loaded: 5,400 chunks on average against 14,200, all of them drawn. **Standing in a loaded world** gains nothing (35 and 34 fps): the GPU takes 28.6 ms,
    the CPU's work went from 5.1 to 4.4.
  - **Garbage** over the same flight: longest pause 12.3 to 8.9 ms, pauses over 10 ms 3 to 0, their sum 9.5 to 25.3 ms a second (more world is made).
    Eight minutes of flying with the far land's records on disk (one run): the heap stays at 1.0 to 1.3 GB and the working set at 2.2 GB from the
    third minute on, 5,508 pauses with 1.7 ms the median, 4.2 the 95th percentile, two over 10 ms and the longest 22.8 (one gen1). A scripted run without a
    world folder never drops those records and climbs to 1.35 GB live: measure memory with one.
  - **One vertex array for every mesh**: 31.2 to 21.1 ms a frame (8 arm pairs), `shadowNear` CPU 7.9 to 1.3, `entityPass` 6.75 to 2.2. The driver
    stalled on switching vertex arrays; `MeshVertexArray` binds buffers to one instead.
  - **Hitches**: the dungeon strip judged sites on the main thread (one 1.4 s stop after a spawn). Mesh builders at normal priority kept the driver's
    own thread off its core: 1% low 22 to 33 fps streaming, 8 to 16 in a settling world. Each 32 MB commit of the opaque pool cost a 60-70 ms frame, so
    a 4 GB card starts at 1.5 GB: 1% low 14 to 20 (2 pairs). The map scans stop after 1 ms; a fluid tick is spread over the frames to the next.
  - **Mesh builds**: 1,058 to 389 us (`MeshBuildCostProbe`'s chunks, one thread): light flood as bits, faces from bit rows, visibility from runs.
  - **Worldgen**: site hashes are asked before the ground, trees found once per chunk column, zero-weighted noises skipped, noise caves carved by
    vectors, tree growth without a hash per question.
  - **Launch**: content, images, sounds and models load on worker threads while the window opens; textures that never sample mipmaps have none; a
    saved world no longer searches a spawn.
  - **The heap over time**: the queue of loaded chunks waiting for their water to wake drained 16 a frame while a fast flight loads up to 2,500 a second,
    and held every chunk flown past (570,000 of them, 3 GB, after four minutes; the old build has it too, slower). It holds positions now, and dry
    chunks do not count toward the 16. A gen0 budget of 1 MB a heap instead of 4 (F96): pauses are the copying of survivors, so p95 9.6 to 4.4 ms and the
    longest 13 to 8, for about 1% more time in collections (80 s flights, 2 against 3 runs).
  - **Traps**: a build error leaves the old binary, so stop a bench on it. An arm that ends in noise on the mean can still halve the slow frames:
    read p99 and the frames over 45 ms. `WorldgenCostProbe.ChunkFillCostPerStage` measures a Legacy world.

- **The far land skips what looks away or lies out of view** (2026-12-27, RTX 3070, 1920x1080 High, 17f5dc8ee against the branch at 2048 blocks on the same
  rings, rings filled). A region's mesh is ordered by 128-block height slab and face direction (`LodPiece`), and every pass drops the pieces that cannot draw a
  pixel. The ceiling (no LOD pass at all) was 0.9-1.4 ms, 75-93% of it vertex work. Frame time, OpenGL, 3 pairs: landmass 3.82 -> 3.11 ms (-19%),
  high 2.68 -> 2.27 (-15%), ground 5.45 -> 4.65 (-15%), flying 3.64 -> 3.13 (-14%); Vulkan, 2 pairs: 3.37 -> 2.66, 2.37 -> 1.93, 4.88 -> 4.05, 3.27 -> 2.75.
  `reflect` about halves. The CPU pays 0.1-0.2 ms. **Trap**: see "culling parts of a region" in `LOD.md`.
- **Far water no longer wakes the sea mirror** (2026-12-27, RTX 3070, High at 4096). The any-pixel query that keeps the mirror alive (`WaterSight`) also
  wrapped the far water sheets, which never sample it, so a sliver of sea on the horizon re-rendered the world: `reflect` 0.97 ms on the ground at 4096,
  0.49 high up, now 0 in both (one play). The sheets wholly past `WaterFancyFarBlocks` draw first, outside the query.
- **No dungeon, garden or ent site is worked out on the main thread** (2026-12-27, RTX 3070, a free flight): 315 ms of worldgen on it, the worst single stop 84 ms,
  became 27 ms. What is left is one 26 ms column read by `LocalPlayer.UpdateHealth` after a long teleport.

- **The first felled tree no longer hitches** (2026-12-31, T1000 laptop at 60-100% load from other sessions, local build, two mahoganies of 1,081 and
  about 1,720 cells, 6 interleaved pairs of launches). It was cold code: 70-80 ms of JIT in the fell frame and 20-30 more in the first update,
  which ran 12 catch-up ticks for that slow frame in unoptimized code. Main-thread CPU ms, lowest to highest run:

  | | first fell before | after | second fell before | after |
  |---|---|---|---|---|
  | Fell frame | 78-85 | 18-24 | 31-39 | 16-23 |
  | First update | 35-43 | 5-10 | 7-21 | 2-8 |
  | First break into pieces | 36-41 | 4-15 | 12-34 | 5-9 |
  | Worst mesh swap | 4.5-7.2 | 1.5-1.8 | 0.3 | 0.2-0.3 |

  The warm-up is about 0.55 s of CPU on its own thread; the scenario's first step came after 5-18 s before and 6-14 s after. The break also stopped
  indexing its parent's contacts once per piece. Not measured on a ReadyToRun publish. **Traps**: warming by repetition does not work, since a loading
  world keeps putting the runtime's optimized tier off (it came 4 s after the first fell); a `BelowNormal` warm-up thread starved and held a
  garbage collection up for 2.3 s. Two of the six "after" launches had 1-2.5 s in which a tick took 17 times as long; in the one that can be
  checked the rest of the frame slowed as much, so read it as the loaded machine.

- **A gravel cascade no longer hitches (F94)** (2026-12-26, RTX 3070, 1920x1080 High, `gravel-cascade` with `VOXEL_SEED=639535579`: one
  block mined, a cave floor of a few hundred comes down). Every block that came loose and every one that landed rebuilt its whole chunk on
  the main thread, 3-4 ms each and up to 128 a ring; the neighbor updates and the cubes' physics were never the cost. Now the
  frame's edits queue each chunk once for the workers (`ChunkManager.DeferRemesh`), a ring has a time budget, and cubes and chips are
  instanced. `entities` over the first 2.5 s: 5.1-16.1 -> 0.5 ms a frame. Frame times of the collapse (worst without the F96 collection):

  | | p99 before | p99 after | worst before | worst after |
  |---|---|---|---|---|
  | Release publish, 3 pairs | 50.7 / 6.1 / 5.1 | 6.4 / 6.6 / 6.9 | 509 / 502 / 328 | 22 / 15 / 15 (the click, F97) |
  | Debug build, 1 pair | 324 | 11.6 | 811 | 54 |
  | `perf-lab/gravel-sheet`, 4,608 blocks, publish, 1 pair | 33.1 | 5.0 | 152 | 22 (the click) |

  **Trap**: p99 hides this. A hitch makes so few frames that two of the three "before" plays have a p99 as good as "after": read the
  worst frames. The landing dust (512 chips, a draw each) cost more than the cubes: `entityPass` 1.6-1.7 -> 0.9-1.1 ms at its height.
  A blast gets the deferral for the gravel it loosens.

- **Sky storeys** (2026-12-24, sky-layers; shared machine with other sessions' test hosts running, so treat single figures as
  +-15 %). Worldgen (a one-off probe, Dynamic default seed, 40 x 40 columns 6 chunks apart, cy 0-8 then 20-70 per column so
  the column cache is warm, 3 interleaved before/after pairs): first-band sky chunks (cy 20-32) 55-73 us before, 114-122 us
  after; upper chunks (cy 33-70) 0.4 us before (empty), 45-65 us after, 2.1 % of them non-empty (first band 5.5 %); ground
  chunks unchanged (same path; 7.3-9.7 ms spread from load alone). The first try cost the first band 180 us: every caller
  collected every storey's islands, and the tree space's per-column `CollectSpans` and one-column boxes miss the box memo,
  so each paid all 23 layers' candidates with their yield checks; `CollectIslands` now takes a height window (only the
  storeys and landmass sets whose band meets it, memo keyed by those parts) and the stamp, point query, trees, tree space,
  ruins, waystones and citadels pass theirs. In game (2 pairs, orders swapped, `VOXEL_DEBUG` perf lines, median of the
  last 20 s after 60 s at each spot, same 17 077 loaded chunks): ground hover at y 90 4.50 -> 4.80 ms in both pairs, all
  GPU: the water reflection +0.21 ms, the world pass +0.07, far shadows +0.06, drawing the high islands the far LOD now
  shows over the horizon (a fix would be drawing the upper sky's LOD only with the eye over the cloud slab); mid sky
  (y 700) 1.12-1.20 -> 1.57-1.67 ms (that sky was empty); on a first-band island 1.53-1.64 -> 1.59-1.67 ms. Memory
  (managed/GC MB) within the run-to-run spread.

- **Black-powder minerals and sulfur-bowl springs** (2026-12-24, `WorldgenCostProbe` plus a one-off probe on the chunks the new stages
  write, 2 interleaved before/after runs, shared machine): the probe's fixed workload holds no Charred, dry-cave or spring chunk (column
  checksum 4708 both sides, the new stages 0.000 ms), and its warm medians stay inside the run-to-run spread. On their own chunks (warm,
  ms per chunk, mean of the stage): the `Sulfur` stage 0.04-0.05 on scorchland surface chunks; `CaveMinerals` 0.15-0.62 on dry-cave chunks,
  0.15-0.23 on spring chunks (the stage scans every underground cell); hell's sulfur pockets raise the `Vulcanite` stage from 0.005-0.01 to
  0.19-0.35 on hell chunks (a value-lattice sample per hell-rock face; a per-chunk corner-max gate cannot skip, because the threshold
  sits under the maximum of a chunk's 64 corners). Spring columns cost nothing measurable in `Columns`. Whole warm chunks: spring
  1.40/1.62 to 1.50/1.86, scorch 1.11/1.05 to 0.94/0.97, dry cave 2.27/2.75 to 1.68/4.54, hell 0.62/0.57 to 0.78/0.72, inside the noise but
  for hell's +0.15. Each switches off by `VOXEL_WORLDGEN_OFF=sulfur,saltpeter,magnetite`.
- **Balanced leaves (F76)** (2026-12-22, RTX 3070, 1080p High, `perf-bench`, 3 rounds): a third leaf style, the closed crown of Fast with the
  fringe of Fancy (`LeafStyle`); Fancy stays the default and unchanged. Settled GPU 2.32-2.35 ms against 2.53-2.56 in five of six Fancy runs
  (`worldPass` -0.13, `shadowNear` -0.10), 379-382 to 413-417 fps; flying `shadowNear` -0.11 ms, the frame within noise; caves the same.
  Fast in the same setup: 1.98 ms, 485 fps. Two of the Fancy runs shared the machine with other work, so the tool's own interval calls the settled frame noise.
- **A hosted world simulates at most 60 times a second (F89)** (2026-12-22, RTX 3070, `perf-hosted`, 3 interleaved pairs): `HostTickPacer` in
  front of the server's `World.Update`; the network pump still runs every frame. `hostWorld` 0.19 to 0.06 ms settled and 0.60 to 0.24 flying, main
  thread -0.13 +-0.06 and -0.45 +-0.08 ms. Flying 5.24 to 4.99 ms (190 to 200 fps, faster in all three pairs, +-0.28); settled the GPU holds the frame, so its fps is unchanged.

- **F25, worldgen features switched off per run** (2026-12-22): `VOXEL_WORLDGEN_OFF` names the worldgen flags to leave out (83 flags,
  `Config/WorldgenSwitches`). Unset, the ring hash and fill time are unchanged. First use, RTX 3070, 1080p High, `perf-lab/worldgen`
  settled, one run each: GPU 2.63 ms a frame; without trees 1.86 (-29%: `worldPass` 1.11 to 0.76, `shadowNear` 0.38 to 0.11, `lodPass` 0.17 to 0.12);
  without small plants 2.47 (-6%); without caves 2.56 (-3%); without mountains and rock shapes, without surface water, or without sky
  islands and clouds 2.62-2.63. Trees are what a generated land view costs beyond flat ground, so F76 is the lever left there.

- **Site lookups asked once per chunk column, hot springs cached (G5)** (2026-12-22, i5-12600KF, optimized code, seven 32x32 regions of a Dynamic
  world, 3 interleaved pairs): `TerrainGenerator.Compute` 2.05 -> 1.64 ms a column cold, 1.92 -> 1.52 warm (-20%), every array identical and the
  ring hash unchanged. `HotSpringGenerator` was the one site family without a cache: a cell that passed its roll measured its climate and land
  height again for each of 256 columns and for every canyon water check. Oases, springs, cliff falls, earth pillars and the erg core are now
  asked once a chunk column (`Meets`, `MayReachChunk`). A radius-8 ring is mostly other work, 0-8% faster, within its noise.
  **Column costs today**: G1's 0.24-0.33 ms was a Legacy world; a Dynamic column costs 0.8-2.2 ms, 4.3 s of worker time while a world loads. Half is
  `LandHeightCore` (six swell and hill noises 0.09, climate 0.06-0.17, river valley 0.07, coast 0.05-0.22 ms), and no single term stands out. What
  would be next is the volcano roll (asked twice a column, 0.07 ms) and the canyons' water checks (`TerrainCanyons.CutDepth`, up to 0.4 ms
  where they cut, measured before the springs were cached).

- **The map's scans are paced per second (F92)** (2026-12-22, RTX 3070, 1080p High, 3 pairs): up to 12 columns were rescanned every frame, so a
  high framerate scanned a column streaming in once for nearly every chunk meshed in it. At 720 a second, what 60 fps always did, `uiPass`
  while flying went from 0.211 to 0.130 ms CPU (+-0.070); the mean frame did not move (GPU-bound at that moment).

- **Garbage by call site (F52, F11)** (2026-12-22, i5-12600KF, `dotnet-trace --profile gc-verbose` over `perf-bench`, one run before and one
  after): main thread 2.16 to 0.95 MB/s settled (about 6 to 2.6 KB a frame) and 2.11 to 1.78 flying; workers 79 to 40 MB/s settled and 157 to
  100 flying (before the light array change below, which spares another third of the mesh builds a 4 KB array). `RingFillProbe` at radius 14:
  700 to 372 MB a ring, same hash. **No frame time change was measured**: two runs of 3 pairs were noise on a machine in use.
  - Main thread: half of it was `MobPasses.ReachOf`, whose closure was allocated on entry for every mob; then LINQ in `MachineManager.SweepGone`,
    string concatenation per arm in `BodyPartMatrices`, a lambda in `Inventory.CountFor`.
  - Workers: the work sets of `CaveLavaLakes.Flood`, `TreeBatches.BuildBatch`, `LeafCluster.Collect` and `FunkyCleanup` are kept per thread;
    `SpireFalls` is asked once per chunk column, not per block column; `SkyCitadels` skips columns no building or bridge reaches; a chunk
    whose light did not change keeps its light array (`Chunk.LightArrayOf`: 33% of the builds while streaming, 7% more are dark and share one).
  - What is left is mostly kept by the chunks (light, block indices) or is tree growth (`TreeGraph`, `TreeRasterizer`).

- **The projects target .NET 10 (F78)** (2026-12-22): local runs already rolled forward to it while releases shipped .NET 9, so measurements now
  match what players run, and no `DOTNET_ROLL_FORWARD` is needed. Same worldgen hash (`RingFillProbe`); no speed difference expected.

- **The tower collapse no longer wakes the leaf decay for bare stone (F14)** (2026-12-22, i5-12600KF, `TowerCollapseCostProbe`, server GC, one run
  each): scheduling the decay around every written cell was 82-87% of the step. A write that no leaf, wood or trunk ground is part of now
  skips it. Step mean 0.541 to 0.059 ms, p99 1.67 to 0.18 ms, frames over 1 ms 179 to 4 of 2142.

- **Waiting workers build the next tree cells (G26)** (2026-12-22, i5-12600KF, ReadyToRun build, 3 interleaved pairs of runs with three far
  teleports each): the four generation threads spent 44% of a ring fill waiting on each other's tree batches, up to 330 ms at a time. A
  waiter now builds a neighboring cell. Time to a full ring after a teleport 1.45, 1.48 and 1.89 s to 1.29, 1.23 and 1.64 s (faster in all
  nine), the first ring of a session unchanged (13.5 and 13.0 s after launch, noise); same chunks (`RingFillProbe` hash).

- **One-pass Hi-Z build (F50), no shadow lookup without skylight (F82)** (2026-12-22, RTX 3070, 1080p, 3 interleaved pairs together): a build
  dispatch reduces four pyramid levels in shared memory and writes only the texels that cover the frame, so three dispatches replace eleven
  per split. `SampleShadow` returns early where the skylight is 0, which every use of it is weighted by. Settled 2.69 to 2.63 ms (-0.064
  ±0.024), GPU `worldPass` -0.071 settled, -0.077 flying (both beyond noise) and -0.10 ±0.12 in caves. Checked on the GPU: every level read
  back and compared with `HizPyramid.Build` over the same depth, no texel off by more than one 24-bit step.

- **A capped gen0 budget (F96)** (2026-12-29, T1000 Max-Q laptop, i7-10750H, .NET 10.0.12, a saved world, walking then flying, 36 s):
  uncapped, gen0 grew to about 1 GB over F91's eight heaps before each collection, which then stopped every thread to copy 110-255 MB of
  survivors. `System.GC.Gen0MaxBudget` 4 MB a heap collects 32 MB at a time: longest pause during play 87 and 90 ms to 11 and 11 ms (2 runs
  each; up to 183 ms seen uncapped), frames over 50 ms 2 and 2 to 0 and 0, mean and p99 within the runs' spread. **Price**: 4-6 collections
  before, 69-77 after, about 0.3 s of pauses in all against 0.13. 1 MB since 2026-12-31 (the laptop pass). 16 MB a heap still paused 29 ms; `GCgen0size` only raises the floor and
  changed nothing; the workstation GC paused 12 ms at most but collects ten times a second and has F91's one lock.

- **Eight GC heaps instead of one (F91)** (2026-12-22, i5-12600KF and RTX 3070, .NET 10.0.5, 2 rounds): random 4-16 ms waits of the main
  thread while streaming, with 0.1 ms of CPU used, no GC pause and no `Monitor` contention, were the workstation GC's one allocation lock,
  which the workers and the main thread share. `ServerGarbageCollection` with `GCHeapCount` 8 took them from 47 to 4 in a hosted flight.
  Hosted flying 172 to 192 fps, p99 14.4 to 10.3 ms, frames over 8 ms 177 to 62 in 8 s; singleplayer flying: mean unchanged, main-thread CPU
  2.77 to 2.39 ms, frames over 8 ms 35 to 12, GC time 0.18 to 0.02 ms a frame. **Price**: peak memory +0.3 to +0.45 GB (~4.1 to ~4.55), and
  the single worst frame of a flight 13 to 17-23 ms, one rarer and larger collection. Tried and dropped: the adaptive heap count (one
  38-46 ms frame), 4 heaps (a little behind 8), a 16 or 32 MB gen0 cap and unpinned GC threads (no smaller worst frame).

- **The server sends and builds off the frame (F89, network half)** (2026-12-22, RTX 3070, `perf-hosted`, 3 interleaved pairs): each
  connection writes on its own thread (`OutboundQueue`), which also packs chunks and columns, and far-LOD regions are built and hashed on a
  pool thread. Flying frame 6.74 to 5.78 ms (-14.2% ±0.59 ms), 147 to 173 fps, `hostNet` 2.07 to 0.35 ms; settled 3.93 to 3.78 ms, and
  its one 260-300 ms frame (the join's first regions) is gone. The client gets its chunks sooner: `chunkApply` +0.10 ms flying.

- **The client stops probing its whole load sphere (F88)** (2026-12-22, RTX 3070, `perf-hosted`, 3 interleaved pairs): `ClientChunkStreamer`
  skips the loaded prefix, and once every chunk is loaded or asked for it waits for the next resend; `ApplyColumn` looks up its nine columns.
  `clientNet` 0.63 to 0.11 ms settled and 2.04 to 1.17 ms flying; the flying frame 7.95 to 6.92 ms (-13%).
- **Servers build only the light (F90)** (2026-12-22): a server world's mesh build stops after the light flood (`ChunkManager.BuildsLightOnly`),
  so its workers skip the emitters. In the same pairs as F88, not measured apart: worker time only, the light is identical
  (`HeadlessLightTests`).

- **A hosted capture (F87)** (2026-12-22, RTX 3070, one run): `perf-bench.py run --scenario perf-hosted` hosts a world and plays it as the joined
  client; rows `hostWorld`, `hostNet`, `clientNet`. First numbers: settled 257 fps with one 270 ms frame in `hostNet`; flying 139 fps
  (7.2 ms: `hostNet` 2.2, `clientNet` 1.3, `hostWorld` 0.7) against about 264 in singleplayer, 317 frames over 8 ms in 8 s.
  Still missing: a client on another machine, and more than one player.

- **Far chunks rebuild once a second at most (G21, `RemeshPacer`)** (2026-12-22, RTX 3070, 3 interleaved pairs): a chunk more than 4 chunks
  from every focus that already shows a mesh waits until a second after its last build. Repeat builds in one `perf-bench` run: 60,054 of
  116,000 before, 43,656 of 100,000 after (one counted run each). Cave with water flowing: -0.06 +-0.05 ms (-3.5%), `chunkApply` 0.074 to
  0.036 ms. Flying and settled: no change. The price: water and lava more than 64 blocks away update once a second.

- **One index buffer for every pooled mesh (F80)** (2026-12-22, RTX 3070, 3 interleaved pairs): every mesh is quads in order, so the pools
  upload vertices only (128 B a quad instead of 152). `chunkApply` while streaming 0.63 to 0.53 ms, the streaming frame -0.12 +-0.06 ms
  (-3.1%), settled and cave within noise; a sixth of the geometry memory is gone (96 MB per 1 GB of vertices). `QuadIndicesTests` holds
  every block's mesh to the pattern; it caught the one exception, the blended quads that were reordered through their indices.
  - *Trap*: attaching the index buffer by name to a VAO from `glGenVertexArray` fails silently until something binds it. No terrain drew
    and the benchmark read 43% faster. A pass near 0 ms means look at the picture first.

- **No scene copy while no water shows (F67)** (2026-12-22, RTX 3070, arms in one process): water behind a hill passed the frustum test in
  every phase of `perf-bench`, and the copy was 0.086 of `waterPass`'s 0.097 ms GPU: settled frame -0.078 +-0.029 ms, cave GPU -0.080
  +-0.026. It now follows `WaterSight`, so water that comes into view draws its far look (no refraction) for the frames until the query lands.
- *Trap (F65)*: the far LOD must keep the `LEQUAL` depth test. `LESS` dropped the grass overlay of far side faces (brown strips on the
  horizon), which a whole-frame pixel percentage did not show; look at the horizon itself.

- **The bloom chain is skipped while nothing glows (F66)** (2026-12-22, RTX 3070, arms in one process): with no emitter in view
  (`perf-lab/flat`) frame 1.130 -> 1.023 ms (-9.5%, `bloomPass` 0.162 -> 0.058); with one in view no change. The query is last frame's,
  read without waiting, so a halo can start one frame late. *Ruled out*: asking this frame's query (+0.024 ms `bloomPass` when something
  glows, the GPU drains to answer) and waiting for last frame's (+0.13 ms settled).

- **Chunks, then the far LOD, then the sky (F65)** (2026-12-22, RTX 3070, `perf-bench` arms in one process): settled GPU -0.063 +-0.031 ms
  (`lodPass` 0.131 -> 0.084, the sky 0.076 -> 0.049), stream and cave within noise. The old order stays while a chunk fades in; a fading
  LOD region only moves the sky ahead of the LOD, since the far LOD keeps loading regions for a minute after the chunks settle.

- **The occlusion cull tests only the boxes that hold geometry (F62)** (2026-12-22, RTX 3070, `perf-bench` arms in one process): each
  chunk carries the tight bounds of its camera geometry and, per face bucket, a 64-bit mask of the 4^3 boxes of those bounds that hold
  any (`ChunkOccupancy`). Checked by redrawing every command unculled under a strict depth test: 0 samples passed in 9,500 frames of
  `perf-bench` (a deliberately broken mask passed millions). Settled: `worldPass` 1.254 -> 1.160 ms GPU (-7.5%), frame -0.100 +-0.038 ms, for +0.02 ms CPU. *Ruled out*
  with it: splits at 1/16 and 1/4 (no change settled, -0.065 ms `worldPass` in the cave, stream unclear), a third split (+0.08 ms settled).

- **Station draws outside the view are skipped (F75)** (2026-12-22, RTX 3070, `perf-lab/workshop.json`, 1,600 drive shafts, one run each
  side): querns, power parts, piles, kilns, crucibles, casts, stump logs and smithing props test the view first
  (`StationPasses.InView`). Looking away from all of them 605 -> 704 fps (`entityPass` 0.22 -> 0.11 ms CPU, 0.25 -> ~0 GPU), with 400 of
  them ahead 680 -> 789. *Left*: ones in view still draw one by one, and `PowerView` still looks up every part.

- **Smaller main-thread hitches (F70)** (2026-12-22, RTX 3070, `perf-bench`, one run each side; frames counted over the whole 60 s run).
  Streaming 1% low 98 -> 109 fps, worst frame 18.6 -> 12.2 ms; the means did not move.
  - *Unloads*: the scan over the 17,000 loaded chunks and its unloads are spread over frames (`ChunkUnloadScanPerFrame`): frames over
    1 ms 45 -> 12, worst 12.2 -> 3.4 ms.
  - *Random ticks*: each pass is walked a stretch a frame: frames over 1 ms 58 -> 4.
  - *Uploads*: at most 2 ms a frame, but always 4 meshes: frames over 3 ms 22 -> 14. One big mesh can still take longer.
  - *Pool growth*: 32 MB steps. The bench run ends with 2,112 MB committed instead of 2,560 and no long frame at a grow.
  - *Edits on a chunk border*: the up to 4 builds run side by side; *estimated* 1-3 ms saved per such edit, not measured in play.
  - *Autosave*: the explored map is handed over instead of copied; the copy took 9-40 ms with a full map (16,384 tiles, headless). The
    JSON of 200 mobs and 500 drops takes 0.9 ms once warm and stays on the main thread.
  - *First world frames*: the loading screen covers the first 4 and a long frame no longer swallows its fade. The cost itself remains.
  - *Found on the way*: the lantern sweep read chunks cell by cell (worst 8.6 -> 0.15 ms, `ChunkBlocks.IndexOf`), and creating a map
    region texture in flight stalled the driver for 12 ms (regions are now slices made ahead; worst 0.05 ms).

- **A short list for torches, spring steam and lava vents (F64)** (2026-12-22, RTX 3070, `perf-bench` zones, one run each side): the three
  walks went over every renderable chunk each frame to find the few that burn or steam. `ChunkRenderLists.EmitterChunks` holds just those,
  kept in step like the chest list. `fires.torches` 34 -> 0.2 us settled, 69 -> 0.4 streaming, 136 -> 1.8 in caves.

- **LOD regions wait for their rebuild (F63)** (2026-12-22, RTX 3070, one `perf-bench` run each side): water running through the caves near
  spawn changed ~7,200 chunks a run and rebuilt the same few regions over and over. A region real chunks hide now waits until it may show, and
  one that draws is rebuilt at most every 2 s (`LodRebuildHold`): 1,784 -> 662 builds, 61 -> 15 M vertices built and uploaded, `lodBuild`
  10.3 -> 3.4 s of worker time. The frame did not move (settled is GPU-bound). **The bug beside it is fixed too**: regions near spawn reach
  139,000 vertices and the 16-bit stop dropped everything past 65,535 (225 of 1,398 level-0 builds). The wire no longer carries indices
  (protocol 144), the stop is 196,608, and `lodPass` GPU stayed at 0.14 / 0.22 / 0.11 ms.

- **Map scan by what the tile can show (F22)** (2026-12-22, RTX 3070, `perf-bench` zones, one run each side): a meshed chunk below the
  lowest one its column's tile looked into no longer rescans it (`MapTile.LowestChunk`), a scan reads whole chunks instead of cells, the
  nearest due columns are picked without a sort, and sRGB bytes come from a table. `map.scan` 329 -> 136 us a frame streaming (p99 1.03 ->
  0.51 ms), 41 -> 3 in caves; `uiPass` streaming 0.39 -> 0.20 ms. *Left*: columns whose surface chunk really changed; a worker scan would
  take the rest.

- **One pose per mob per frame (F60)** (2026-12-22, RTX 3070, `perf-bench` zones, one run each side): `RigSkeleton` poses a whole rig in one
  pass, the shadow, entity and mirror passes share it, and a mob whose reach misses the view or the sun's box is not posed at all.
  `mobs.gather` 186-195 -> 19 us a frame settled, 168-170 -> 12 streaming, 104-118 -> 14 in caves; `shadow.mobs` 217-262 -> 78,
  197-216 -> 40, 139-146 -> 46. The matrices are bit for bit those of `RigPose.PartMatrix` (`RigSkeletonTests`). *Left*: most of
  `shadow.mobs` is now the draws themselves.

- **The LOD cover pass goes idle (F59)** (2026-12-22, RTX 3070, `perf-bench` zones, one run each side): each cause marks the regions it
  reaches instead of one version restarting the whole pass. `lod.cover` 177 -> 0.4 us a frame settled, 336 -> 28 streaming, 213 -> 1 in
  caves; the `lod` row 0.19 -> 0.01, 0.40 -> under 0.08 and 0.25 -> 0.04 ms. Checked by a test that mixes 400 region, fade, camera and
  chunk changes and compares every group with the three rules.

- **Flat chunk culling (F12, F61)** (2026-12-22, RTX 3070, 1280x720, High, one `perf-bench` run each side): the camera, shadow and mirror
  passes test a flat table eight chunks at a time (`ChunkCullTable`), and the cave-cull walk reads one array (`MeshedChunkWindow`).

  | zone (us a frame) | settled | streaming | caves |
  |---|---|---|---|
  | `world.walk` | 525 -> 76 | 712 -> 108 | 1076 -> 120 |
  | `shadow.walk` | 215 -> 55 | 381 -> 106 | 327 -> 45 |
  | `caves.walk` | 0 | 585 -> 103 (p99 4.0 -> 0.7 ms) | 11 -> 1 |

  The frame: caves 256 -> 507 fps, streaming 168 -> 229 (1% low 51 -> 88), settled 348 -> 352 (CPU 2.25 -> 1.47 ms, now GPU-bound in 99% of
  the frames). Left in `worldPass`: the command fill (0.11, 0.15, 0.21 ms) and the sort (0.03-0.07).

- **ReadyToRun releases (F77)** (2026-12-21, RTX 3070, self-contained .NET 9 publishes, 3 interleaved pairs): `release.yml` publishes with
  `-p:PublishReadyToRun=true`. While a world loads, seconds 3-7 went 9.2 -> 7.2 ms a frame (-2.0 +-1.6) and seconds 7-11 10.9 -> 8.0
  (-2.9 +-0.9); the worst first frame 84-88 -> 30 ms; the streaming flight ~30 s in still gained (130 -> 169 fps, 2 pairs). Settled and
  caves: no consistent difference. The folder grows 144 -> 155 MB. `RingFillProbe` with the precompiled game assembly: same hash
  (40D2A71A7388816B) with and without re-JIT, and half the cold wall time (12.2 -> 5.6 s). Local `dotnet run` builds do not get this.

- **Lantern sweep over the sweep index only (F57)** (2026-12-22, RTX 3070, 1280x720, one `perf-bench` run against the 2026-12-21 audit):
  `LanternManager.StockUnclaimed` walks `ChunkMap.Swept` (lanterns are swept ids now) instead of all 17,000 chunks. `lanterns.sweep` p50 fell
  from 2.1 to 0.013 ms at rest and from 5.0-5.4 to 0.07 ms streaming, once a second; the 18-26 ms `entities` spikes it caused are gone.

- **A client relights only for swaps that change light: F35 (2026-12-21, branch perf-f35)**.
  `ClientMirror.ApplyNetworkBlockChanges` ran the light-radius `Chunk.RemeshAfterBatchEdit` on every chunk a server
  cell batch touched, so settling water or a crop farm rebuilt up to 27 chunks per touched chunk on every client. It
  now writes through its own `ChunkCellCache` (the singleplayer rule): the touched chunks always, the light reach only
  for a swap `ChangesLightOrShadow` flags. Measured with the loopback
  `ClientIntentFlowTests.AClientRelightsOnlyForASwapThatChangesLight` (a dam broken in the spawn pocket, chunks a
  batch turned from clean to dirty, dev desktop shared with other sessions): water flow 146 batches dirtied 849
  chunks (797 outside the touched ones) -> 169 and 156 batches dirtied 59 and 51 (0 outside); lava is unchanged at
  11 batches dirtying 297 chunks, ~284 outside the touched ones. Once settled every mesh round the pocket equals a
  fresh build. No frame-time A/B: the `perf-explore-*` scenarios are singleplayer and never reach `ClientMirror`,
  and there is no multiplayer scenario.

- **Audio and ambience threads (G15, 2026-12-21, branch perf-g15)**. One `AudioPump` thread now refills every
  `AudioOutput` (it was three threads each polling every `OutputPollMilliseconds`), and `WorldAmbience` starts the
  ambience .mp3 decode only once the first world's `WorldLoadGate` sphere has meshed, publishing each clip as it is
  decoded (day and night in turn). Six interleaved pairs on the dev desktop (shared with other sessions), a 45 s
  hover at spawn (`settle`: creative, fly, teleport to (0.5,75.5,0.5)), `// TEMP-DIAG` `GetThreadTimes` on the audio
  threads and `VOXEL_TRACE` zones: audio thread CPU 42.6/16.0/19.1/14.4/18.0/14.1 -> 13.7/5.9/5.9/10.5/13.7/10.9 ms per
  second (the entry's "~5% of a core each" did not reproduce: about 0.5% each before). The decode is 10-19 s of one
  thread-pool worker either way; it started 2-5 s before the first mesh build and now starts 0.9-3.0 s after it, so it
  still overlaps the rest of the streaming burst. Mesh pool, first 15 s from the first build: time to 3,000 builds
  3.63/7.29/5.85/4.10/3.73/3.39 -> 2.84/6.49/5.05/5.23/3.58/3.17 s, builds in 15 s 13.5k/14.3k/12.6k/16.9k/25.4k/27.7k
  -> 19.0k/18.7k/9.9k/17.6k/26.2k/28.4k: within noise. The first ambience clip is playable 1.4-2.1 s after the first
  build, against 7.7-14.9 s when the whole pool had to finish first (the clip delay itself is unchanged).

- **Irregular rivers and winding lakes (2026-12-19, branch rivers-lakes), cost check only**. `RiverShape` adds five
  noise reads to each river ridge sample and `WindingLakes` a cached site lookup over the 3x3 candidate cells to each
  land height and surface-water sample. `WorldgenCostProbe` Compute per column, interleaved base/new runs on the dev
  desktop, the quieter second pair: all 0.321 -> 0.323 ms cold mean, lakeRiver 0.378 -> 0.362, highland 0.346 -> 0.406,
  greatLake 0.805 -> 0.855 (the first base run was a noisy 0.56). Within the run-to-run noise; no in-game capture.

- **Nearest-first dirty walk (2026-12-12, branch chunk-gaps)**. After a fast flight the dirty set held ~9,000
  entries and `ProcessDirtyChunks` read only `MaxDirtyScanPerFrame` (1,024) of them a frame, in hash order, so the
  chunks under the camera were picked at random among the backlog: holes onto the sky for seconds after stopping
  (the user's screenshot). A set larger than the scan cap is now first walked from every focus outward over
  `ChunkGenerationWorker.SortedOffsets` until the start budget has its candidates, and the capped scan then only evicts
  out-of-range entries (see the threading model in `docs/agents/architecture-and-worldgen.md`). Measured with
  `visual-examples/fly-chunk-gaps.json` (160 b/s for 8 s, then stop) and a `// TEMP-DIAG` count of non-uniform chunks
  within 8 chunks of the camera that are not meshed or not faded in, dev desktop: during the flight 186 unmeshed on
  average (max 285) -> 0; at the stop 194 unmeshed -> 0, the last one meshed 3.45 s after the stop -> already meshed,
  last fade done 3.98 s -> 0.0-0.2 s. `chunkDirty` mean during the flight 0.47 -> 0.17 ms (the first cut, which still
  evaluated the 1,024 scanned entries after the walk, cost 0.72 ms). Mesh throughput is unchanged (the whole dirty set
  still drains in ~4 s); only the order changed. Generation never lagged at this speed (0 missing chunks).

- **Hi-Z sub-boxes (F51, 2026-12-05, branch perf-cull)**. F9's cull tested each chunk's whole grown box, whose
  screen rect is far larger than the chunk's geometry, so a chunk half behind a ridge and half off screen (or behind
  another ridge) was kept. `hiz-cull-compute.glsl` (twin `HizOcclusion.IsBoxOccluded`) now cuts the box into
  `PostProcessConfig.ChunkOcclusionSubBoxes` cubed sub-boxes and culls the command when every one is off the frame or
  strictly behind the pyramid over its own rect (see "Opaque occlusion cull" in `docs/agents/meshing-and-chunks.md`).
  Exact: every fragment is a point of the box, so of some sub-box; a `// TEMP-DIAG` redrew every culled command
  against the final depth under a samples-passed query, 0 samples in all ~230 checks over perf-lab worldgen and
  perf-fly (~1,800 culled commands each; the same draws with depth `ALWAYS` passed 2.7-4.3 M samples). Measured: T1000,
  `high`, one binary switched by a `// TEMP-DIAG` env var, two interleaved rounds each, medians: perf-lab worldgen
  `worldPass` 10.25/10.23 (1 sub-box) -> 9.61/9.59 (2) -> 9.28/9.30 ms (4), settled GPU 22.2 -> 21.3 ms; perf-fly
  `worldPass` 7.83/7.79 -> 7.44/7.44 -> 7.29/7.30. 8 sub-boxes (512 projections a command) cost ~2 ms more `worldPass`
  in the cull than they saved. Drawn indices at the worldgen pose (an earlier tree, before F36 and F38 landed): 5.01 M (1) -> 4.04 M (2) -> 3.62 M (4).
  Same branch: the selection outline (`SelectionPasses`) reuses its edges and face region while the target's boxes
  stay the same; `selectPass` main-thread allocation 3,968 B a frame -> 0 on most frames (per-section byte counter).
  - **Against F46's third split** (merged in meanwhile; same binary, `// TEMP-DIAG` env vars, two interleaved rounds,
    one disturbed round dropped): `worldPass` worldgen / perf-fly: 3 splits, 1 sub-box (F46) 8.13 / 7.07, 6.81; 3
    splits, 4 sub-boxes 7.38, 7.42 / 6.55, 6.52; 2 splits, 4 sub-boxes 7.27, 7.25 / 6.30, 6.35 ms. The sub-boxes cull
    from the farther pyramid what the quarter split was there for, so `ChunkOcclusionSplits` is back to 1/8, 1/2:
    -0.86 ms worldgen, -0.6 ms perf-fly against F46 alone.

- **Shadow casters nearest the light first (F48, 2026-12-05, branch perf-gpu-profile)**. Both cascades handed their
  chunk casters to the GPU in `ChunkManager.Renderable`'s order; `ShadowPass.SortTowardLight` now orders them by the
  clip depth of each chunk's center in the cascade's view-proj, nearest the sun first. Exact: a depth-only map keeps
  each texel's nearest depth whatever the order. The crowns and roofs then go first and the leaves and ground under
  them fail the early depth test before their alpha-tested atlas fetch (the near cascade is fill-bound: see the
  2026-12-05 table under Measured baselines).
  - **Measured** (Quadro T1000 Max-Q, Release, 1280x720, GPU lock held; `// TEMP-DIAG` `GL_TIMESTAMP` queries around
    the near cascade's chunk casters, sorted and unsorted alternating every frame in one process, ~120 frames a side
    per 5 s window, after the master merge with F38/F43/F44): perf-lab worldgen at High 4.75-5.19 -> 5.12-5.57 ms
    unsorted (-0.36 to -0.41 every window, ~7%), at Medium (F43's cheap sampler) 1.18-1.30 vs 1.38-1.51 (-0.20, ~14%);
    `perf-explore-surface` at High -0.30 to -0.90 in the forest legs, -0.03 to -0.10 in the open. Before the merge the
    same A/B read -0.15 to -0.3 at the pose and up to -0.6 in forests.

- **An opaque-only chunk program (F47, 2026-12-05, branch perf-gpu-profile)**. The opaque chunk, LOD and mirror passes
  drew through the same CHUNK_DRAW world program as the water, whose fragment stage carries the whole water model
  (ripples, refraction, reflection, foam, lava) behind a per-fragment `isWater` test. No fluid quad is ever in those
  meshes (`FluidEmitter` and the LOD water sheets fill the translucent lists; `MeshingTests.NoFluidQuadIsInTheOpaqueMesh`
  and the LOD fluid test lock it), so `RenderManager.OpaqueChunks` (`ChunkWorldProgram`) compiles the source with
  `OPAQUE_ONLY`, where `isWater` is a constant false and the compiler drops those branches; `TranslucentChunks` keeps
  the full shader for water and glass (see "Chunk drawing" in `docs/agents/meshing-and-chunks.md`). **Exactness**: the
  opaque run drawn in one frame into a cleared target by both programs (the full one with the opaque cutoff) and read
  back: 0 of 921,600 pixels differ at the worldgen pose (3 frames), 0-3 color pixels in flight through
  `perf-explore-surface` (4 frames, the glow target identical every time).
  - **Measured** (Quadro T1000 Max-Q, Release, `VOXEL_GRAPHICS=high`, 1280x720, perf-lab worldgen settled, GPU lock
    held, 2 interleaved whole-process pairs, 12 one-second lines each): frame 24.42 / 24.62 -> 23.49 / 23.83 ms,
    `worldPass` GPU 10.53 / 10.57 -> 9.76 / 10.04, `lodPass` 1.37 / 1.37 -> 1.24 / 1.23. Taken before the merge with
    F38's face buckets and F43/F44.

- **A third Hi-Z split (F46, 2026-12-05, branch perf-gpu-profile)**. `PostProcessConfig.ChunkOcclusionSplits` 1/8, 1/2 ->
  1/8, 1/4, 1/2: one more pyramid build and cull (~0.17 ms at 720p) after the first quarter of the front-to-back run.
  Exact (F9's cull is exact for any split). Without the cull the opaque draw at the worldgen pose costs 23.5 ms
  instead of 12.4, so the forests (trees behind trees) leave a lot for a nearer pyramid. **Measured** (T1000 Max-Q,
  Release, High, per-frame round robin of split sets in one process, ~40 frames a side per 5 s window): worldgen pose
  draw + cull 10.4-11.3 -> 9.8-10.6 ms (8 windows, every one lower; median -0.45), `perf-explore-surface` forest legs
  -0.4 to -1.0 ms, its on-foot and open legs +0.0 to +0.17 (the extra build). Four or five splits gained no more than
  three and cost 0.17 ms each; 1/16, 1/8, 1/2 matched 1/8, 1/4, 1/2 at the pose but not in the forest. Back to two
  splits since F51: with the sub-boxes the third costs more than it saves.

- **Fire point lights culled to the view (F45, 2026-12-05, branch perf-gpu-profile)**. Every world fragment (opaque,
  LOD, translucent, entity, mirror) loops over the uploaded point lights, and `FireLightSelection` hands the shader the
  eight nearest fires whatever their distance: at the perf-lab worldgen pose and through `perf-explore-surface` eight
  outpost lanterns were uploaded on almost every frame. A fire light reaches `FireLightRange` (8) blocks, past which its
  range window is exactly 0, so `PointLightCull` (called by `FrameLighting.CullPointLights` with the camera's frustum,
  and with the mirror's around the water mirror) now drops each fire whose reach box misses the view frustum and the
  eye's surroundings. Exact: a dropped light's every term was `color * (att * 0)`; `PointLightCullTests` samples GL's
  clip volume of random views and asserts no dropped light reaches a drawable point. Filmed at a night goblin camp
  with the fire just inside either screen edge: the glow is unchanged.
  - **Measured** (Quadro T1000 Max-Q, Release, `VOXEL_GRAPHICS=high`, perf-lab worldgen settled, 2 interleaved
    whole-process pairs): frame 27.55 / 27.01 -> 24.92 / 24.86 ms, `worldPass` GPU 12.75 / 12.73 -> 11.05 / 10.99,
    `lodPass` 1.57 / 1.48 -> 1.15 / 1.26. In-process (a temporary per-frame toggle, ~100 frames a side per 5 s, 6
    windows): opaque draw 12.08-12.40 -> 10.42-10.74 ms. Through `perf-explore-surface` the lights cost the opaque
    draw 0.4-2.3 ms a window (a temporary `nolights` mode).

- **No anisotropy in the shadow casters' leaf alpha test below High Shadow Quality (F43, 2026-12-05, branch
  perf-gl-driver)**. The near cascade's chunk casters alpha-test the block atlas, whose sampler is 8x anisotropic
  (`LightingConfig.AtlasAnisotropy`); seen from the sun most faces are grazing, so every leaf and fringe texel took the
  costly anisotropic path. Below High, `ShadowPass` now binds its own sampler on unit 0 around the chunk caster draws:
  the atlas's filtering (`NearestMipmapLinear`, `Nearest` magnification) without anisotropy. Not exact, hence behind
  the option (`ShadowQualities.AnisotropicCasters`; the Medium preset gets it).
  - **Measured** (Quadro T1000 Max-Q, driver 597.06, Release, 1280x720, the perf-lab worldgen pose hovering at
    (0.5, 110, 0.5), `VOXEL_TIME` 147, High preset otherwise, GPU lock held, two interleaved rounds, median of 15
    one-second lines each): `shadowNear` GPU 6.60/6.42 -> 4.12/4.14 ms, frame 26.43/26.24 -> 23.82/23.94 ms (-9%);
    every other pass within 0.1 ms. The same sampler with `NearestMipmapNearest` measured the same (4.17/4.17), so the
    mip blend costs nothing; the anisotropy is the whole cost.
    Through the option in the final code (High against `shadowquality=1`, two rounds): `shadowNear` 6.44/6.45 ->
    4.12/4.12 ms.
  - **Pixels**: the near map drawn both ways in one frame and read back (12 samples): 8.6-10.8% of the ~2.8 M covered
    texels hold a different depth (inside canopies a hole now opens or closes onto the leaf or ground behind it), but
    only 90-490 texels (<0.02%) flip between covered and uncovered, so the outline of every shadow is unchanged and the
    speckle inside leaf shadows moves.

- **Render Scale, with Auto (F44, 2026-12-05, branch perf-gl-driver)**. A graphics option (Graphics tab, Quality
  section; every preset keeps 100%) that renders every world and screen pass at 50-100% of the window and stretches the
  post pass's image over it with contrast-adaptive sharpening before the HUD, which stays at the window's size (see
  "Render scale" in `docs/agents/rendering.md`). Auto (`AutoRenderScale`) steers the scale from the GPU's own summed
  pass time against the frame budget (the Max FPS cap, else 60 fps).
  - **Measured** (same machine and pose as F43, at High with the window at 1280x720, perf-lab `-Repeat 2`, lock held,
    settled phase): frame 26.64 ms at 100% -> 23.41 at 70% -> 19.97 at 50% (-12% and -25%; one disturbed 50% round
    excluded, the streaming phase agrees: 26.19 -> 23.10 -> 20.04). By pass at 100 / 70 / 50%: `worldPass` 12.1-12.5 /
    10.3-10.5 / 7.7-7.8, `postPass` (upscale included) 0.97 / 0.62 / 0.40, `aoPass` 0.50 / 0.26 / 0.14, `bloomPass`
    0.48 / 0.29 / 0.20; `shadowNear`, `shadowFar` and `lodPass` do not move. So at 720p about 6 of `worldPass`'s 12 ms
    are per pixel; at 1080p the per-pixel share, and the lever, are 2.25x larger.
  - **Sharpening**: at CAS sharpness 0.5 the 70% image showed dark speckle over the grass slopes (the texture's dark
    pixels lifted at every other screen pixel); at 0, CAS's lightest setting, it is gone and the image stays crisp,
    so `PostProcessConfig.UpscaleSharpness` ships at 0.

- **Face buckets (F38, 2026-12-05, branch perf-mesh-weight)**. The camera pass culls back faces, but only after the
  vertex stage: every chunk off to one side of the eye on an axis still shaded that axis's far-side faces. The greedy
  pass already emits the solid part one face direction after the other, so the build records the six bucket ends and
  the camera and the mirror draw only the buckets that may face their eye (at most four index runs a chunk; see "Face
  buckets" in `docs/agents/meshing-and-chunks.md`). Exact (the left-out faces drew no pixel; a pixel diff of five
  views against the switch off showed only leaf sway, wildlife and the streaming horizon). Measured: perf-lab worldgen,
  `high`, two interleaved rounds against a `// TEMP-DIAG` switch, settled GPU 23.19 -> 22.62 ms (`worldPass` 10.74 ->
  10.28, `reflect` idle at that pose), spread under 0.1 ms.

- **Thin wood wall merge (F37, 2026-12-05, branch perf-mesh-weight)**. A thin tree-wood cell drew its node's four
  sides plus four walls per tube, so a straight limb or thin trunk segment was 12 side quads where 4 coplanar ones
  show the same pixels: a full-width tube's walls lie in the node face's plane. `TreeWoodEmitter.MergeWalls` stretches
  the node face over them (one in-plane axis, so the result stays a rectangle) when the face's light is linear
  (`FaceLight.IsLinear`; the cropped UVs are a function of position, so they match anyway). Exact but for the light's
  byte rounding at the vanished inner corners. Measured with the headless composition probe (three generated sites,
  camera indices): forest (0, 0) 2.19 -> 2.11 M (-3.5%; bark side quads 293 k -> 219 k indices), snowy taiga
  (-900, 700) 1.12 -> 1.10 M (-2.1%), the nearly treeless (400, -300) unchanged. Too small to separate from GPU noise; it shrinks
  the vertex and index uploads by the same share.

- **Lighter High preset: fringe to 64 blocks (F76), leaf shadows without anisotropy (F58)** (2026-12-21, RTX 3070, 1280x720, one run
  of in-process arms against the old High). Ultra keeps both as they were, through a new Ultra shadow quality.
  - **Measured**, settled: `shadowNear` GPU 0.69 -> 0.36 ms (-0.33 +-0.01) and `worldPass` 1.35 -> 1.24 (-0.11 +-0.04) with both; fringe
    alone -0.15 and -0.09, the sampler alone -0.21 of `shadowNear`. The GPU sum fell 0.35 +-0.23 ms (10%); the whole frame -0.41 +-0.55, not
    resolved. Streaming `shadowNear` -0.33 +-0.08; caves unchanged. Fringe to 32 blocks measured -0.48 +-0.12 ms on the frame.
  - **Look**: no visible difference on the ground or along the treetops; from above, crowns past 64 blocks are flatter with faint
    layering. Leaf shadow outlines match, the dapples inside move.

- **Leaf Fringe Distance (F36, 2026-12-05, branch perf-mesh-weight)**. A `// TEMP-DIAG` count of the indices each chunk
  pass submits (before the Hi-Z cull) at the perf-lab worldgen pose (Quadro T1000 Max-Q, Release, `high`): camera 14.3 M
  over 889 chunks, near shadow 5.5 M, far LOD 0.3-0.8 M. A headless composition probe over three generated sites put the
  leaf fringe fins at 34% of a forest site's camera indices (unit cube faces 34%, sub-cell boxes 23%; greedy merges
  above one cell only 2-9% of the axis-aligned indices). Meshing without fins (a temporary switch, fancy cutout leaves
  kept) took the settled frame 26.5 -> 18.2 GPU ms in two interleaved pairs (`worldPass` 12.6 -> 7.8, `shadowNear`
  6.7 -> 4.0, `shadowFar` -1), camera indices 14.3 -> 7.8 M: the fins were 46% of them; the whole fast style reaches 15.0.
  The fins are now the camera range's tail (see "Shadow caster range" in `docs/agents/meshing-and-chunks.md`) and the
  new option draws them only on chunks within 32, 64 or 128 blocks of the eye, or All; the mirror also drops each fin's
  redundant second winding. Measured: perf-lab worldgen, `-Repeat 2`, GPU ms All 25.3, 128 23.6, 64 20.6 (one clean
  round), 32 19.4 (camera indices 14.3 / 10.2 / 8.6 / 8.0 M); in one process (`fringe-distance.json`'s holds, a pose
  facing a forest across 64-128 blocks, 12 s per level, two rounds, spread under 1 ms) All 56.3, 128 39.4, 64 35.8,
  32 35.6 GPU ms (`worldPass` 23.7 / 12.0 / 10.4 / 10.5, `reflect` 15.8 / 12.8 / 12.9 / 12.9; mirror indices 6.6 ->
  4.6 M). The fins that cost are the mid-distance ones a grazing view stacks deep, not the far, tiny ones. High now
  stops them at 128 blocks (the crowns' horizon silhouettes a little blockier side by side), Ultra draws all, Medium and
  Low have fast leaves. Trimming a fin quad to its tile's opaque texels was ruled out by reading the tile (35% opaque,
  scattered over the whole square); the discard is already the fragment shader's first test.

- **Swept-chunk index for the palette sweeps (F21, 2026-12-05)**. `PowerManager.Sweep`, `PipeNetworks.Pipes` and
  `MachineStructures.Update` (about six sweeps a second) walked every loaded chunk's palette; they now walk
  `ChunkMap.Swept`, the chunks that may hold a `BlockType.SweptById` block (power, powered multiblock parts, pipes),
  fed by the storage setter, every raw write and the table's set/remove, and pruned by a sweep that finds none left.
  Exact: the same cells come back (`PaletteSweepTests`, the power/pipe/machine classes).
  - **Measured** (2026-12-05, Quadro T1000 Max-Q laptop, Release, temp headless probe: a 16,428-chunk table of random
    6-id palettes, the old loop and `CellsHolding` interleaved, 8 rounds each). Deterministic: chunks a sweep visits
    16,428 -> 0 with no machine loaded, -> 10 with 10 machine chunks (the index's size). Timings, taken while other
    sessions' builds and tests loaded the machine (so only the order of magnitude counts):
    no machines 6.2-9.0 ms -> 0.006-0.008 ms a sweep; 10 machine chunks 5.2-9.0 -> 0.61-0.91 ms (what is left is the
    cell walk of those 10 chunks). Before this the `ChunkMap.Packed` walk (2026-12-04) had cut the allocation
    134,680 -> 184 B a sweep but not the time.

- **The depth-only shadow caster range (F34, 2026-12-05, branch perf-shadow-mesh)**. The near cascade was
  vertex-bound: at the perf-lab worldgen pose (Quadro T1000 Max-Q, Release, F33 at Medium) `shadowNear` was ~10.5 GPU
  ms for ~216 caster chunks and ~6 M indices a frame, the biggest pass after `worldPass` (~11.2). Every opaque chunk
  mesh now ends in a caster range the cascades draw instead of the camera's quads (see "Shadow caster range" in
  `docs/agents/meshing-and-chunks.md`): solid cube faces merged per face slice ignoring texture, tint, AO and light;
  one side of every two-sided quad pair (fringe fins, cross plants); and solid sub-cell rectangles (tree wood's node
  boxes, tubes and rim shells, snow layers) coalesced across shared edges. Where the surface casters went before
  (headless, three surface sites): fringe fins 46-56% of the indices, tree wood 15-20%, leaf faces 10-14%, snow up to
  9%, the greedy solid faces only 4-8%.
  - **Measured** (in-process A/B flipping the cascades between the old and the new range every profiler line, other
    sessions' games on the same GPU, so only within-run ratios count): near indices 6.1 M -> 4.15 M a frame with the
    first step (cube faces and twins, -32%), 3.9 M -> 2.0 M with the second (tree wood and snow, -47% against the old
    mesh); `shadowNear` GPU median 11.0 -> 8.4 ms, then ~7.4 -> ~5.3 ms in the second run. Headless
    (`MeshBuildCostProbe`, optimized JIT): surface shadow share of the visible indices 68% -> 52%, build time within
    its noise, the opaque pool ~7% larger for the merged quads.
  - **Pixels**: the near map rendered both ways and read back differs in 12-34 of ~2.5 M covered texels (texel centers
    on a cell edge rounded differently by the two triangulations); the whole frame rendered twice in-process with each
    range is bit-identical at the jungle pose and within the re-render noise floor (a re-render of the same range
    differs as much) at a forest, a spruce taiga and the far-shadow pose at a low sun.
  - **Left as is**: the leaves (fringe fins, now one side, ~45% of the remaining surface casters, and the cutout leaf
    faces ~25%) cannot merge: they sway per vertex and alpha-test their own texels. A lower near-map resolution
    would save nothing (the pass is vertex-bound); a smaller near radius would, but is a visible step for a future
    Shadow Quality level, not an exact change.
  - **Ruled out on the way** (each within noise): a front-to-back caster sort along the light and skipping the
    opaque-layer fetch for full cubes. Front-face culling in the depth pass is not pixel-identical (thin and one-sided
    geometry, the normal-offset bias), so not tried.

- **The water mirror only for visible water (F26, 2026-12-03, closed 2026-12-05)**. The mirror's opaque chunk draw was
  ~90% of its cost and geometry-bound (jungle pose, T1000, full-res mirror: 680 chunks / 4.76 M triangles, 19-31 ms),
  and the frustum gate rendered it for water hidden behind trees (the perf-lab jungle pose drew 0 water fragments in
  every frame while the mirror cost 21-34 ms). Fixes 1-2 (`WaterSight`, `ReflectionReuse.StirsMirror`, see "Water
  rendering" in `docs/agents/rendering.md`): the mirror is skipped while the any-samples-passed query around the water
  draw says no water pixel showed, and mobs under `ReflectionStirMinBodyHeight` no longer force refreshes. Interleaved
  pairs: jungle pose 67.6/62.2 -> 54.6/54.4 ms, `reflect` 22-24 -> 0 GPU ms; shore pose within noise (the mirror still
  renders there). The `CopyScene` refraction copy stays on the frustum gate (a stale copy would refract the wrong
  frame). Items 3-5 are under "Ruled out".

- **Mob heart rows built on the GPU (F29, 2026-12-05, branch perf-instancing)**. The rows were already two draws (every
  shell, then every fill), not one per mob as the entry assumed; the cost was the CPU writing 4 `Vertex`es a heart quad
  (up to ten quads a mob) and uploading them twice a frame. Now the CPU writes each row's center and `HeartFills` (8
  floats a mob) into an SSBO and `entity-heartrow-vertex.glsl` builds the quads from the vertex id, the same quad math
  term for term, shells then fills in one draw on a two-slice sprite (shell, full heart).
  - **Measured, deterministic**: upload at 300 mobs ~384 KB -> 9.6 KB a frame, 2 draws -> 1, 12,000 CPU vertex writes
    -> 2,400 floats. **Contaminated** (same busy machine and A/B setup as F28, 2 interleaved rounds): `godPass` CPU (where
    the rows draw) at 300 mobs 0.51 / 0.30 -> 0.10 / 0.05 ms, at 50 mobs 0.17 / 0.19 -> 0.06 / 0.02. **Look**: the `mob-looks.json` hit shot's partial hearts match the baseline's.

- **Instanced mob draws (F28, 2026-12-05, branch perf-instancing)**. Every visible mob part, armor shell and held item
  was its own `glDrawElements` with a model + MVP upload (and the look and light uniforms on a change), in the entity
  pass, the water mirror and the near shadow cascade. Now each pass gathers them into an `EntityInstanceBatch` keyed by
  (mesh, unit-0 texture, self-lit) and draws each group with one `glDrawElementsInstancedBaseInstance`; the records
  (model and MVP computed on the CPU exactly as before, light, alpha, hit flash, status tint, champion aura) sit in
  `EntityInstanceRing`, a persistent-mapped SSBO riding `ChunkDrawBatch`'s fence, read under the plain programs'
  `uInstanced` switch (see "Chunk drawing" in `docs/agents/meshing-and-chunks.md`).
  - **Measured, deterministic** (a temporary counter): draw calls at 300 mobs ~3,770 a frame -> 44 (main pass + near
    shadow), each old one with its own model/MVP upload.
  - **Measured, contaminated** (Quadro T1000 Max-Q laptop shared with four other perf sessions running the game and
    tests, so every ms below is noisy; Release, `tools/perf-lab.ps1 -Scenario mobs`, interleaved against master
    69b2cf6c, 3 rounds, one round slowed machine-wide left out; the direction held in every kept pair): `entityPass` CPU 3.38 / 3.33 -> 2.12 / 1.85 ms, `shadowNear` CPU 3.31 / 3.22 -> 2.10 / 1.82 ms; at 150 mobs
    `entityPass` 4.19 / 3.57 -> 1.70 / 2.81, `shadowNear` 4.17 / 3.72 -> 1.84 / 2.97. What is left in both rows is
    the CPU posing (`RigMeshes.PartMatrix` down the parent chain) and `LightAt`, not GL.
  - **Look**: verified with `visual-examples/mob-looks.json` before/after (champion auras, burning tint, hit flash, armor
    shells, held items, shadows) and `mob-water-mirror.json`: indistinguishable. Not a pixel hash: mobs move and outfits
    roll on `Random.Shared`, so two runs never frame the same scene.
  - **Kept as found**: a goblin's lit torch is drawn on the goblin's skin texture and the slime casters are alpha-tested
    against the block atlas (both bind what was bound before them); the batch keys preserve both.

- **Shadow Quality: the far cascade's re-render rate (F33, 2026-12-04)**. The cached far map (352 blocks, ~1,100 chunks
  and ~18 M indices a render) re-rendered whenever the sun turned half a far texel, ~5.4 times a second at any frame
  rate, plus on every caster geometry version bump after 4 frames (random ticks bump it every few frames in a settled
  world). The new Graphics option **Shadow Quality** (`GameSettings.ShadowQuality`, `ShadowQualities`, see "Graphics
  presets" in `docs/agents/launch-and-saves.md`) keeps those limits at High (pixel-identical to before), loosens them
  at Medium (2 texels of turn, 120 frames of age, 20 frames before a caster change counts: `FarShadowReuse.Tolerance`)
  and draws no far cascade at Low. The Medium preset now takes Medium.
  - **Measured** (Quadro T1000 Max-Q, Release, perf-lab worldgen pose at VOXEL_TIME=147, in-process A/B cycling
    High/Medium/Low/High one profiler line each, 4 runs): `shadowFar` GPU 3.01 -> 0.95 ms (Medium) -> 0.02 (Low), far
    renders per frame 0.215 -> 0.038 -> 0; `shadowNear` (~10.55) and `worldPass` (~11.3) unchanged across modes.
    Flat/void lab (`tools/perf-lab.ps1 -Graphics 'high;high,shadowquality=1;high,shadowquality=0' -Repeat 3`):
    identical at every level (medians of 3: flat 4.9 ms frame / 4.45 GPU, `shadowFar` <= 0.04; void 2.72 / 2.26), as
    expected with almost no far casters: the win is the generated world's, where the far box holds real terrain.
  - **Look**: Medium is indistinguishable in a still shot; far shadows step about once a second instead of creeping. Low
    ends shadows at the near box's edge (`ShadowCascade.NeverSampled` makes the far lookup's fade 0, no shader change).
  - **Tried and dropped**: an exact far caster watch (a signature over the far box's caster chunks instead of the global
    pool version) saved only ~5% of far renders at 0.36 ms CPU a check; random ticks really do change far casters.
  - **Replaced 2027-01-01 (branch smooth-light)**: the stale map's steps were visible (every far shadow jumped in one frame,
    about once a second at Medium, oftener with every caster change). `FarShadowMaps` now blends between two maps while a third
    is drawn a share of its casters a frame, one every 0.5 s at Medium and 0.25 s at High; `FarShadowReuse` and its tolerances are
    gone. Settled at (0.5, 110, 0.5), 1920x1061, T1000, Medium preset, both qualities as arms of one process, before one
    healthy run (a second was lost to a starved machine) and after two: `shadowFar` GPU mean 0.27 -> 0.27 ms at Medium and
    1.14 -> 0.46-0.53 at High, its p99 5.06 -> 1.2 and 5.81 -> 1.5-1.8, its worst frame 6.3 -> 1.5 at Medium. `worldPass`
    (one more far tap past the near box) 8.66 -> 8.2-8.6, within noise. Two more 2048x2048 depth maps: about 32 MB of GPU memory.

- **One host scan for the vein ores (G14, 2026-12-21, branch perf-g14)**. Malachite, coal, hematite, tin and the
  four `LayeredOres` each scanned all 4,096 cells for hosts. `OreVeins` now runs them over one `OreHostScan`: per
  lattice cell, which rows hold stone and which sandstone (one 16-wide `Vector256` compare per z row), each deposit
  building its mask from that and its Y band, and the cells a deposit wrote in rescanned, so every mask equals the
  one its own scan built and the same lattice points are sampled. `OreVeinsTests` checks the pass against each
  deposit's own `Stamp` in order on real chunks of three seeds (it catches a mask two rows short); `RingFillProbe`
  hashes unchanged (surface B019A9110C2BE3FA, depth 5 AF4635A9CE1E8A1D). A first scalar scan cost 10-18 us, more
  than the ~8 us of one old scan, and saved little; the vector scan costs 1-6 us (`Stage.OreHosts`).
  - **Measured** (dev desktop shared with other perf sessions, Release, `WorldgenCostProbe` `ChunkFillCostPerStage`,
    `DOTNET_TieredCompilation=0`, 4 interleaved pairs against d7d23117): the ore stages (OreHosts through
    LayeredOres) warm mean of means surface 0.082 -> 0.073 ms, deepStone 0.151 -> 0.144, caveHeavy 0.119 -> 0.104,
    seaFloor 0.080 -> 0.058, above 0.016 -> 0.004; cold 0.095 -> 0.085, 0.176 -> 0.147, 0.133 -> 0.118,
    0.092 -> 0.070, 0.017 -> 0.008. Single pairs overlap on surface and deepStone, where the noise sampling, not the
    scan, dominates. The whole-chunk medians moved within noise (~0.01-0.02 ms of 0.3-0.8 ms); the ring probe's
    single-rep wall/CPU swung by seconds either way on the shared machine and is not claimed.

- **Batched AVX2 noise for the ore lattice stamps (G18, 2026-12-04, branch perf-worldgen)**. Every ore and pocket
  stamp (`OreNoiseLattice`) sampled up to 17^3 lattice points one scalar `FastNoiseLite.GetNoise` at a time (~90 ns
  a point single-octave, ~195 ns for the gravel's 2-octave FBm). `Core/OpenSimplex2Batch` evaluates eight points per
  call with AVX2, bit for bit the scalar code (`OpenSimplex2BatchTests`: 4,099 points over five seed/frequency/octave
  sets, every lane and the scalar tail); the stamp now marks the corners its host cells need and samples them in
  batches. The sampled profile's `ZeroMemoryInternal` under `StampHostCells` (G14) was safe-point bias, as G14 said:
  the time was the noise.
  - **Measured** (RTX 3070 machine shared with four other perf sessions, Release, interleaved against d05e0cab):
    microbenchmark 84-93 -> 16-26 ns a point single-octave, 189-196 -> 35-38 ns FBm (`DOTNET_TieredCompilation=0`).
    `WorldgenCostProbe` deepStone warm (2 pairs, tiered off): GravelPockets 0.19-0.20 -> 0.10 ms, Tin 0.11 -> 0.06,
    Malachite 0.10-0.12 -> 0.06, Coal 0.10 -> 0.06, Hematite 0.08 -> 0.04; whole chunk median 1.55-1.64 -> 1.21-1.27
    ms. `RingFillProbe` (3 pairs, reps 1-2): process CPU mean 6.6 -> 5.9 s, wall mean 4.2 -> 3.3 s; hash unchanged
    (8453624C17C74B8B).
  - **Cave lattices too** (same day): `NoiseCaves.SampleLattice` (125 points x 9-11 channels a chunk) samples one
    batched call per channel. `WorldgenCostProbe` NoiseCaves stage warm medians, 3 interleaved pairs against 361b627b
    (tiered off): surface 0.27 -> 0.21 ms, deepStone 0.39 -> 0.36, caveHeavy 0.44 -> 0.41, seaFloor 0.13 -> 0.09,
    echoCave 0.45 -> 0.35, deepBand 0.55 -> 0.54 (mean of pairs; single pairs overlap). Ring hash unchanged; the ring
    wall/CPU moved within noise. The point queries stay scalar; `NoiseCaves.CarveBlocks`' per-cell work, not its
    sampling, is the cave stage's remaining cost (see the Open item).

- **Long serial builds: outpost plans no longer block the ring (G20, 2026-12-05, branch perf-carve)**. A `// TEMP-DIAG`
  count over `RingFillProbe` (radius 8, 4 threads, warm JIT) put ~5 s of the 4 workers' ~11 s in waits on peer builds,
  4.9 s of it on the 4 outpost plans (~420 ms each: ~20 probe chunks a plan at ~20 ms, 68% of that in the Trees stage
  building cold tree batches for chunks far under the ground). Two exact gates:
  - **The tree stamp has a write band** (`TreeGenerator.WriteBand` over `ChunkTerrainFill.NeighborhoodHeights`' min
    and max: a tree's cells lie within `ReachDown` under and `ReachUp` over its base, one over a ground height in the
    neighborhood), so a chunk under the neighborhood's lowest ground never asks for the tree batches round it. With it
    alone the 4 plans took 0.71 s instead of 1.7 s and their waits 1.6 s instead of 4.9 s; the batch builds move to the
    surface chunks that need them.
  - **Only a chunk in an outpost's `GalleryBand` reads its plan** (`OutpostSites.Prepare` and `OutpostStamp.Stamp`), so
    the surface ring builds no outpost plan at all (4 -> 0, probe chunks 262 -> 180).
  - **Measured** (i7-10750H laptop shared with other perf sessions running tests and the game, so wall and CPU times are
    contaminated; `RingFillProbe` default tiering, 3 interleaved pairs against b19b02c4, reps 2): allocations 200.9 ->
    170.4 MB and gen0 30-31 -> 26-27 on the surface rings, 262.0 -> 184.8 MB and gen0 41-42 -> 31 on a deep ring
    (`VOXEL_RING_DEPTH=10`, new knob); both hashes unchanged (8453624C17C74B8B, 4741E9C74D16C8D1). Wall (warm rep)
    surface 5.5/4.1/3.8 -> 3.3/5.3/2.3 s, deep 8.3/5.9/9.1 -> 6.6/8.1/4.6 s: within the machine's noise.
  - **Left**: the ring's waits are now on the surface tree batches (G17's shared builds, ~3 s of thread time a warm
    ring); a deep chunk inside a gallery band still waits for its outpost's plan, and `CaveLavaLakes.Plan` (9 plans,
    ~0.45 s, ~3 ms a probe chunk) was not a measurable wait (single-flighted `Lazy`, ~0 ms waited).

- **Noise cave carving per slice (G19, 2026-12-05, branch perf-carve)**. `NoiseCaves.CarveBlocks` walks the chunk one z
  slice at a time and blends each sampled channel along z and then y once per slice (5x5 z-blends and 5x16 y-blends a
  channel), so a cell does only the last blend along x instead of seven blends a channel; the depth-only ramps (surface
  fade, cheese and pocket thresholds, cavern scale) are tables indexed by the cell's whole depth, flat past their end
  edge. Same float operations in the same order, so the carve is bit-identical. `DesertCaves.InPocket` remembers the
  last site per thread (a chunk lies inside one 96x64x96 site cell), which skips the shared cache lookup per desert cell.
  - **Measured** (i7-10750H laptop shared with four other sessions, Release, `DOTNET_TieredCompilation=0`): a temporary
    carve probe (490 all-stone chunks from 7 depths under 49 columns with their real cave maps, plus forced desert,
    jungle and crystal maps), 3 interleaved pairs against 69b2cf6c: plain chunks 0.50/0.31/0.42 -> 0.30/0.19/0.24 ms,
    crystal 0.59/0.34/0.48 -> 0.28/0.17/0.22, jungle 0.38/0.22/0.30 -> 0.20/0.12/0.16; carved-output hash identical
    (E5F6D2E7B988C583). The desert memo alone, toggled in one process (10 alternating rounds over the desert cases):
    median 0.51 -> 0.38 ms a chunk. `WorldgenCostProbe` NoiseCaves warm medians, 3 pairs: surface 0.38/0.33/0.34 ->
    0.15/0.17/0.19 ms, deepStone 0.64/0.36/0.65 -> 0.27/0.26/0.31, caveHeavy 0.48/0.35/0.72 -> 0.31/0.21/0.33 (before the
    desert memo); echoCave
    and deepBand within noise (desert cells there are dominated by `InPocket`'s wall detail: one `Atan2` and three `Sin`
    a cell under a live site). `RingFillProbe` hash unchanged (8453624C17C74B8B); its wall time moved within noise.

- **Workers share worldgen cache misses (G17, 2026-12-04, branch perf-worldgen)**. A sampled profile of
  `perf-explore-surface` (`dotnet-trace`, RTX 3070 machine shared with four other perf sessions) had the 4 chunkGen
  threads busy 99% of the flight, and a `// TEMP-DIAG` count on `GenerationalCache` over the new `RingFillProbe` (two
  radius-8 spheres, 4,218 chunks, cold caches, 4 threads) showed most misses built more than once at the same time:
  outpost plans 12 of 16 (each ~1.7 s: its `CaveTerrainProbe` generates the chunks its galleries cross), tree batches
  117 of 187, worm cells 173 of 337, columns 2,110 of 3,842, tree shapes 1,476 of 2,453. Joined threads now wait for
  a peer's build (`SharedCacheBuilds`, point 12 of the cache doc); the main thread never joins.
  - **Measured** (`RingFillProbe`, 3 interleaved pairs, same binary, `VOXEL_RING_SHARED=0/1`): process CPU 12.2-14.5
    -> 5.3-7.3 s, allocations 518-589 -> 200.6 MB, gen0 GCs 82-98 -> 30, wall 3.6-5.3 vs 2.8-6.2 s (unchanged: the
    waiters now wait out the long builds the duplicates used to run in parallel); output hash identical
    (8453624C17C74B8B). In game (`perf-explore-surface`, 3 interleaved pairs against 21e6deea, GPU shared with
    the other sessions, so the fps is noisy): mean frame 88.5/64.2/65.8 -> 54.8/53.5/52.3 ms, chunks generated during
    the flight 93k/131k/185k -> 192k/206k/154k, summed GC pause 18.2/8.3/12.6 -> 4.2/3.2/10.7 s.
  - **Left**: the long builds now serialize the workers that need them (an outpost plan's probe chunks are deep, cave-
    and ore-heavy fills at 2-3 ms each warm, ~22 ms in the cold ring); see G20.

- **Mesh lists by size class (F11, 2026-12-04)**. A chunk build fills a pooled scratch pair and copies it into a pooled
  list of its size class (4096 to 65536 vertices, `MeshBufferPool.TakeBuilt`); a dense chunk used to grow a rented 4096
  list on the large object heap and have it dropped on return. The LOD pool keeps 3 classes.
  - **Measured** (Quadro T1000 Max-Q, Release, a 60 s surface run with `// TEMP-DIAG` byte counters around every mesh
    build, one run after against two before): mesh builds 2488 MB over 18.5k builds (134 KB each; builds of 256 KB or
    more were 93% of it) -> 198 MB over 17.1k (11.6 KB each); gen2 collections 34-38 -> 15 a run; the whole process
    5.4 -> 3.5 GB allocated. The extra copy is one memcpy of the finished mesh.
  - **Trap**: the scratch and class rents took the pool lock a few more times a build (fixed by G12's per-thread shelves).

- **The far scanner's sky band (2026-12-04)**. `SkyIslands.CollectIslands` remembers its last 8 boxes per thread (the 13
  sky-band chunks of a column asked for the same boxes; `VisitIslands` was 43% of the scanner), and `LodCellRules.Halve`
  answers an 8-equal solid or clear group without the member counts.
  - **Measured** (`LodScanCostProbe`, `DOTNET_TieredCompilation=0`, T1000 Max-Q laptop, 3 interleaved pairs against
    21e6deea): 43.3/47.9/47.8 -> 25.2/25.1/23.3 ms a column (-47%), cell hash 9809EDD2AC947116 in every run (exact).

- **Chunk and LOD uploads in 64 KB pieces (F32, 2026-12-05)**. `ChunkGeometryPool.Upload` writes a mesh in
  `glNamedBufferSubData` calls of at most `UploadPieceBytes` (64 KB), the same bytes at the same offsets.
  - **Measured** (Quadro T1000 Max-Q, driver 597.06, Release, `perf-explore-surface` at `high`, no other game or test
    running; temporary counters around the writes): one call per buffer wrote the opaque pool at 0.38-0.44 GB/s
    (226-258 us a call, ~100 KB each; 14.0-15.7 s of a run's main thread) and the LOD pool at 0.17 GB/s (375 KB
    each, 6.8 s), while the translucent pool's ~16 KB writes ran at 6 GB/s; at `low` the opaque writes ran at
    1.75 GB/s, so the driver was waiting on the GPU for the big ones. Plain storage was as slow (0.35 GB/s), so not
    F30's sparse buffers. In 64 KB pieces: opaque 7.19 GB/s (0.87 s a run), LOD 7.12 GB/s (0.16 s). The profiler
    rows, 2 runs against 2 (interleaved with the counters' runs): `chunkApply` avg 4.18 / 5.30 -> 0.25 / 0.29 ms, worst
    122 / 156 -> 5.9 ms; `lod` avg 2.05 -> 0.46 / 0.48 ms, worst 55 -> 7 ms. The mean frame barely moved
    (22.2 / 23.2 -> 20.2 / 23.2 ms): the T1000 is GPU-bound and the `lighting` fence wait grew by what the uploads
    gave back, so the win is the main thread's, for a CPU-bound machine and for the streaming hitches. Exact: the
    `worldgen` lab view differs from the build before only in sway, mobs and the overlay's numbers.
  - **Trap**: unlike F27's staging ring, which only moved the LOD's wait into its fences, this takes the wait away;
    the threshold is this driver's (64 KB and 16 KB writes were both fast), so re-measure on another vendor before
    raising it.

- **Sparse geometry pools grow in place (F30, 2026-12-05)**. Where the driver has `GL_ARB_sparse_buffer` (the T1000
  has it) each `ChunkGeometryPool` reserves 4x its starting size of address space and commits pages as it fills, a
  quarter of the start per grow (256 MB of opaque vertices on a 4 GB card): no second buffer, no `CopyBufferSubData`, no
  VAO rebind. Without the extension, or past the reservation, it still doubles by copying.
  - **Measured** (Quadro T1000 Max-Q 4 GB, driver 597.06, Release, `perf-explore-surface` at `high`; other sessions'
    builds and tests running, so only second-scale frames are read): the copy doubling 1 -> 2 GB, which the sprint leg
    reached on its own in 4 of 10 copy-mode runs, cost one frame of `chunkApply` 7558 / 4078 / 1315 / 684 ms; forced
    at 25 s in 3 runs it cost 2443 / 2289 ms of `chunkApply`, and in the third a 6.7 s frame (1786 ms `chunkApply` plus
    4721 ms of the next fence wait in `lighting`, the F30 report's 6.5 s). A sparse step forced at the same point
    (2 runs, interleaved): worst `chunkApply` 116 / 470 ms (the commit plus a `glFinish`, timed alone: 115 / 179 ms), no
    later spike. Committing a whole 1 GB at once (2 runs) cost 354 / 475 ms, and once a 2 s GPU wait two seconds later,
    which is why the step is a quarter. Drawing from the sparse buffers costs nothing measurable: the `worldgen` lab
    settled row, 2026-12-05, `worldPass` GPU 12.21 / 11.54 ms sparse against 12.28 / 11.68 / 11.45 / 11.36 copy (two
    other sparse rounds overlapped another session's game and read 18-28 ms; the process watch caught one).
  - **Trap**: a forced test must ask for the mode's real grow (`Grow(1)`): forcing a doubling-sized commit measures a
    1 GB commit nobody makes.

- **Sky island column shapes kept per chunk column (G16, 2026-12-05)**. Split with temporary counters
  (`LodScanCostProbe`, `DOTNET_TieredCompilation=0`, T1000 Max-Q laptop, quiet machine), a scanned column was 69% its
  ground band (worldgen fills: the cave carving and stamps of G19/G20) and 30% its 13 sky-band chunks, 92% of which
  come back all air; fills were 93% of the column, `LodChunkCells.FromBlocks` 3%. A warm sky chunk was 76% the island
  stamp, and the islands it collects are mostly landmasses (936 of 1430) that it asked for 256 column shapes in every
  chunk, reached or not. The stamp now keeps them per thread for the last chunk column (`SkyColumnShapes`); culling
  ordinary islands by their `Floor`/`Ceiling` first was tried and measured nothing (their outline test is cheap).
  - **Measured** (3 interleaved pairs, same build, memo switched by a temporary variable): a warm sky chunk 88-94 ->
    47 us (island stamp 126-134 -> 48-49 ms over 1872 chunks); the scanner's sky band 466-476 -> 392-403 ms over 144
    columns (-16%), about 0.5 ms of a 10.7 ms column; cell hash 9809EDD2AC947116 in every run (exact).
  - **Left**: the ground band (see G19, G20) and `RuinPlacement.StampSky` (now 37% of a warm sky chunk). The column
    cost on this date read 10.6-11.1 ms, not 23-25 (the worldgen wave's gains since, or a quieter machine).

- **The chunk dirty set off the workers' locks (2026-12-04)**. `ChunkMeshScheduler`'s dirty set is a main-thread
  `HashSet` fed by a lock-free inbox; the `ConcurrentDictionary` it replaces had `ProcessDirtyChunks` in
  `Monitor.Enter_Slowpath` for about half its time (sampled), behind the generation workers' marks.
  - **Measured** (T1000 Max-Q, Release, `perf-explore-surface` at `high`, 2026-12-05, 3 interleaved pairs against the
    change reverted on 69b2cf6c, no other game running but other sessions' builds and tests were; the third "after" run
    was stopped for low memory at 73 of ~106 profiler lines, so pair 3 compares the same 73 lines): `chunkDirty` avg
    1.64/1.08/1.68 -> 0.96/1.07/1.42 ms (mean -22%), worst 105/36/36 -> 66/38/77 ms (no consistent change). The first
    single pair's 3.49 -> 1.17 avg and 747 -> 64 worst did not reproduce: a small average cut on a 1-2 ms row.

- **Light-neutral edits rebuild only the chunks they touch (perf-lighting, 2026-12-04)**. A player place, break or
  state change, and a bucket, queued every loaded chunk in light radius (typically 26) even when the swap could not
  change any light; `ChunkMeshScheduler.MarkEditDirty` now applies the random ticks' rule
  (`ChunkCellCache.ChangesLightOrShadow`), so breaking grass or a flower, harvesting a crop, placing glass or a slab
  into air or growing a rock pile queues 0-3 chunks (`EditRemeshScopeTests`). Exact: the flood reads only a cell's
  emission, color slot and light passing. **Win**: 23-26 fewer async builds per such edit, each ~0.5-1.5 ms of
  mesh-worker CPU (`GeneratedTerrainMeshCost`), so a fast harvest no longer delays streaming meshes. A bucket of lava
  now relights its radius (it used to rebuild only the touched chunks and left its glow cut off at chunk seams).

- **Light seeding: row order and palette-gated lamp scan (perf-lighting, 2026-12-04)**. `RaiseSeedsUnderSkyCover` and
  `SeedSun` walk z rows instead of strided columns, skip all-air rows in the cover scan and fill a row above every
  start of its plane in one go; the lamp scan reads only slots whose palette lists an emitter and searches their rows
  for those ids with `IndexOfAny`. Exact (`LightFloodTests` against the naive flood, now through the mask path).
  - **Measured** (i7-10750H, 12 threads shared with four other sessions' builds and runs, Release,
    `DOTNET_TieredCompilation=0`, a temporary min-of-150-builds-per-chunk harness over the `GeneratedTerrainMeshCost`
    core chunks, three interleaved pairs against 21e6deea): surface 1,394-1,442 -> 1,059-1,241 us a build; caves
    1,456-1,590 -> 1,466-1,608 and hell 1,003-1,043 -> 995-1,045 (within noise). Stage timers (mean, noisy) put the
    surface sun seeding at 412 -> ~210 us and the lamp scan at 211 -> 22 us (surface), ~205 -> 60-115 us (caves, hell).
  - **Trap**: with five sessions on one CPU, mean build times swung 1.7 -> 5.4 ms run to run; only per-chunk minimums
    gave a stable comparison.

- **Entity frame work (branch perf-entities, 2026-12-04)**. Five exact changes: mob separation tests pairs on flat
  copies of the bodies (`MobSeparation`, bit-identical against the old pass over 20 seeds x 300 mobs x 6 rounds); mob
  rig parts, held items, slimes, goblins, realm mobs and sandworms skip draws whose mesh box cannot reach a pixel
  (`Frustum.MayDraw`, no near plane, `FrustumDrawCullTests`), and their near shadow casters also skip boxes no receiver
  can see (`ShadowCasterCull`); random ticks look up the chunks within their radius of each player instead of walking
  the ring; the palette sweeps walk the live table (F21); the per-body look uniforms are written only when they change.
  - **Measured** (Quadro T1000 Max-Q laptop shared with four other sessions, Release): `MobSeparation.Separate` at 300
    mobs 1.3-2.2 -> 0.32-0.52 ms a call; random tick on a headless 16,810-chunk ring 2.4-3.1 -> 0.30-0.60 ms a tick
    (8 interleaved samples). `crowd-around` (~290 mobs): 70% of rig part draws (~1065 of ~1515) and ~48% of near
    shadow casters (~750 of ~1550) culled; an in-frame `GL_ANY_SAMPLES_PASSED` check found 0 of 36,829 culled draws
    would have written a sample (positive control 1734 of 2019). Sampled trace share of the main thread:
    `WorldRenderer.Render` 29.3 -> 13.8%, `RenderShadows` 9.0 -> 4.3%, `World.Update` 14.1 -> 6.4%. Cleanest
    interleaved wall-clock pair: `entityPass` 4.29 -> 3.31, `entities` 2.34 -> 1.65, `randomTick` 0.20 -> 0.11 ms;
    the other two pairs were swamped by the shared machine (the same build swung 18-42 ms a frame).
  - **Traps**: a cull against the `Frustum` near plane is not exact: System.Numerics projections put it at z = 0 and
    GL clips at z = -w, so a part between the two still draws. Screenshot diffs across runs do not prove a cull exact
    (the clouds move); an occlusion query per culled draw does.

- **The far LOD from real blocks (F27, 2026-12-04; plans/LOD.md)**. The noise shell and its instanced tree proxies
  are gone; regions are meshed from recorded real blocks, drawn exclusively of the chunks, with no per-corner AO (so
  same-block faces merge: 26-36% fewer vertices per region, `LodMeshDensityProbe`) and rings at 320/768/2048 blocks
  instead of 512/1024/2048 (a cell is about the same size on screen at each handover; 257 -> 165 resident regions).
  **The ring edges were overruled by the owner on 2026-12-27**: 512/1024/2048 again, since a 64-block band of 2-block cells reads as a jump from 1 to 4.
  - **Measured** (Quadro T1000 Max-Q, Release, two interleaved pairs, old = d720befc): F27 shore pose 19-22 -> 49-50
    fps, GPU 46-53 -> 19-20 ms (`lodTrees` 18-21 -> 0, `lodPass` 3.5-4.4 -> 0.8-0.9, `shadowFar` 2.9-3.6 -> 0.7,
    `reflect` 7.6-8.6 -> 3.8-4.8); 170 blocks up over origin 20 -> 50 fps (`lodTrees` 26 -> 0, `lodPass` 4.1 -> 2.0).
    **Caveat**: 50 s after the teleport the new rings were not fully scanned (137 regions against the old 547), so
    part of that is geometry not there yet; a 7-minute stationary run with 250+ regions resident kept `lodPass` at
    1.3-1.5 ms. The AO change alone: `lodPass` -25 to -40%; the ring change alone: `lodPass` -24 to -44%, `reflect`
    -15%, whole frame within noise.
  - **Traps**: the LOD's `lod` CPU row (up to 15 ms a frame while streaming) is GPU backpressure, not upload work: a
    staging-ring upload (`CopyNamedBufferSubData` behind fences) moved the same wait into its fence calls, and a fixed
    5-20 ms per upload whatever its size gave it away. Restricting the far shadow's re-render to LOD changes inside its
    box changed nothing measurable (637 -> 616 geometry refreshes in 134 s): near chunk remeshes drive them.

- **A cheaper water mirror (F16, 2026-12-01, the user's call on the look)**. The mirror leaves out the far terrain's tree
  proxies and draws its clouds in one color sweep with depth writes instead of a depth pre-pass plus color
  (`CloudRenderer.Render(singleSweep: true)`, warmed up with the rest). Both change the reflection: distant reflected
  trees are gone, and overlapping cloud pieces may blend twice in the half-resolution, rippled mirror. Filmed over the
  deep ocean and a jungle bank: at most 0.13% of pixels differ by more than 40, the wave and particle noise.
  - **Measured** (RTX 3070, Release, two interleaved surface pairs plus `clouds-mirror.json`, before = b3e96959):
    surface frames 13,054 -> 15,446 and 13,041 -> 15,216 (+17-18%), p50 7.6 -> 5.9 ms, `reflect` GPU 1.97-2.23 ->
    1.20-1.35 ms; `clouds-mirror` `reflect` GPU 1.75-2.43 -> 0.92-1.05 ms.

- **Redundant per-draw uniforms filtered (F23, 2026-12-01)**. `RenderManager.SetDrawUniforms` keeps the alpha, sun,
  block and tint it last wrote to the plain world program and skips unchanged ones; every `uAlpha` writer goes through
  `SetDrawAlpha` so the cache cannot drift.
  - **Measured** (RTX 3070, Release, two interleaved pairs of each `perf-explore-*` scenario, before = 5f33e310):
    underground frames +2.7% and +5.8%, p99 13.1-13.8 -> 10.7-12.2 ms, `entityPass` per call 146-148 -> 111-131 us;
    surface within noise (fewer entity draws).

- **No sun shadows or far terrain where the view sees no sky (F17, F19, 2026-12-01)**. The cave-cull walk records
  `SeesSky` (a reached chunk whose flood lit a cell with sun, or a terrain estimate where no flood says); without it the
  shadow pass and the LOD pass are skipped. The translucent pool also starts at four times its base on a large GPU (the
  cave flights doubled it twice).
  - **Measured** (RTX 3070, Release, two interleaved pairs of each `perf-explore-*` scenario, before = b3141c45):
    underground frames 23,859 -> 26,072 and 23,803 -> 25,584 (+7.5-9.3%), p50 4.38-4.42 -> 4.19-4.23 ms; the shadow
    pass skipped in ~25% of the underground frames (deep caves, the hell) and `lodPass` GPU 1.46 -> 1.25-1.29 ms; no
    pool grew in any run. Surface within noise (-1.6% and +10% against a slow before-run).
  - **Left**: the walk still sees sky in most cave frames (shallow caves reach entrances; big systems reach the
    load radius), so `lodPass` keeps most of its underground cost; culling LOD regions individually (Hi-Z or against
    the walk's exits) is the next step, and only pays where the frame is GPU-bound.

- **Chunk pools sized from the GPU's memory (F15, 2026-12-01)**. On a card with at least
  `ChunkGeometryPool.LargePoolMinVramMb` (read through `GpuMemory`: `GL_NVX_gpu_memory_info` or `GL_ATI_meminfo`) the
  opaque and translucent pools start at the size a long flight grows them to; a smaller or unknown card keeps the old
  start and the growth. The growth was real demand, not fragmentation: at the doubling the opaque pool held 522,841
  of 524,288 units in 337 small free blocks (the 2026-12 ring needs ~1 GB of opaque vertices).
  - **Measured** (RTX 3070 8 GB, Release, two interleaved pairs of each `perf-explore-*` scenario, before = 98ed8edf):
    the worst frame 719-755 -> 92-101 ms in every run, frames over 100 ms 2-3 -> 0-1, frame counts within noise, peak
    working set at the surface 3.4 -> 1.5 GB (the driver no longer stages the old pair). What remains at the top is
    the first frame (JIT and spawns) and one translucent doubling underground.

- **Drops: no loot from natural wash-outs, merging, expiry (F20, 2026-12-01, the user's call)**. A flow washing out a
  block drops its loot only when a player placed it; `DropManager.MergeAndExpire` merges loose drops of one id within a
  block into a stack (`ItemDrop.Count`, drawn as two or three offset copies, collected as that many items) and removes
  loose drops after five minutes. Before it, the underground fly-through ended with 3,100+ drops (fluids settling as
  chunks streamed in washed out plants) that never expired, each simulated and drawn every frame.
  - **Measured** (RTX 3070, Release, 2026-12-01, one `perf-explore-underground` run against the two after-runs of the
    light-pruning batch, same HEAD otherwise): frames 22,024-22,319 -> 23,928, p50 4.56-4.59 -> 4.37 ms, p99 14.1 ->
    12.5, `entities` 0.89 -> 0.44 ms, `entityPass` 0.83-1.04 -> 0.62 ms.

- **Light flood read-box pruning (2026-12-01)**. Both floods stop spreading from a cell whose level is at or under its
  Manhattan distance to the cells the mesh build reads (`ChunkLighting.SpreadFloor`); the read box is exact, so meshes
  are byte-identical (checked on 27 generated surface, cave and hell chunks against the unpruned flood).
  - **Measured**: `MeshBuildCostProbe.GeneratedTerrainMeshCost` (now returning lists to the pool, plus a hell case;
    `DOTNET_TieredCompilation=0`) surface 480 -> 455, caves 890 -> 520, hell 563 -> 317 us a build. In game (RTX 3070,
    Release, two interleaved pairs of each `perf-explore-*` scenario, before = 1b739b72): mesh-build CPU underground
    198/197 -> 144/147 s a run (770 -> 545 us a build) while 4% more builds finished, surface 80/79 -> 71/72 s; frame
    times unchanged (the frame is bound by the main thread and the GPU, not the mesh workers).
  - **Trap**: EventPipe's sample profiler stops a thread at a GC safepoint, so a tight loop's time lands on the next
    call boundary: an `Array.Clear` or `Buffer.ZeroMemory` after a hot loop collects that loop's samples. "Zeroing" in
    `EmitGreedyFaces`, `ChunkVisibility.Compute` and `OreNoiseLattice` was this bias twice over (both fixes measured
    within noise). Time a suspect directly (a `// TEMP-DIAG` stopwatch, or a toggle and a probe) before acting.

- **Drop draw culling and sweep masks (2026-12-01)**. `ObjectPasses.RenderItemDrops` draws only the drops inside the
  view frustum and the chunk render radius (thousands piled up out of sight, F20); `PaletteSweep` tests ids through a
  `BlockIdMask` instead of a `HashSet` (F21).
  - **Measured** (RTX 3070, Release, 2026-12-01, two interleaved pairs of each `perf-explore-*` scenario, before =
    38e904e7): underground frames rendered 19,854 -> 21,789 and 19,175 -> 21,993 (+10-15%), p50 4.99-5.10 ->
    4.57-4.66 ms, p90 8.1-8.4 -> 7.3-7.4, p99 17.8-17.9 -> 14.0-14.7, `entityPass` CPU 23 -> 13.7 s a run; surface
    frames +1.5-2%, p99 equal or better. One underground after-run's extra slow frames all fell in its first 10 s
    (the startup mob-draw spike earlier batches saw on both arms). A sweep 4.5 -> 2.2 ms mean.

- **Main-thread passes that ran every frame for no change (2026-12-01)**. `LodTreeCoverPass` reruns only when
  `MeshVersion` or the region set moved or a fade it read is unfinished (it rebuilt ~580 regions' masks and allocated
  four arrays per region every frame); the cave cull re-walks at most every `CaveCullMeshRewalkFrames` (4) frames on a
  streaming-only `MeshVersion` change (an edit's `VisibilityVersion` still re-walks at once; first meshes no longer
  bump it); and a sealed walk skips the camera's LOD pass (F17).
  - **Measured** (RTX 3070, Release, 2026-12-01, two interleaved pairs of each `perf-explore-*` scenario, before =
    065b11b6): underground frames rendered 18,094 -> 20,260 and 17,571 -> 19,253 (+10-12%), p50 5.37 -> 4.93-5.06 ms,
    `lod` 0.86-0.89 -> 0.50 ms (shallow caves 1.02 -> 0.32); surface `lod` 1.0 -> 0.66 ms, frame percentiles within
    noise. Screenshots of every scenario stop match apart from particles.

- **Mesh start backpressure (2026-12-01)**. `ProcessDirtyChunks` starts no build while the queued, running and
  finished-but-not-uploaded builds cover `StreamingConfig.MeshBacklogFrames` (4) frames of `MeshUploadBudget`.
  - **Why**: starts (64 a frame) outran uploads (32), so a streaming burst piled up to 10,357 finished meshes, each
    holding its pooled vertex lists (the managed heap reached 2.3-3.2 GB, and the pool's 128 cap threw returns away,
    so later rents missed and allocated 128 KB LOH arrays); `ApplyCompletedMeshes` re-sorted the whole backlog every
    frame; and ~12% of all builds went stale (out of range or unloaded) before their upload. Raising the pool cap to
    512 instead barely moved the misses: the backlog, not the pool, was the problem.
  - **Measured** (RTX 3070, Release, 2026-12-01, two interleaved pairs of each `perf-explore-*` scenario with
    `VOXEL_TRACE`, before = 68ece83e): peak working set 4.2-4.6 GB -> 3.1-3.5 GB, peak managed heap 2.3-3.2 GB ->
    0.9-1.1 GB, summed GC pause 3.4-3.6 -> 2.7-2.9 s underground and 2.5 -> 1.7 s at the surface (gen2 count -10 to
    -25%), `chunkApply` 0.48-0.55 -> 0.19-0.23 ms underground and 1.17-1.20 -> 0.63-0.67 ms at the surface, mesh-build
    CPU 212-219 -> 180-191 s underground and 115-118 -> 76-77 s at the surface. Frame p50/p90 within noise, surface
    frames over 33 ms 64/49 -> 37/38; one underground after-run had a mob-draw spike in its first seconds
    (`entityPass`), unrelated.
  - **Trap**: the sampled profile blamed `Buffer.ZeroMemoryInternal` under `ChunkMesher.EmitGreedyFaces` for 28% of
    mesh CPU; clearing only the used plane-table slots measured within noise. The real cost was allocation of fresh
    lists, found with an EventPipe capture of `MeshBuildCostProbe` (`DOTNET_EnableEventPipe=1`,
    `DOTNET_EventPipeOutputPath=<dir>/probe-{pid}.nettrace`; the `{pid}` keeps MSBuild's own trace apart).
    `MeshBuildCostProbe.GeneratedTerrainMeshCost` now times real surface and cave chunks (0.51 / 0.92 ms a build,
    matching the game's 0.57 / 0.91 ms) next to the worst-case soup.

- **Final-world `ColumnCache` release (PR #7, merged 2026-11-11)**.
  - **Files**: `WorldSeed.EndWorld`, `ColumnCache.Reset`; no cache-size, hot-read or GC change. The
    existing generation/LOD joins and mesh drain gate the final owner. Direct cache readers and
    world lifecycle transitions retain the existing serialized-caller contract.
  - **Measured result**: on Nexus HERDR, 2026-11-05, exact base `996fdf2` versus candidate `b8290a0`, Release,
    SDK 10.0.114 / .NET 10.0.14 running net9.0 with `DOTNET_ROLL_FORWARD=LatestMajor`. Three
    fresh-process interleaved pairs of a headless client-World fixture each cached 8192 identical
    deterministic columns. After final disposal and a test-only full collection, weakly referenced
    `ColumnData` values still alive were 8192/8192 on base versus 0/8192 on candidate in every
    pair. Normalizing post-dispose managed live bytes to each process's before-world value gives
    51,443,688 B retained growth on base versus 391,480 B on candidate: 51,052,208 B
    (48.687 MiB) difference for this fixture. The same-seed all-field digest matched.
  - **Costs and limits**: populated disposal main-thread allocation rose from 136 to 157,504 B;
    paired same-seed reopen/repopulate time rose by 220.111, 196.313 and 25.630 ms (median
    196.313 ms). A warm-empty control retained the same 110,808 B growth on both arms; a
    client-first control (no explicit prior seed reset or cache read) retained 157,520 B more
    and allocated 326,536 B versus 11,648 B on disposal. First-call/JIT costs are included.
    This is a forced-GC headless client-World measurement, not a normal-menu, RSS or FPS result; no
    cause for the reopen-time differences was established. The identical new regression fails
    on base before the next seed reset and passes on candidate; the candidate's full Release
    suite passed 2793/2793 and solution build had zero warnings/errors. Failed worker/drain and
    constructor gates were reviewed in source, not fault-injected. Raw methods and all 18 runs:
    Nexus task `89f63d82`, archive `tff6648498db268146`, SHA-256
    `15c467da9f8af13291e86b8bf31e0b0734f60a2a1efc1bb14c2586231133db72`.

Machine for all of them: Quadro T1000 Max-Q 4 GB, 12 cpus, Release, 2026-10-31 to 2026-11-03,
perf-fly `VOXEL_TIME=60` x3 interleaved against a worktree unless noted. Everything below is exact
(no visible change) except G3 (seed-breaking by decision) and F3 (a cached far map freezes leaf sway
and steps the far key light by under half a texel between renders).

- **F1 shadow split.** `shadowNear`/`shadowFar` rows; far was ~59% of shadow GPU (2.56 / 3.75 ms).
- **F2 receiver-volume caster cull** (`ShadowCasterCull`): `shadowNear` 2.60 -> 1.71 ms, `shadowFar`
  3.89 -> 1.50 ms. Every consumer of shadow units 1 and 7 must add its pyramid there or call `KeepAll`.
- **F3 far cascade reuse** (`FarShadowReuse`, since replaced by `FarShadowMaps`, see F33): `shadowFar` 2.60 -> 1.30 ms, ~79% of frames skipped;
  `FarShadowReuseGeometryMinFrames` 1 lost, 2 a wash, 4 won. **Trap:** `GpuPassTimer`'s 3-slot ring drops
  results not ready three frames later, mostly the expensive frames, so a pass whose cost alternates must
  be measured with a temporary 8-slot ring in both trees.
- **F6 mirror below-plane cull** (`ReflectionCull`): gain is view-dependent, `reflect` within noise on perf-fly.
- **F7 cloud tile runs** (`CloudTiles`): main cloud GPU 0.98 -> 0.53 ms, mirror 2.09 -> 1.55 ms.
- **F9 Hi-Z opaque cull** (`ChunkOcclusionCuller`): worldPass GPU 3.25 -> 2.38 ms, frame 15.71 -> 14.01 ms,
  ~58-63% of worldPass indices culled; two splits (1/8, 1/2) keep a near split for caves at half the
  pyramid builds. Verified bit-identical by a temporary occlusion-query and image diff (0 differences).
- **F10 pre-sized opaque pool** (`ChunkGeometryPool.OpaqueInitialUnits` 524288): the 332-534 ms mid-play
  hitch was the pool doubling (a driver stall with old and new buffers resident); worst frame 458 -> 61 ms.
  The 5-12 ms land-leg `chunkApply` frames are `NamedBufferSubData` stalls landing the GPU-bound
  frame's own wait, not bytes.
- **G1 worldgen cost probe** (`WorldgenCostProbe`, `WorldgenStageTimer`): `Compute` ~0.25-0.33 ms a column
  warm or cold; a warm chunk fill 0.11-0.65 ms (see the G-group intro under Open); a cold fill 49-145 ms.
- **G2 pond verdict cache** (`WaterBodies.PondSiteAt`): `Compute` on a pond column 2.20 -> 0.99 ms.
- **G3 ore and pocket noise on a coarse lattice** (`OreNoiseLattice`, stride 2): the three stamps 0.17 ->
  0.084 ms a chunk, whole warm fill 0.659 -> 0.439 ms. Stride 4 rejected (deposits lock to multiples of 4).
  A Lipschitz-bound skip was rejected (needs a gradient bound for vendored OpenSimplex2, keeps half the cells).
- **G4 light flood** (`ChunkLighting.ComputeLight` seeds only at sky-column boundaries): mesh build
  6250 -> 4275 us (-32%), blue lamps 7299 -> 4772 us. An `EdgeFlags` table in `SpreadLight` gained under 1%.
- **G6 chunk-level stamp gates** (`StampBand`, `StampGateTests`): warm fill -14% to -64% per chunk class
  (above-surface 0.477 -> 0.171 ms); a new feature stamp must add its band and its `StampGateTests` row.
- **Palette chunk storage** (`Chunks/ChunkBlocks`; RTX 3070, 16 cpus, Release, 2026-11-10, interleaved against a
  d29c0735 worktree). Memory: the `VOXEL_SPAWN=0,30,0 VOXEL_TIME=60` rest ring (17,077 chunks) held ~6,050 Uniform /
  ~11,020 Indexed / 0 Direct chunks, ids ~49.6 MB vs 136.6 MB dense (-64%; ~4,250 Indexed chunks already edited
  by the fluid settle); perf-fly ended at 7,659 / 9,418 / 0, 42.4 MB vs 136.6 MB. Frame time within noise: rest
  pairs 4.68/4.57, 4.35/4.21, 4.29/4.18 ms (after/before; every CPU row moved together by ~1%), perf-fly means
  4.30/3.99, 4.02/4.08, 3.93/3.98 ms with the same worst-frame spread, a 25 s pour of `flow-water.json` 6.21/5.84,
  5.85/6.24 ms (`fluidTick` 0.08 ms both). Probes, after/before: `MeshBuildCostProbe` within ~1% in every case,
  `WorldgenCostProbe` warm all-classes mean 0.342-0.348 vs 0.336-0.343 ms (`FromDense` costs ~5-8 us a chunk,
  charged to the `SolidCount` stage), `TowerCollapseCostProbe` step mean 0.194 vs 0.190 ms over six pairs once the
  Indexed `Get`/`CopyRun` read the 256-slot palette without a bounds check (before that it leaned ~0.03 ms worse).
  **Trap:** the tower probe's step mean is bimodal run to run (~0.14 or ~0.20 ms); judge it over five or more pairs.
- **C1 column fill use-gating** (PR #8, 2026-11-07; `ColumnCache.GenerateColumn` asks `IsWaterColumn`/`SurfaceWaterWeight` only for
  columns that use them; the rule is in `docs/agents/architecture-and-worldgen.md`). Headless, one generating thread,
  seeds 1337/424242/-90210 over ten fixed columns and chunk Y -7..13 (630 chunks), eight interleaved fresh-process pairs:
  warm whole `GenerateBlockData` -12.2% median (7 of 8 pairs faster, one at -0.1%; candidate-first pairs gained more),
  cold -1.4% median and **not established** (one pair 11.7% slower, P/P controls swing +-5%). `IsWaterColumn` calls fell
  from 74,752 to 5,744; every chunk and column hash matched.
- **Battle tower** (`BT-9`, dev machine, 2026-11-09). Sky-cover mesh build (`MeshBuildCostProbe`, 300 warm builds): 4885 us
  uncovered, 4853 us flagged with nothing covered, 5093 us under a brick roof (+4 %; ceiling +15 %). Tower worldgen
  (`WorldgenCostProbe` `tower` class): warm whole chunk median 0.51 ms (ceiling 0.6), the Towers stage median 0.10, cold
  ~207 ms median, mostly tree growth; surface chunks pay ~0.002 ms for the stage. The collapse is `F14` above.
- **Cave biomes** (`CB-1`..`CB-5`, dev machine, 2026-11-09, `WorldgenCostProbe.ChunkFillCostPerStage`, interleaved against
  a worktree of the CB-0 commit 69fd8666). Cumulative warm cost with optimized code (`DOTNET_TieredCompilation=0`): deep band
  (between the echo line and the barrier) 0.662 -> 0.841 ms (+27 %), echo caves +5 %, deep stone and cave-heavy chunks
  +2-4 %; cold fills unchanged within noise. The default probe reads the deep band at +54 %, because each cave stage runs only
  a few dozen times a process, mostly as tier-0 code. What bought it back: a per-lattice-cell `CellRule` that decides cells
  whose corner noise ranges do not straddle a band line (halved the palette pass), one merged host scan for the three
  exclusive ores (`OreNoiseLattice.StampHostCells`: +33 % -> +18 % on the deep band in CB-2) and the row-at-a-time sub-band
  fill (`CaveBiomes.FillSubBandCell`: `CaveBiomeMap` 0.105 -> 0.040 ms). The largest remaining cave costs are sampled noise:
  NoiseCaves' shape channel and boosts (+0.04 ms) and `CaveOres` (0.062 ms). **Trap:** judge a headless stage probe with
  tiered compilation off as well as on, or tier-0 code inflates a new stage (see the `perf-capture` skill).

### Not chasing (recorded so it is not re-proposed)

- Shader ALU cuts (caustic Voronoi, 8 point lights, 4-tap PCF): culling and half-res are the allowed levers.
- Worldgen changes that alter output (coarser 2D terrain lattices, fewer octaves): only bit-identical
  work qualifies, or a change explicitly accepted as seed-breaking (old saves show seams).
- Small passes on the T1000 (2026-10-31; on the desktop they are a larger share, see F66-F68): postPass 0.43, uiPass 0.36, waterPass 0.34, aoPass 0.26 ms; godrays
  ~0.35 ms (older figure, not re-measured). Revisit after shadows, world, reflect and clouds.
- Audited clean: `FluidManager`, `Shader` uniform caching, `MeshBufferPool`, `ChunkDrawBatch` (its
  fence wait is the GPU-bound symptom), `BlockCubeCache`, `ModelBaker`, `Vertex`, the station, drop
  and explosion managers, `Camera`.
- Save and net compression already use `CompressionLevel.Fastest` (`ChunkSaveCodec`,
  `ColumnFileCodec`, `ChunkNetCodec`, `LodNetCodec`).

### Ruled out (do not retry without new evidence)

- From the laptop pass (2026-12-31, T1000 Max-Q, i7-10750H): eight generation threads (38.2 s to a full ring against 36.5 on six); smaller commits of the
  sparse pool (8 and 2 MB stall as long as 32 MB, only more often); the main thread above normal priority; orphaning the text buffer; skipping
  the shore field's inland tiles (its 1 ms budget goes to real shores); listing texture folders once instead of asking per tile; more than six file
  threads at launch; `TieredPGO` and `QuickJitForLoops` off (noise at launch); one climate or river sample per column (at most 2.4% of it).

- Instancing or batching the plain draws of `Graphics/Mesh.cs` and the particles (2026-12-27, RTX 3070): `entityPass` is at most 0.1 ms GPU and 0.06 ms
  CPU, the particles less. The chunks, the far land, its shadows, water and clouds are indirect already.
- Back-face culling the far water (2026-12-27): the whole `waterPass` is 0.12-0.24 ms, and it is seen from below.
- Merging the far land's faces across chunk columns (2026-12-27, vertex counts of 81 regions a level): 6-11% fewer vertices at 2- and 4-block cells, 10-17%
  at 8, against a coarser handover to the real chunks and pieces that cull less.
- Closing only the leaves deep inside a crown (the first F76, 2026-12-22, RTX 3070, 1080p High, 3 rounds): outer leaves open as in Fancy,
  every face toward a fully enclosed leaf hidden and the enclosed leaves' outer faces filled. It looked like Fancy and gained nothing (settled GPU 2.54 to 2.57 ms,
  flying 3.38 to 3.41): the inner faces are already behind the outer ones. The cost is the open outer layer, which shades several leaves a pixel.
- **`F85` Near shadow map at a fixed 144 Hz** (2026-12-22, not built): *estimated* up to 0.3 ms GPU and 0.2 ms CPU off the mean above 144 fps, but nothing off the
  slow frames, and uneven frame times. F55 and the half-rate entry still apply below that rate.
- **`F53` More Hi-Z segments or finer pyramid taps** (perf-cull, 2026-12-05, T1000, perf-lab worldgen and perf-fly,
  with F51's sub-boxes, medians of interleaved modes in one process): splits [1/16, 1/8, 1/4, 1/2] cut the drawn
  indices 3.61 -> 3.03 M but `worldPass` only 10.49 -> 10.37 ms (perf-fly 8.11 -> 8.06); adding a level-finer pyramid
  lookup (up to 4x4 taps) 2.84 M, 10.38 ms; six splits plus the finer lookup 2.68 M but 10.84 ms (perf-fly 8.73). Each
  split's pyramid build, barriers and dispatch cost what the extra culled vertices save; the depth the earlier segments
  write is already enough. Keep two splits and the 2x2 taps.
- **`F54` Trimming the far LOD past the fog** (perf-cull, 2026-12-05): the fog reaches the sky color exactly at
  `FogFar` (1800 blocks) and the L2 regions run to ~2,560, so regions wholly past `FogFar` look skippable, but the
  sky pass adds stars and the sun disc after `SkySample` only where no geometry wrote depth, so a fogged silhouette
  still hides them: dropping it shows stars through the horizon at night. Not exact, and `lodPass` is 0.8-1.2 ms in
  all, its far rings a fraction of that.
- **`F55` Caching the near shadow map, or tightening it to visible receivers** (perf-cull, 2026-12-05): the near map
  (`shadowNear` 4.5-5.9 ms on the T1000) re-renders every frame because the sun moves continuously and the leaves
  sway in the depth pass, so a reused map is not exact (F3's far-map reuse is behind a tolerance). Tightening the
  receivers to the visible ones needs this frame's depth, which the forward world pass only has after it sampled the
  shadow map (F5, a depth pre-pass, is ruled out), and last frame's depth is not exact; F9's light-space occlusion
  measured ~0%. A static/dynamic split of the near map (chunks without sway cached, sway drawn on top) only pays
  while the sun is still, which it never is in daylight.
- **`F56` Trimming the chunk draw distance** (perf-cull, 2026-12-05, T1000, perf-lab worldgen, `high`, after F51, two
  interleaved rounds): a `// TEMP-DIAG` cap left the camera's opaque pass only the chunks within N chunks (holes left
  open, no LOD in their place, so this is the most a cap could save): 4 chunks (45 drawn) `worldPass` 5.94/5.99 ms,
  settled GPU 18.05/18.07; 8 (209) 8.36/8.36, 20.19/20.34; 12 (529) 9.75/9.31, 21.81/21.27; all 16 (889) 9.30/9.28,
  21.30/21.24. With the Hi-Z cull the outer ring (12-16 chunks, 360 chunks) costs nothing measurable and the nearest
  45 chunks cost 6 ms, so the pass scales with near geometry (leaves, plants, overdraw; perf-mesh-weight's area), not
  chunk count. F39 found the same from the LOD side.

- Drawing the near cascade's solid caster quads through a program with no alpha test, first, then the cutout rest
  (perf-gpu-profile, 2026-12-05). Exact (a depth-only map keeps the nearest depth in any order) and the solid program
  lets early-Z reject before shading, but in-process A/B at the worldgen pose and through `perf-explore-surface`
  (T1000, High) moved the chunk casters -0.1 to +0.4 ms a window, net nothing: the merged solid quads are few and
  cheap (F40 agrees), the cost is the leaves' alpha-tested fetch (F43).
- Turning off blending for the opaque chunk run (perf-gpu-profile, 2026-12-05): no change in the opaque draw time
  (in-process A/B, worldgen pose), so the fade-in's blend state costs nothing on this GPU.
- Cutting single fragment terms of the world shader for speed (perf-gpu-profile, 2026-12-05): in-process A/B at the
  worldgen pose, the opaque draw without the PCF shadow taps -0.8 ms, without the leaf backlight -0.25, without the
  cloud shadow -0.2, without fog or grass shimmer 0. Each is a visible change for under a millisecond; the shading
  that was worth cutting exactly was the point lights (F45) and the water code (F47).

- The GL driver and present path as an FPS lever while GPU-bound (F28 closed, perf-gl-driver, 2026-12-05). At the
  perf-lab worldgen pose (T1000, 720p, High, GPU lock held) the passes' own `TIME_ELAPSED` ranges add up to 25.7 ms of
  a 26.3 ms frame: the GPU is busy at least 98% of the wall time, so the `light.beginFrame` fence wait, a deeper
  `ChunkDrawBatch` ring, the swap interval and buffering, and the driver's CPU cost (state changes, binds, program
  switches) can only move the wait around, never give the GPU back idle time it does not have. Revisit only when a
  scene is CPU-bound (the frame well above the GPU sum).
- Lower anisotropy for the world's atlases (perf-gl-driver, 2026-12-05): `worldPass` GPU 12.79/12.51 ms at 1x,
  12.38/12.33 at 4x, 12.44/12.28 at 8x (same pose and method as F43), so the camera's texture filtering is not where
  its per-pixel time goes; no Texture Filtering option. The cost was all in the shadow casters (F43).
- Mesh uploads through a mapped staging ring (G23, 2026-12-22, RTX 3070, arms in one process): `glNamedBufferSubData` is nearly all
  memory copy (14 us for the average 82 KB write), and copying into a persistent ring instead, with `glCopyNamedBufferSubData` behind it,
  took 0.20 ms off `chunkApply` while streaming (nothing with client storage). The frame did not get shorter: +0.19 +-0.23 ms, and
  +0.34 +-0.23 with client storage, because the GPU then does the copies in the frame. Upload fewer bytes instead (F18, F80, G21).
- Waiting for the diagonal neighbors before a first mesh (the rest of G21, 2026-12-22, RTX 3070): the remesh pacing (Landed results) already
  took about a quarter of the repeat builds out of a run and the streaming frame did not move (+0.03 +-0.27 ms), so the repeats are not
  what a flight pays for, and holding first meshes back would leave holes.
- Merging faces across light and AO (F42, 2026-12-22, RTX 3070, 1080p High, 3 pairs): a build that ignored both in the merge key, the most any
  design could merge, drew 17% fewer vertices on the surface, 29% in caves and 34% in hell, and the settled GPU time stayed (2.546 to 2.541 ms,
  +-0.067). With F18's padded vertex, chunk vertices do not limit this card; a vertex-bound laptop (F38) may differ.
- More Hi-Z sub-boxes, slabs or an occluder pre-pass (F9, 2026-12-22): they can only remove hidden geometry, and geometry does not limit the
  frame (F42, F18), while F50 and F62 took what the cull itself cost. The mirror and translucent passes stay without occlusion culling.
- The per-draw matrices (F23, 2026-12-22, `perf-bench`): all of `entityPass` is 0.07 ms CPU settled and 0.12 flying, so there is under 0.1 ms.
- The `lod` spike (F8, 2026-12-22, 3 runs with a far teleport each): worst 2.4 ms CPU, `lodPass` worst 1.4 ms GPU. The spike did not return.
- Small CPU cleanups (F79, *estimated*): a uniform buffer for ~55 `SetUniform` calls a program 0.01-0.03 ms, batched HUD text 0.02-0.03 ms, two
  more units in `TextureUnitCache`, all of it within the noise of any measurement.
- A cheaper far scan (G22, 2026-12-22, i5-12600KF, `LodScanCostProbe`, optimized): 144 columns take 1,565 ms, 447 of it in the sky band, where
  1,721 of 1,872 chunks come back empty. That is mostly work done once (island plans, trees): filled again with warm caches the band costs
  179 ms, so a perfect "no island here" gate saves at most 11% of a thread whose pause moves no frame time. Skipping the block packing and the
  fluid frontier saves 1.4%.
- Per-id tables as `static readonly` (G10, 2026-12-22, i5-12600KF): a build with all 47 tables fixed at 2,048 entries and `readonly`. Warm radius-8
  ring 5.8 vs 6.0 s CPU (3 pairs), mesh build surface 889 vs 885 us, caves 1,223 vs 1,172, hell 700 vs 691 (4 pairs; run to run +-10%).
- LOD region build (G8, 2026-12-22, `perf-bench` play): the entry's 80 ms level-2 build with its column prefetch is gone. Regions build from the far
  scanner's recorded cells and compute no column: level 0 6.0 ms (438 builds), level 1 2.8, level 2 1.6, on worker threads.
- Region files for saved chunks (G9, 2026-12-22, i5-12600KF, 5,887 worldgen chunks in 3.9 MB of files, file cache warm): opening the store 10-40 ms,
  reading a chunk 0.24 ms on one thread and 0.11 on six, against about 1 ms to generate one. A heavily edited world loads faster than a
  new one. The writer is the slow half: 6 ms a file, 36 s for all of them, on its own thread; it only shows if a save-and-quit has thousands queued.
- A faster light flood: a level-ordered queue (G11) or a bit-parallel spread (G24) (2026-12-22, i5-12600KF, 76,000 builds of one `perf-bench` play):
  spreading sun and lamp light is 50 of a 737 us build (0.5% on the surface, 9% in hell, 22% in caves, headless), so even a free spread saves 7%
  of worker time and no frame time. Skipping the light of a chunk with no sky and no lamp in range never applies: it did not happen
  once, because the surrounding 27 chunks always hold some glowing block. The id copy (`FillLightSnapshot`, 100-150 us) is the larger share; copying
  only cells within 14 steps of the read box would drop 43% of it (*estimated* 5-7% of a build).
- More mesh threads, or a core kept for the main thread (G25, 2026-12-22, i5-12600KF, RTX 3070, a first load and three far teleports a run,
  time until 95% of the ring's 14,531 meshes were in; 2 runs each, 5 with four threads): first load 10.7 s on 2 threads, 9.9 on 3, 8.2-9.7 on 4,
  10.5-13.1 on 6, 12.1-12.5 on 8; the teleports 1.1-1.9 s, slower on 2 and the same from 3 up. The main thread pinned to the first core with generation
  kept off it: 8.8 s and longer frames (1 run). Four is the best count and the scheduler needs no help.
- GPU-driven chunk submission and mesh shaders (F83, 2026-12-22): since F12 the main thread needs 0.9 ms of a 2.6 ms settled frame and the GPU
  holds 78-100% of the frames, so the 0.1-0.25 ms of CPU it could save (*estimated*) is not fps, and mesh shaders would be a second renderer path for one vendor.
- Leaf fins drawn once instead of once per side (F76, 2026-12-22): it removes vertices only, and 17-34% fewer vertices changed no GPU time (F42).
- Temporal upscaling (F84, 2026-12-22, RTX 3070, the world target supersampled on a 1080p window): 4K runs at 166 fps settled, 148 flying and 305 in
  caves, 1440p at 276, 219 and 497. A card that needs help at 4K has the Render Scale option (F44), which does not ghost on leaves.
- Rebalancing the generation and mesh threads (G7, 2026-12-22, i5-12600KF, `RingFillProbe`, radius 14): a warm ring takes 15.4, 8.8, 5.7, 5.6
  and 5.6 s on 1, 2, 4, 6 and 8 threads, so more than four gain nothing there, and a full ring comes 1.2-1.6 s after a teleport. (The slower i7-10750H gains from six: 2026-12-31.)
- Bigger, more finely striped worldgen cache maps (G13, 2026-12-22, `RingFillProbe`, 3 interleaved pairs): twice the capacity and 64 lock
  stripes moved the ring fill by -5%, +43% and -1%, which is noise. The waits were for shared builds, not for the maps (G26).
- Slimmer chunk varyings (F49, 2026-12-22, RTX 3070, 1080p, 3 interleaved pairs): the face bits as one flat `uint`, decoded per fragment into
  normal, tangents, submerged, tint gain and sway, and no water flow in the opaque program (32 scalars to 18). Slower everywhere: settled
  +0.177 ±0.086 ms, `worldPass` GPU +17% settled, +8% flying, +13% in caves. The varyings are not what limits the pass; work moved from the
  vertex to the fragment stage is.
- Chunk programs per frame state (F69, 2026-12-22, RTX 3070, arms in one process): the opaque program with its 42 load-time uniforms
  baked in as constants, `worldPass` -0.011 +-0.019 ms; with the light loop, the wet-eye path and the mirror clip compiled out as well,
  -0.022 +-0.021 settled and -0.014 +-0.009 in the cave. That is the ceiling, for several more programs to build at every load.
- FXAA and tone mapping as a compute pass (F68, 2026-12-22, RTX 3070, 1080p, arms in one process): 32x32 tiles that convert each texel
  once in shared memory, into an `RGBA8` image blitted to the window. `postPass` -0.025 ms in foliage, +0.017 streaming, +0.016 in the
  cave; the pass alone is 0.062 / 0.011 ms faster and the blit takes 0.035 (the window cannot be an image). Worth another look only if
  something else needs that image, or well above 1080p.
- A two-pass post (perf-gl-driver, 2026-12-05): the tonemap and sRGB encode once per pixel into an `RGBA32F` display
  image, then FXAA tapping that instead of re-encoding (three `pow`s) on each of its nine-plus taps. Exact (the old
  and new resolve of the same frame compared in-process: 0 of 921,600 pixels differ, six samples), but `postPass` rose
  0.97 -> 1.03-1.05 ms at 720p: the float target's write and reads cost more than the transcendental math saved. An
  `RGBA16F` image would be cheaper but not exact (about one pixel in ten moves one 8-bit step).
- The bloom's glow attachment in the world pass (perf-gl-driver, 2026-12-05): with `bloom=0` (the glow draw buffer
  off) `worldPass` read 12.26/12.34 ms against 12.27/12.28 with it, so the second color target costs nothing
  measurable; only the bloom pass's own 0.48 ms goes with it.

- **`F39` A real-block mid-LOD**: far-LOD level 0 (2-block cells, already built over the whole chunk ring) standing in
  for the full chunks past a chunk distance (perf-mesh-weight, 2026-12-05). A `// TEMP-DIAG` switch hid the chunks past
  N columns from the camera, mirror and translucent passes and let `LodCoverPass` draw level 0 there. perf-lab worldgen,
  `high`, two interleaved rounds, settled GPU ms: all chunks 22.62; past 10 chunks 23.00 (`worldPass` -0.27, `lodPass`
  +0.55); past 8 chunks 22.20 (`worldPass` -1.23, `lodPass` +0.74). The level-0 cells cost almost what the chunk meshes
  they replace do (their faces barely merge across a 2-block grid either), so even 128 blocks out the frame gains
  0.4 ms for the LOD's flat lighting and coarser cells from that distance on. Retry only with a LOD mesh that merges far
  better than the chunks' (or after F18 shrinks the chunk vertex).
- **`F40` Sun-facing caster buckets**: the merged caster quads are also emitted one direction at a time, and in an
  orthographic sun view three directions face away everywhere, so the cascades could leave them out exactly (the
  nearest surface along a light ray on the closed solid surface faces the light). Built and measured with F38 (same
  pose and rounds): `shadowNear` 5.93 -> 5.88, `shadowFar` unchanged. The caster quads are already few (merged per
  slice ignoring texture, PERF.md F34); the cascades' cost is the rest of the range (tree wood, leaves, fins).
- **`F41` A cross-plant distance**: the same tail mechanism as F36 for grass tufts and flowers. The headless
  composition probe put cross plants at 2.3% of a forest site's camera indices (0.1% elsewhere), so not worth a
  setting. Also not worth it: reordering for the post-transform vertex cache. Every quad owns its four vertices (the
  corner AO, light and UV differ between neighbors), so 6 indices on 4 vertices is already the floor for unshared
  quads, and the indices are already `ushort`.

- Raising the worker priorities or the gen0 budget for F31's inflated GC pauses (perf-streaming, 2026-12-05). A
  temporary in-process `EventListener` on the runtime's GC events (timed by each event's own `TimeStamp`: EventPipe
  hands them over in batches, so the dispatch time is meaningless) split the pause on `perf-explore-surface` (T1000
  Max-Q laptop, 12 threads, Release): with other sessions' builds and tests on the CPU, thread suspension was 10-37 s
  of a run's 12-38 s of pauses (single suspensions up to 2.6 s) against 1.0-2.5 s of collecting; on the same machine
  without them it was 0.12-0.13 s a run (max 1-3 ms), and with the game held to 4 cores (`DOTNET_PROCESSOR_COUNT=4` and
  the process affinity) 0.08-0.10 s. So the suspension waits on the `BelowNormal`/`Lowest` workers only when another
  program saturates the CPU and starves them; the game alone never does. Workers at `Normal` cut a loaded run's
  suspension 2.7 s -> 0.13 s (one pair) but would hand that program's load to the main thread too; a 64 MB gen0
  (`DOTNET_GCgen0size`) cut collections 1000 -> 104 a run and their time 2.2 -> 1.6 s, but each one grew to 15 ms on
  average (31-33 one-second windows held a collection over 16 ms, max 51-67 ms, against 2 by default). `gcp` on the
  console line includes the suspension, so read it as the machine's load as much as the game's.
- The Hi-Z occlusion cull for the water mirror (F26 item 3, perf-shadow-mesh, 2026-12-05): `ChunkOcclusionCuller`
  run a second time with a pyramid of the mirror's own depth, segmented like the camera pass. Exact (the culled and
  unculled mirror read back in the same frame: 0 differing color or depth texels), but it culls nothing: at a sea shore
  (-3000, 28, 3950) from above, looking out low and along the coast past an island, 0-1 of up to 414 mirror commands
  (<= 0.03% of ~0.9 M indices) every sample. Everything the mirror draws is above the water plane
  (`ReflectionCull.MayReachPlane`), and reflected rays mostly end in sky, so nearer mirrored terrain rarely covers a
  whole chunk; the two pyramid builds a render would cost more than they spare. Narrowing the mirror frustum to the
  water's screen rect was not tried: the wave offset samples outside the rect, the same seam as the 192-block cutoff
  below.
- A cheaper mirror shader (F26 item 4: no shadow taps, no caustics): the mirror is geometry-bound. In-process A/B
  cycling the mirror resolution every profiler line at two shore poses (T1000, Release): `reflect` GPU 3.4 ms a frame
  at quarter res, 4.0 at half (the High preset), 5.8 at full, so all fragment work at High is ~0.6 ms a frame and a
  shader cut could save part of that only with a visible change. The "half res on weak GPUs" half of the item is the
  graphics presets' `ReflectionIndex` (no mirror at Low, quarter res at Medium, half at High, full at Ultra).
- Leaving the mirror pyramid out of `ShadowCasterCull` on frames `WaterSight` skips the mirror (F26 item 5): 3 of 216
  casters at the perf-lab worldgen pose, within noise (measured for F34, 2026-12-04).
- Sharing one array for a uniform light snapshot (perf-lighting, 2026-12-04): 35% of surface builds and 3.5% of
  underground ones publish a uniform `packed` snapshot (`perf-explore-*`, 58,000 and 109,000 builds), but all
  snapshots together are ~1.2 MB/s at ~290 builds/s against ~20 gen0/s, so sharing saves ~0.4 MB/s: no measurable GC.
- Shader-side light decode: the tint decode is per vertex (`test-vertex.glsl`, two palette reads and a mix), the
  fragment adds one `pow`; nothing to cut next to the rest of the world fragment shader.
- A bucket (level-ordered) queue for the block-light flood: see G11, under 10% of a flood that is itself a minor stage.

- Early-Z cutout/solid split: regressed spawn 1.72->1.87 and forest 1.83->2.13 ms GPU on an RTX
  3070; stashed, not in the tree.
- Reflection geometry cutoff (capping mirrored chunks/LOD at 192 blocks): leaves a seam the wave
  offset turns into flicker. F6 (landed) differs: it drops only geometry the clip already discards.
- Half-rate NEAR shadow map: the reflection samples it every frame, so mirrored shading steps at
  fps/2. The far cascade blends between maps drawn over many frames instead (F33).
- GPU compute frustum cull without occlusion (old Phase 5): removes only CPU cull+sort+fill, ~2% of
  the T1000 frame (worldPass 0.50, shadows 0.26, waterPass 0.09, reflect 0.83 ms). Pays only with GPU
  occlusion (F9) or in a CPU-bound profile above ~1 ms.
- F4, chunk visibility graph (cave culling) for the camera passes, tried and dropped 2026-11-01
  (T1000 Max-Q, Release, perf-fly `VOXEL_TIME=60`, 3+3 interleaved against a worktree of bba2ca95).
  The exact form: a 26-portal sight mask per chunk from the padded snapshot on the mesh worker (26-
  connected non-sealing cells, so edge and corner crossings count; a cell seals only as an opaque
  full-cube `Model` occluder whose tiles never discard), a main-thread portal walk from the chunk of
  the true view eye (bob, shake and shoulder offset included) stamping a one-chunk dilation, eye,
  unmeshed, untracked and fading chunks open, the graph off when an occluding cell lies inside the
  near-clip box or a leak cell (an occluder that does not seal, the kiln) is reachable; it filtered
  only `RenderWorld` and `CullWater`'s draw list, the fade lifetime still advancing. Result: of 1218.6
  frustum-visible chunks it drew 1213.6 (median 2 opaque chunks culled, ~174 triangles); translucent
  list 399 -> 397.8. worldPass GPU 3.940 -> 3.885 ms (per run 4.19/3.99/3.67 vs 3.92/3.71/3.815,
  inside the before spread), CPU 0.550 -> 0.570; frame 18.23 -> 19.42 ms, every after run slower: the
  `chunkVis` row cost 0.905 ms avg (worst 12.75 ms), the walk rerunning 28 times a second at 1.57 ms
  mean, almost all opening events while streaming (newly fading chunks, exit growth). A headless probe
  put a rerun at 1.32-1.40 ms after a bit-parallel rewrite of the walk (5.0 ms scalar). Why it culls
  nothing here: `Renderable` holds only chunks with geometry, an underground chunk has geometry only
  where it touches caves, the noise caves and worms percolate at chunk level through single edge and
  corner cells, and the exact one-chunk dilation draws every closed neighbor of reached space. It was
  not pixel-identical either: a temporary occlusion-query check (the culled chunks redrawn against the
  frame's depth, under both Lequal and Less) passed 2-3 samples in perf-fly (4 frames), world-events
  (3 frames) and terrain-shape (975 frames of one static shot, chunk (-91,0,304) at ~175 blocks),
  unattributed pixel-pair leaks at 130-175 blocks consistent with rasterization or T-junction cracks;
  0 in eye-adaptation, lava, ores, water, animations and a mining and flight-into-rock run. The whole
  attempt was reverted (patch with the diagnostics kept outside the tree). Retry only with GPU
  occlusion (F9's Hi-Z), not a CPU connectivity graph.
- F9 phase 1 as first planned, a history-predicted two-phase Hi-Z cull with reordering, gated out
  2026-11-01 before any permanent code (T1000 Max-Q, Release, perf-fly `VOXEL_TIME=60`, 1280x720,
  3 runs). The design: each chunk carries a 3-frame-late occlusion bit; predicted-occluded chunks move
  to a phase B drawn after a Hi-Z of phase A's depth, and to stay pixel-identical a chunk may move only
  if it is not fading, no later fading chunk's screen rect overlaps it (fading chunks blend, so order
  matters) and no later phase-A chunk is among its 26 neighbors (depth ties). Measured with a
  `// TEMP-DIAG` readback (every 30 frames, the exact conservative rect/depth test, skip vs draw blocks
  of 4 s): of ~60% of worldPass indices occluded and ~55% eligible, the fading-overlap rule blocked
  30-40% and the neighbor rule 5-17% while streaming (60-90 fading chunks on screen), leaving median
  0.3-3.9% skippable; worldPass GPU saving 0.01 ms median (0.01/0.20/-0.14). History itself was fine
  (realized share ~95% of predicted, false predictions ~0). The same skip with the two rules ignored
  saved 2.02 ms; the order-preserving segmented cull that landed (F9, landed) got most of it. Shadow cascades:
  ~0% light-space occlusion, nothing to gain.
- F13, exact cuts of the planar water reflection (`ReflectionPass.RenderReflection`), gated out
  2026-11-01 before any cut landed (T1000 Max-Q, Release, 1280x720 with the mirror target also
  1280x720 at reflection quality 1.0, clocks 1380-1530 MHz at 70-72 C; perf-fly `VOXEL_TIME=60`,
  water.json at 360, clouds-mirror.json at 120). The rule was pixel-identical. Two cuts were weighed:
  (A) F9's order-preserving segmented Hi-Z cull on the mirror's chunk run against the mirror's own
  depth, exact on every frame; (B) a scissor of the mirror to the texels the water can sample plus a
  rect cull of draws outside it. B was bounded by a GL-free twin: tight per-chunk fluid-vertex bounds
  and per-LOD-region water-sheet bounds, grown by the Y wave lift, clipped to the camera frustum and
  the fancy-water distance, projected through the mirror, then grown by the 0.08 UV tap offset, the
  clamp, the bilinear pair and a float-error margin. A `// TEMP-DIAG` GPU tap check (an atomic bound
  of every mirror texel the water pass read) found 0 texels outside it on render frames and on reuse
  frames whose region had not escaped. The measurements:
  - **Forced-render split** (every frame renders; 3 runs, 113 one-second windows; median ms GPU):
    sky 0.09, chunks 1.33, LOD 0.50, entities 0.00, clouds 1.56, sum 3.65. The windows rendered
    ~441 chunks (2.0M indices) and ~82 LOD regions (1.1M indices). Plain perf-fly rendered 67.6% of
    frames and reused 32.4% (2946 vs 1410). Its render-frame `reflect` samples have a median of
    3.85 ms, consistent with the forced sum. water.json: chunks 0.57, LOD 0.06, clouds 0.69,
    sum 1.69. clouds-mirror: chunks 1.76, LOD 0.22, clouds 1.45, sum 3.53.
  - **Hi-Z (A)**: dead. The mirror depth was read back every 30th render and tested with the exact
    conservative rect and max-depth test. Occluded chunk indices on perf-fly: median 0%, mean 0.33%,
    max 3.3% over 102 samples, and segmented at 1/8 and 1/2 a mean of 0.19%. Neither masking the
    depth outside the sample region to far nor clipping the boxes at the plane changed this.
    water.json: mean 1.8%. clouds-mirror: 0%. At F9's ~1:1 calibration that saves about 0.004 ms
    (water 0.01). The reason: the mirror looks up from below the plane, the clip discards everything
    under it, and what is left is terrain against the sky. Almost every chunk's rect reaches a
    sky texel (depth 1), so few chunks hide behind others.
  - **Scissor + rect cull (B)**: small, and not exact. The sample region covers a median 94% of the
    target on perf-fly (83% for this frame's water alone, the rest a superset for reuse frames).
    Only 0.15% of chunk indices (mean 1.8%) and 0% of LOD indices fall outside it, so the vertex
    work stays. A timing A/B in 4 s blocks gave 0.31/0.39/0.33 ms per run, but the blocks cover
    different flight legs. Matched by window against the all-off runs, the saving is a median of
    0.11 ms (mean 0.26, ~30 windows a side); water.json 0.14 (too few windows); clouds-mirror -0.02.
    It cannot be exact against HEAD. A reuse frame can sample texels the last render never drew
    when water is meshed or uploaded after it (escapes: perf-fly 0.24%, water 0.72%, clouds 0.37%
    of reuse candidates), and the tap check saw it happen on 3 of 6 escape frames. Refreshing on an
    escape keeps every other frame identical but shows a one-frame-fresher mirror there; that was
    never accepted, so B was dropped.
  - **FULL target**: perf-fly 0% for this frame's water and 0.44% for the superset, clouds-mirror
    0%, water.json 48%. All of water.json's are its low poses near the surface, where nearby water
    has mirror w near 0 and an unbounded mirrored UV; there the full target is correct, not a
    loose bound.
  Rejected without measuring: shrinking the viewport (changes the projection mapping), seeding the
  depth with the LOD first (reorders draws), and hardware clip planes in place of the `uClipY` discard
  (edge coverage not provably identical). The diagnostics, the bound twin and its tests were reverted
  and kept outside the tree. Where the mirror's time actually goes: chunk vertex and fragment work
  the depth test cannot cull, and the mirrored clouds (F7). F7 has since landed (landed): the mirror's
  cloud draw ranges fell 2.09 -> 1.55 ms median on perf-fly (F7's metric, the two sweeps only), and
  its chunk and LOD work is unchanged. Retry only with a cheaper mirror (lower reflection resolution is
  a setting, not a free cut).
- F5, an exact depth pre-pass for the opaque chunk pass (`TerrainPasses.RenderWorld`), gated out
  2026-11-01 before any permanent code (T1000 Max-Q, driver 597.06, Release, 1280x720; clocks
  300-1530 MHz, throttling to 765-915 MHz at 74-75 C late in the runs, which the per-frame interleave
  cancels; perf-fly `VOXEL_TIME=60`, leaf-backlight.json at 1100, grass-tint.json at 147). The rule was
  pixel-identical; the gate was a perf-fly worldPass GPU median saving of >= 0.4 ms or >= 15%, with no
  forest regression. No second GPU was available; the interleaved forest scenes stood in for it.
  - **Baseline** (HEAD cdb21b20, after F9): perf-fly worldPass GPU 2.625/2.535/2.655 ms, median
    2.625 (so the gate is 0.39 ms), CPU 0.58-0.60, frame 12.97-16.00 ms; leaf-backlight 2.79 GPU,
    grass-tint 3.15 GPU. The old 3.90 ms figure predates F9; F9's own record read 2.38.
  - **Overdraw** (`// TEMP-DIAG` `GL_FRAGMENT_SHADER_INVOCATIONS` and `SAMPLES_PASSED` around the
    opaque run, chunk-visible pixels from a depth readback every 30th frame): shaded invocations per
    visible pixel 4.23/4.44 on perf-fly (p10 2.2, p90 6.5; 99% of the frame is chunk-covered), 5.57
    leaf, 6.13 grass; samples passed per visible pixel 2.3-2.5 / 2.0 / 1.8. An atomic-counter build
    (early-Z off, so shares of rasterized fragments) put 13-19 rasterized fragments per visible pixel
    (early-Z plus F9's Hi-Z already reject ~70-78%), sway faces at 66-79% and cutout or partly
    transparent layers at 70-82% of them (23 of 68 atlas layers: 18 cutout tiles plus 5 with
    transparent texels). A pre-pass may write depth only from the other ~20-30%.
  - **Fading chunks** (they blend, so their depth history must stay HEAD's): perf-fly median 42-50 a
    frame (p90 151-167, max ~790), on screen in ~86% of frames, crossing the eye plane in 12%; the
    union of their conservative screen rects covers a median 36-41% of the frame (p90 ~0.7-0.77),
    and merged to at most 4 restore rects 60-63% (p90 ~0.95). leaf: 21 a frame, union 0.32, merged
    0.52, eye plane 9.5%; grass: 6, 0.05, 0.07, 5.7%. Only ~20% of perf-fly frames (30% leaf, 55%
    grass) could take an exact pre-pass with a 0.25 coverage cap, 34% at 0.5.
  - **The exact design evaluated**: a depth-only program built from `test-vertex.glsl` with
    `invariant gl_Position` (beside an equally invariant shaded program, `chunkShader` left alone for
    LOD, translucent and the mirror), a fragment that discards sway faces, water-flagged faces and any
    layer not fully opaque at level 0 or in `CutoutTiles` (an eligible-layer SSBO), the F9 segments
    run depth-only with the post-LOD depth saved and the merged fading rects restored before every cull,
    a final whole-run Hi-Z cull, then one shaded `DrawRange` of the run under the unchanged `LEQUAL`
    and blend; plain HEAD path whenever a fading box crosses the eye plane or the coverage is too high.
  - **G1, a cost-complete `// TEMP-DIAG` prototype** timed by `glQueryCounter` around the opaque run
    (median ms, frames with >= 50 commands). Modes: B HEAD, A the exact design, C its pre-pass alone,
    D HEAD's segments with a trivial fragment (sample, alpha test, albedo), E A without the save and
    restore blits (inexact, timing only). perf-fly in 4 s blocks, 3 runs: B 3.50/4.01/4.18, A
    7.98/14.56/14.63, C 1.94/2.57/2.61, D 1.50/1.78/1.73, E 3.31/3.54/3.60. perf-fly rotated per frame,
    2 runs: B 2.73/4.55, A 11.21/19.57, C 2.21/3.60, D 1.32/2.10, E 4.33/6.40 (E's small win in the
    blocks is scene-phase confounding, the paired frames contradict it). leaf per frame: B 3.48/3.53,
    A 10.40/10.64, C 2.15/2.21, D 1.50/1.53, E 4.67/4.88. grass per frame: B 4.39/4.58, A 9.26/9.97,
    C 2.66/2.64, D 2.04/2.29, E 7.22/6.86. So B - A was -4.5 to -15.0 ms on perf-fly and -4.9 to
    -7.1 ms on the forest scenes: G1 failed on every run, and the exactness proof (an in-frame bit-diff
    against HEAD's path) and the interleaved worktree gate were never reached.
  - **Why**: (1) depth can be primed only from the ~20-30% non-sway, non-cutout fragments, since
    leaves and plants dominate the overdraw; (2) after F9 has culled the hidden chunks, the pre-pass's
    full vertex stage and discarding fragment (C, 1.9-3.6 ms, 60-80% of the whole HEAD run) cost more
    than early-Z saves the shaded pass: even frames with no fading rects lost (perf-fly A 4.44 vs B
    3.84 per frame, grass 8.1-8.6 vs 5.8-6.2), and E lost 1.2-3.7 ms on every paired run; (3) the
    restores exactness needs are blits into the scene depth, after which the shaded pass costs several
    times more (per-frame perf-fly frames with rects: A 13.2 vs B 2.7 ms), apparently losing the
    hardware's coarse depth culling for the rest of the pass.
  - Rejected without building: drawing cutout and leaf draws after solid ones (that is the early-Z
    split above, and equal-depth ties between reordered draws make it unprovable) and an `EQUAL` depth
    func in the shaded pass (fading blends and depth ties break it).
  - Not a result, an untested lead: the fragment headroom B - D (1.4-2.4 ms perf-fly, 2.0-2.3 leaf and
    grass) does not rule out bit-exact fragment early-outs. Most terms in `test-fragment.glsl` are
    already branch-gated; the one exact zero gate found unused is skipping `SampleShadow` when `fSun`
    is 0 (every consumer of `shadow` is multiplied by `fSun` or a gate containing it). It helps only
    sun-sealed fragments, which F9 mostly culls, and FMA contraction could move bits on the lit path,
    so it needs its own bit-diff proof and gate before anyone acts on it (and "Not chasing" lists
    shader ALU cuts).
  The diagnostics and the prototype were reverted and kept outside the tree. Retry only with new
  evidence (a GPU without the blit penalty, or a far larger opaque, non-sway share of the overdraw).
- Fluid 16-slot chunk cache: no spike reduction (16 vs 256 slots identical); a per-tick cap freezes fluid.
- Mud 6-face gate: not outcome-equivalent (diagonal dirt can be wet).
- VSync and limiters, GL debug context, per-frame `GetError`, worker priorities (but see the mesh builders', 2026-12-31), uniform location
  lookups, indexed mesh upload: audited, not the problem.
- R3, half-res water scene copy: `RenderTargets.CopyScene` copies full-res depth unconditionally and
  that depth is needed downstream; only the color copy could shrink, inside a 0.09 ms waterPass, and
  it would blur everything seen through water. Closed 2026-09-20.
- C5, a bigger LodGen pool: 2-3 workers built LOD 1.26-1.31x faster but cost 18-30% of burst fps and
  slowed the full ring 5.0->6.1 s; a LOD build is column generation in disguise.
  `MaxConcurrentLodGenerations` stays 1; the lever was cheaper columns (G5).
