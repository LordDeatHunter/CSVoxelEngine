# Inventory, equipment, chests and ruin loot
> Guide: plans/README.md

## Status
Last updated 2026-12-31. Design settled with the user on 2026-11-07; `I-1` (gear core), `I-2` (armor, modifiers, rarity,
sets), `I-4` (chests) and `I-5` (ruins) are done; `I-3` is partly done. Tracks gear (armor and accessories with rarity and
rolled modifiers), chests and ruins that hold loot. One phase per prompt: implement it, update this file, stop.
The gear tab, equipment panel and chest panel build on the list-based UI kit (see "List-based UIs" in `docs/agents/rendering.md`).

## In progress
Nothing.

## Open

### Phase 3: visuals and wire
- [ ] **`I-3` Visible accessories and equipment preview** - P1, M. Worn armor and eyewear are drawn; no other accessory is
  (none is flagged `visible`). Draw accessories flagged `visible` and add a DevStudio equipment mode. Follow the wearable
  model conventions in docs/agents/player-systems.md.
  **Hook:** `PlayerPasses.DrawPart`, `ShadowPass`, `EntityPreviewState`/`PlayerPreviewState`.

### Future
- [ ] **`I-6` Equipment slots that grow with milestones** - P3, M. Needs its own brainstorm; not in scope for I-1..I-5.
  I-1 keeps slot counts in data/config so this stays possible.

## Reference
- **Decisions.** No durability on gear. No inventory sorting: the inventory is pooled counts with no order to sort. Stats
  gear may change in v1: max health, max mana and mana regen, move speed,
  mining and attack speed and damage. Chest sizes come from block JSON. Gear uses a new pool because only the
  Tools pool carried per-instance components then.
- **Code facts (2026-11-07).** `Inventory` pools: blocks and misc are counts, tools a list. Since
  2026-12-26 the caps belong to the tabs, not the pools: 2048 blocks (lanterns included), 32 tools (the stackable pickaxes and
  weapons included), 2048 materials (`Inventory.RoomOf`);
  `ItemStack` holds struct components (`StaffComponent`, `CrucibleComponent`); `ItemStack.Enchantments` is saved but
  unread. The inventory wire form is the same JSON as `player.json`, so new `PlayerSaveData` fields sync for free.
  Every player hit ends at `PlayerHealth.TakeDamage`; mob damage in singleplayer is billed in
  `MobDirector.BillLocalPlayer`. `LootTable.Roll` uses `Random.Shared` and `LootContext` has no seed.
- **Verification.** Tests assert rules only: armor floor and per-source minimum, modifier roll determinism per seed,
  set thresholds, chest save and net round trip, seeded lazy loot equal on break and on open, stamps equal across chunk
  seams, `HandledComponentTypes` coverage. Loopback `GameServerTests` for equipment sync and two players in one chest.
  Scenarios with `VOXEL_TIME=147` for gear, chests and each realm's ruin.
