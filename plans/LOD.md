# Far LOD from real blocks

## Status

Replaces the heightmap far LOD (terrain noise shell, column caps, surface overrides, `lod-edits.bin`, the instanced
tree proxies and their tile masks) with a voxel LOD downsampled from the world's real, final blocks: worldgen output,
saved chunks and live edits. Backlog origin: `M-29` in `TODO.md`. Last updated 2026-12-04.

The user's requirements, verbatim in spirit: the LOD is the actual final generated world, grouped into bigger
blocks (a placed ash wall seen from afar is an ash LOD cell); the world far out is generated slowly and passively
while the player stands somewhere; no terrain-only shell, no infinite vertical columns, no tree proxies; and no LOD
ever draws right next to the player (trees showing as LOD at spawn or after a teleport). LOD exists for performance,
so the new one must be cheaper to draw than the old (`lodPass` + `lodTrees` ~23 GPU ms on a T1000, PERF F27).

## In progress

- [~] **`L-2`..`L-5` Voxel regions, exclusive drawing, old LOD removed, multiplayer** - P0, L. Landed in code:
  `LodVoxelMesher` meshes a region from the store (null until every column is recorded; the region waits in
  `LodRegionClaims._waiting` until `MarkColumnChanged`), groups per chunk volume in Z order (`LodGroup`), and
  `LodCoverPass` draws a group only outside `LodConfig.NearHideChunks`, where no real chunk shows in full and no
  faded-in finer region covers it (`LodRegion.OpaqueRuns`/`WaterRuns`, one indirect command per run, back faces
  culled). The heightmap shell, column caps, surface overrides, `lod-edits.bin`, tree proxies, `TreeCanopy` and every
  per-edit-path LOD hook are deleted. The server builds from its store, refuses a region it has not scanned yet and
  invalidates the regions of every changed column; the wire carries the group table (protocol 136). Left: the old LOD
  tests and the docs that still describe the old system, the loopback test, and `L-6`.

## Open

- [ ] **`L-6` Measure and verify** - P1, S. Perf-lab worldgen and the shore pose, interleaved against the old LOD
  (PERF F27); a `VOXEL_SCRIPT` scenario that places an ash wall, flies away and screenshots it; a spawn scenario that
  screenshots the first frames for LOD near the player.
- [ ] **`L-7` Hell and deep views** - P2, M. The band scanned per column is the surface realm plus the sky layers;
  a focus below the barrier should scan the hell layers around it instead.

## Reference

- **Cell rules** (one place, `LodCellRules`): `MapColors.KindOf` decides clear / solid / fluid (plants, torches and
  air are clear). A 2-block cell is solid when at least `LodSolidMinOf8` of its 8 blocks are (2: keeps 1-block
  trunks, walls and floors), fluid when not solid and fluid blocks dominate, else air. A coarser cell applies the
  same rule to its 8 child cells. The representative block is the most common among the group's exposed members
  (a member with a non-solid above), falling back to the most common overall, so grass tops stay grass and cliff
  faces turn stone below them.
- **Band per column**: from one chunk under the lowest surface of the 3x3 column neighborhood up to the first all-air
  chunk above `MaxHeight` plus tree reach, plus the sky layers' chunks. All-air chunks are not stored.
- **Cost** (scout, 2026-12-03): a warm surface chunk fill is 1-3 ms, a column 0.2-0.4 ms; the scanner runs on one
  below-normal thread so it never competes with the near ring's four chunk workers. Estimated full coverage to 2048
  blocks: minutes once per world, nearest first, then persisted.
- **Traps**: the scanner must be stopped and joined before `WorldSeed.Apply` (like `ChunkGenerationWorker.Stop`);
  it must use `IWorldSource.Fill`/`GetColumn`, never `GeneratedWorldSource`, so imported maps and test worlds work;
  `WorldgenStats` counts its fills in the `wgen` token; never call `ChunkManager.QueueChunk` from it (registers).
