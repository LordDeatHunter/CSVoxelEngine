# Far LOD from real blocks

## Status

Replaces the heightmap far LOD (terrain noise shell, column caps, surface overrides, `lod-edits.bin`, the instanced
tree proxies and their tile masks) with a voxel LOD downsampled from the world's real, final blocks: worldgen output,
saved chunks and live edits. Backlog origin: `M-29` in `TODO.md`. Last updated 2026-12-03.

The user's requirements, verbatim in spirit: the LOD is the actual final generated world, grouped into bigger
blocks (a placed ash wall seen from afar is an ash LOD cell); the world far out is generated slowly and passively
while the player stands somewhere; no terrain-only shell, no infinite vertical columns, no tree proxies; and no LOD
ever draws right next to the player (trees showing as LOD at spawn or after a teleport). LOD exists for performance,
so the new one must be cheaper to draw than the old (`lodPass` + `lodTrees` ~23 GPU ms on a T1000, PERF F27).

## In progress

- [~] **`L-1` Data layer** - P0, M. `Lod/Cells/`: the cell rules (`LodCellRules`: which blocks count as solid,
  fluid or clear, the representative block of a group), the per-chunk summary (`LodChunkCells`: 8x8x8 cells of 2
  blocks, with the 4- and 8-block levels derived from it), the per-column record and the store (`LodCellStore`:
  in memory, persisted per world under `lod/`), the background generator (`LodFarScanner`: nearest-first columns
  around every focus, a loaded chunk read live, else the save, else `IWorldSource.Fill`, never registering a chunk),
  and the stale-chunk queue every raw cell write feeds (`Chunk.MarkModified`), which replaces every per-edit-path LOD
  hook.

## Open

- [ ] **`L-2` Voxel region mesher** - P0, M. `LodRegion.BuildMeshData` meshes a region's cells (level 0: 2-block,
  1: 4-block, 2: 8-block) with face culling, per-cell AO, a coarse sky term from the cells above, one atlas tile per
  cell (the "giant block" look), biome tint from the lattice, leaves with the 253 fill flag and water sheets at the
  real fluid height. Vertices are grouped per chunk volume (column x cy) with a group table, so a pass can skip any
  chunk-sized piece. Region borders always emit their faces (no cracks between levels or against hidden groups).
  A region builds only once every column it covers has a record.
- [ ] **`L-3` Exclusive drawing and the near rule** - P0, M. A chunk-sized group draws only where (a) it is outside
  `LodNearHideChunks` of the camera horizontally, (b) its chunk is not loaded and meshed, and (c) no finer level's
  region covering it is loaded. Exactly one of {chunk, L0, L1, L2} draws per volume, so the old height biases,
  erosion and burial shells go. Fully visible regions stay one indirect command; straddling ones emit runs of
  visible groups. LOD draws after `worldPass`, so the depth test rejects it under the chunks. Shadow and mirror
  passes use the same visibility.
- [ ] **`L-4` Delete the old LOD** - P0, M. `LodMeshBuilder`, `LodFaceEmitter`, `LodSkyExposure`, `LodSurface`,
  `LodColumnCaps`, `LodEditState`(+reader, `lod-edits.bin`), every `LodTree*`/`LodProxy*` file, `LodFarRootCache`,
  `LodTreeGpuPool`, the `TREE_PROXY` shader branches and programs, the `lodTrees` profiler row, the canopy
  disturbed/added side tables if nothing else reads them, the per-edit-path `MarkEditedColumn`/`NotifyLodEdit`
  calls, and the tests that pinned any of it.
- [ ] **`L-5` Multiplayer** - P0, S. The server runs the scanner with every player as a focus and builds regions
  from its store; `LodNetCodec` drops the tree payload and carries the group table; bump `NetFraming.ProtocolVersion`;
  loopback test.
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
