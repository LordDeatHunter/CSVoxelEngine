# Far LOD from real blocks

## Status

Replaces the heightmap far LOD (terrain noise shell, column caps, surface overrides, `lod-edits.bin`, the instanced
tree proxies and their tile masks) with a voxel LOD downsampled from the world's real, final blocks: worldgen output,
saved chunks and live edits. Backlog origin: `M-29` in `TODO.md`. Last updated 2026-12-27 (the outermost ring and the piece culling landed; L-2..L-6 on 2026-12-04).

The user's requirements, verbatim in spirit: the LOD is the actual final generated world, grouped into bigger
blocks (a placed ash wall seen from afar is an ash LOD cell); the world far out is generated slowly and passively
while the player stands somewhere; no terrain-only shell, no infinite vertical columns, no tree proxies; and no LOD
ever draws right next to the player (trees showing as LOD at spawn or after a teleport). LOD exists for performance,
so the new one must be cheaper to draw than the old (`lodPass` + `lodTrees` ~23 GPU ms on a T1000, PERF F27).

## In progress

Nothing.

## Open

- [ ] **`L-7` Hell and deep views** - P2, M. The band scanned per column is the surface realm plus the sky layers;
  a focus below the barrier should scan the hell layers around it instead.

- [ ] **`L-8` A faster far ring** - P2, M. The first fill of an 8192-block world takes about 13 minutes on four lowest-priority threads
  (4096: 3, 6144: 7), after the first 45 s in which the same threads record the finer rings out to 1024 blocks, and allocates some 210 MB a tile, spread over dozens of sky and tree builders. **Hook:** `DistantTerrainFill`: pooled
  scratch in the island body builders first, then a cheaper verdict on which chunk rows of a column hold anything.
- [ ] **`L-9` Shadows of high islands on the whole land** - P3, S. The far shadow pass drops a region whose box lies nearer the sun than the
  light's frustum, though the map would take it (`ShadowCascade.DrawnVolume`). Testing regions and chunks against the drawn volume adds
  those shadows, at the price of more casters. **Hook:** `ShadowPass.RenderFarCascade`.

## Reference

- **Levels** (2026-12-27): cells of 1 (chunks), 2, 4, 8 and 16 blocks to 256, 512, 1024, 2048 and up to 8192 blocks: the owner's
  ladder. Every size has a band of its own, no narrower than the one before, and none is ever thinned to save vertices (F27's edges, 320
  and 768, left the 2-block cells a 64-block sliver, and the land seemed to jump from 1 to 4). A chunk is 16 blocks, so the 16 step is "a chunk a block". A 32 step was not needed: at 8192 blocks a 16-block cell is still about the size on screen that an 8-block
  one is at 4096, and what limits the distance is the time worldgen takes to fill it, not the drawing.
- **Traps of culling parts of a region**: a light's depth starts at -1 in the clip volume and at 0 in `Frustum`, so slabs tested with the
  light's frustum lost the shadows of islands the whole-region test had kept. Compare captures with the culling off before trusting one.

- **Cell rules** (one place, `LodCellRules`): `MapColors.KindOf` decides clear / solid / fluid (plants, torches and
  air are clear). A 2-block cell is solid when at least `LodSolidMinOf8` of its 8 blocks are (2: keeps 1-block
  trunks, walls and floors), fluid when not solid and fluid blocks dominate, else air. A coarser cell applies the
  same rule to its 8 child cells. The representative block is the most common among the group's exposed members
  (a member with a non-solid above), falling back to the most common overall, so grass tops stay grass, snowed ground is
  snow (`LodSnow`: a layer turns the block under it to snow and itself to air, across the chunk border too; the mesher gives a snowed cell's sides the block under it) and cliff
  faces turn stone below them.
- **Band per column**: from one chunk under the lowest surface of the 3x3 column neighborhood up to the first all-air
  chunk above `MaxHeight` plus tree reach, plus the sky layers' chunks. All-air chunks are not stored.
- **Cost** (scout, 2026-12-03): a warm surface chunk fill is 1-3 ms, a column 0.2-0.4 ms; the scanner runs on one
  below-normal thread so it never competes with the near ring's four chunk workers. Estimated full coverage to 2048
  blocks: minutes once per world, nearest first, then persisted.
- **Traps**: the scanner must be stopped and joined before `WorldSeed.Apply` (like `ChunkGenerationWorker.Stop`);
  it must use `IWorldSource.Fill`/`GetColumn`, never `GeneratedWorldSource`, so imported maps and test worlds work;
  `WorldgenStats` counts its fills in the `wgen` token; never call `ChunkManager.QueueChunk` from it (registers).
