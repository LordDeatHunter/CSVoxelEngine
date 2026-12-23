# Trees: rework residue

> Guide: plans/README.md

## Status

The nine-phase tree rework is finished and its design lives in `docs/agents/trees.md` (`### Trees`, the tree
species schema); the history is in `git log` on `tree-rework`. Only the residue below is left, and
`TODO.md` mirrors it. Last updated 2026-12-21.

## In progress

Nothing.

## Open

- [ ] **`M-14` Wide-trunk residue.**
  - [ ] Cutting a wide core while its shells stand strands the crown for reactive growth. Felling itself is sound: no
    chopping order leaves wide wood floating (`TreeFellingTests.NoChoppingOrderLeavesWideWoodFloating`), so what is left
    is only that `TreeGraph.FromWorld` stops at the missing core and the crown above never grows again.

## Reference

### Worldgen cost baseline

Fixed flight-sprint fly-through `visual-examples/tree-perf.json` (forest, taiga, desert, 12 s each
after an 8 s settle), Release:
`cd OpenGLTest && VOXEL_DEBUG=1 VOXEL_TIME=147 VOXEL_SCRIPT=visual-examples/tree-perf.json dotnet run -c Release`,
reading the console line's `wgen` token (`WorldgenStats`, published by `FrameProfiler`).
Machine: 12 CPUs, Quadro T1000 Max-Q, GL 4.6 NVIDIA 597.06.

Last full capture (tree rework phase 9, median of three runs): **0.64 ms per generated chunk**
overall, **0.295 ms to grow one tree**, the tree stamp itself ~12 ms/s on the generation workers. Gate used for tree changes: no more than 25 % worse on
ms/chunk or grow ms/tree.

Baobab landmarks (2026-12-23): the fly-through gained a fourth leg over the seed-1337 savanna (300, -130),
heading +X. Three runs each of the parent commit and the branch, one at a time on a machine shared with other
sessions: medians overall **0.478 -> 0.569 ms/chunk** and **1.339 -> 1.325 ms per grown tree**; the savanna leg
alone **0.197 -> 0.249 ms/chunk** and **0.322 -> 0.348 ms/tree** (the baobab is a bigger grow than the stone pine).
The run-to-run spread (savanna leg 0.18-0.37 ms/chunk on the parent alone) is wider than either gap, so these sit
inside the noise; `TreeGenerator.YieldsToLandmark` only checks neighbors whose hash is below the candidate's
own, already under the density, so its scan costs a few thousand hashes per baobab candidate.

- Cell batches (64x64 XZ) are the cache unit: ~25 misses/s while flying, rotations equal misses
  divided by the 84-insert generation budget (capacity 336 / 4 generations), which is ordinary
  turnover. Forest batch ~21 trees, ~5250 cells (~82 KB); taiga ~79 trees, ~18400 cells (~288 KB);
  capacity 336 bounds an all-taiga cache near 95 MB.
- Duplicate batch builds (two threads on the same cell) are gone since PERF G17 (2026-12-04): the chunk and LOD
  workers share a miss (`SharedCacheBuilds`), and the console's `shared` token counts the batch misses served by a
  peer's build. The miss path of the main thread, which never joins, is unchanged.
- Every tree is grown twice on the near side (solo as a neighbor obstacle, again in its batch);
  the far rings grow nothing, which more than pays for it.
