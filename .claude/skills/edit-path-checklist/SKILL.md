---
name: edit-path-checklist
description: Checklist of the hooks every block-edit path in CSVoxelEngine must call (fluid, leaf decay, gravity, saves, networking). Use when adding or changing any code that writes, removes, replaces or converts blocks, and when reviewing such a change.
---

# Block edit path checklist

Chunks are edited by many paths: mining, placement, blasts, felling, fluids/buckets, tree growth, leaf decay, multiblock convert/revert, network apply. Each must tell the side systems, or the world silently goes stale (water never flows, a canopy hangs forever). Work through this for **every** new or changed write path.

Existing call sites to mirror: `BlockEditor.RemoveBlock`, `BlockEditor.FellWood`, `BlockPlacer.TryPlaceBlockFromRaycast`, `BlockPlacer.PlaceBlockAtFace`, the `WorldItemUse` (`IItemUseWorld`) bucket/prime wrappers, `BlockInteractions.ToggleOpenCell`, `BlastCrater`, `TreeGrowthWriter`, `FluidManager.SetCellImmediate`, `RandomTickCells.Replace` (the random tick's one write), and on a server `World.Actions.BreakBlockFor` / `World.Actions.TryPlaceSelectedBlockAt` (a client intent replayed; they forward to `BlockEditor` / `BlockPlacer`).

## Always
- [ ] **Write through the raw writers.** `Chunk.SetBlockRaw` / `RemoveBlockAt` / `ClearBlockAt` set `ModifiedSinceSave`; a path that bypasses them is not saved. Every write that is not an owner of the state byte **zeroes it** (stale level/count/offset/thickness/hydration must never outlive the block). `PlaceBlockAt` with default state 0 also treats a fluid cell as replaceable.
- [ ] **Remesh the right chunks.** Border edits also dirty the face-adjacent neighbors. Single click edit: `ChunkManager.ImmediateRemesh*`, then `ChunkManager.MarkEditDirty(cell, previous, id, own)` for the rest (the light radius only when `ChunkCellCache.ChangesLightOrShadow`). Batches (fell, blast, multiblock convert/revert): `Chunk.RemeshAfterBatchEdit` / `MarkDirty`, one immediate remesh on the clicked cell at most. A simulation that edits by itself through these paths wraps the frame's edits in `ChunkManager.DeferRemesh()`, and every chunk meshes once, on the workers. Never a loop of immediate remeshes, never `MarkLightDirty` (the light reach) for a change that does not alter light or shadow. A simulation writing through `ChunkCellCache.Write(remesh: true)` gets the light reach for free, once per chunk a frame, when the swap needs it.
- [ ] **No GL calls off the main thread.**

## Side systems
- [ ] `FluidManager.ScheduleAround(cell)` (or `ScheduleBox(min, max)` for a batch), or water beside the edit never notices.
- [ ] `LeafDecayManager.ScheduleAround(cell)` / `ScheduleBox` next to it. It grows the box by `ScheduleReach` itself; callers pass only edited cells.
- [ ] **Gravity**: anything that can unsupport a `falls` block calls `FallingBlockManager.Disturb` on the edited cell (`CheckColumn` bottom-up for batches): it topples the block above and wakes the hanging ones beside it. Fluids never count as support, so fluid edits need no hook.
- [ ] **Needs-support** blocks above a removed cell pop through `BlockEditor.RemoveBlock` (`PopUnsupportedAround`).
- [ ] **Far LOD**: needs no hook. `Chunk.SetBlockRaw`'s `MarkModified` reports the chunk to the LOD scanner, which re-reads it.
- [ ] **Station block entities** (campfire, quern, kiln, casting): `NotifyBlockRemoved` when their block goes. Multiblocks: mining any of the 8 cells reverts the rest; a blast path relies on the `KilnManager.Update` integrity sweep.
- [ ] **Blasts skip fluid cells.** Mining never removes a fluid (only buckets do).
- [ ] **Loot**: drops roll through `DropManager.RollLoot` / `SpawnLoot` with the cell's state byte in `LootContext.State`, never a hand-built drop.
- [ ] **Multiplayer**: a client never writes a cell for real. A player-driven edit on a client is a prediction: it reports each changed cell through `World.Intents.BlockEdited` (staged in `ClientPrediction`) and then raises the action as a `World.Intents.IntentRaised` intent, which the server replays for that player through the same path with the player's `PlayerContext` (never the camera). A client world does not fell, topple, light explosives, roll loot, hand back station contents or simulate fluids/decay itself (guarded by `_clientMode`). Server-side changes reach clients by journaling raw writes (`Chunk.WriteHook`, the world's `ChunkManager.CellWrites`), so raw writers are the path to use; a new player action needs an intent kind and a server handler in `IntentReplay.ApplyWorldIntent` (OpenGLTest/src/Networking/ServerSide/IntentReplay.cs).
- [ ] **Unloaded chunks**: read cells with `TryGetCell`/`ChunkAt`, never `GetBlockGlobal`, which reports unloaded chunks as air. An unloaded read freezes a simulation; it never decays or mangles.

## Reviewer use
For each write path in the diff, tick every row or write why it does not apply. A missing row is a blocker, not a nit.
