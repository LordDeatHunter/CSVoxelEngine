---
name: partial-block
description: Checklist and traps for adding a block that is not a full cube in CSVoxelEngine (a stump, slab, hollow log, mold, anvil): model, hitbox, the place and break pop and crack overlay, selection, AO and light, drops, and block-entity state riding on it. Use when adding any low, thin or multi-box block, or when such a block looks wrong while being hit, targeted or lit.
---

# Partial blocks (anything that is not a full cube)

The reference implementation is the **tree stump** (`stump.json` model, `<species>_stump.json` blocks, `TreeStump`, `StumpManager`); the older ones are `oak_planks_slab`, `hollow_oak_log` and the molds (whose hitbox list traces the model, the pattern to copy for any tapering or multi-box shape). Copy their JSON before inventing fields.

## Block JSON

- **Model stays inside its cell** (`from`/`to` 0..16). A "wider than a block" look is impossible; flare inside the cell instead.
- **Textures are cropped, never stretched**: a partial face samples the lower part of its tile. Name every face's texture explicitly.
- **`hitbox` must match the model** in cell-local 0..1 (a 5 px stump is `max y 0.3125`). The outline, the raycast and `collidesByHitbox` all read it. Several boxes merge into one outline.
- Set **`castsAO: false`** (a low block must not darken the floor around it) and keep `light.passes` at its default `true`.
- **`hasItem: false`** for a worldgen- or event-made block, and give it a **`loot/<block name>.json`** table (or `loot: none`); a block without one drops itself, which has no item. Use `pickAs` when a middle-click should pick another block.
- A block that follows the state byte (`facing`) needs its model and hitbox authored facing north; see `hollow_oak_log.json`.

## The traps that bit us

1. **Selection goes through the hitbox, so the ray misses a low block aimed at its cell middle** and hits whatever is behind it. Aim tests and scenarios at the block's *top* (`cell + (0.5, hitboxTop - 0.1, 0.5)`), never `Front + 0.5`.
2. **Tall grass is targetable.** A click on a stump through grass hits the grass cell. A scenario must aim from above (`pitch` about -60 or steeper) or clear the grass.
3. **The place and break pop is the cell's own chunk geometry, so a new block or renderer needs no pop work.** `BlockPopGeometry` meshes the popping cell with `CellMesher` (the chunk build's resolve and padded snapshot, then `VoxelEmitter`, the per-cell emitter dispatch the chunk build runs) and grows it; `SelectionPasses.RenderBlockPop` only streams it. Whatever the chunk draws for the cell, tiles, facing, tint, a beam's stubs, a chopped bite, is what pops. Never rebuild a block's look for the pop from hitboxes, `FaceTiles` or per-renderer rules: that reconstruction is what kept popping blocks in the wrong tiles (the support beam wore its end grain on all four sides). A new renderer goes into `VoxelEmitter` like the others and the pop follows; `BlockPopGeometryTests.EveryBlocksPopAtRestIsItsCellsChunkMesh` checks every poppable block against the real chunk mesh. A block another pass draws (a chest) pops as its state's static model, and only `BlockPopGeometry.CanPop` decides what never pops (a quern, a multiblock, a fluid, a stack being placed).
4. **The pop grows the geometry about its own bounds** (`BlockPopGeometry.Grow`). Growing about the cell center sinks a low block's top under the still-drawn chunk mesh, so only the sides seem to pop. Do not reintroduce a fixed `(0.5, 0.5, 0.5)` center.
5. **Check the pop with a survival scenario** (`visual-examples/stump-hit.json`): `creative` off, a `mine` of about 0.35 s, one `screenshot`. A creative `mine` breaks the block at once and shows no pop.
6. **Block-entity state keyed by the cell** (a log on a stump, a quern's top) must be swept when the block stops being that block (`StumpManager.Update`), and must ride the station snapshot and `stations.json`; see `StumpManager` for the full set (`StationNetCodec`, `StationSaveData`, `WorldPersistence`, a `NetFraming.ProtocolVersion` bump).
7. **Replacing a cell during a batch edit** (felling, blasts) goes through `Chunk.ReplaceBlockAt`/`ClearBlockAt` and the caller remeshes; run the `edit-path-checklist` hooks.

8. **A multi-element model needs one hitbox per element (or per outline-relevant segment), not one bounding slab.** The outline and the break overlay draw the hitboxes; with a single box over a tapering shape (stalagmite, stalactite) the outline is a full-height column, "extending to the full block". Several boxes outline the segments, the way the molds do. Author each box from the model's `from`/`to` divided by 16 and keep the model's comment and the block's `hitbox` pointing at each other.
9. **Audit every non-cube block with the same check.** A model's element bounds must equal its hitbox union, and a model of several elements needs several boxes. Intentionally loose aim boxes (crossed plants, torches; every `model` block pops as its model, so the box only drives the outline and the aim) and bounding boxes of a single-box model are fine; anything else is the stalagmite bug in the outline and the crack overlay. The rule test to copy is `AFormationsHitboxesAreItsModelSegments` (`CaveLifeTests`): every baked quad vertex lies inside some hitbox and no box reaches past the model.
10. **A facing or multi-face block drawn by something other than the chunk mesh (a chest, drawn from a Blockbench model) pops as its static twin (`BlockPopGeometry`: the static model of its state), so every face of the twin needs the art the world draws there.** A chest's twin once shared one `#side` tile across the back, both walls and the underside, so a hit swapped those faces' planks for another layout and gave the bottom a frame it never had ("textures rotating"). Compare the block at rest and mid-hit from every side, front, back, both walls, top and bottom, not just the front; give each face its own variable and tile (`tools/generate-chest-textures.py` cuts six per chest), and keep a rule test that no two faces share a tile (`EveryFaceOfAChestsStaticModelWearsItsOwnTile`).

## Verify

`visual-verify` skill: a scenario that films the block at rest, being mined in survival (the pop) and in whatever interaction it has. Placeholder tiles go in `USER_TODO.md`.
