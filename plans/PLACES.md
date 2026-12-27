# Places of interest
> Guide: plans/README.md

## Status

Ruins, dungeons and minibiomes beyond the first batch, plus the follow-ups that batch left. The batch shipped on
2026-12-02: five surface ruins and the burial barrow, the buried-dungeon engine (shaft and adit access) with the sunken
catacombs, goblin hideout (sleepers, map marks), collapsed mineshaft (linked to outposts) and deep forge hall, cenotes,
floating orchards, bigger lake islands and sky citadels (`docs/agents/layers-and-structures.md`, "Structure templates and
ruins", "Buried dungeons", "Sky citadels"). Last updated 2026-12-27.

## In progress

Nothing.

## Open

### Parked places (proposed, not picked for the first batch)

- [ ] **`PL-1` Beached shipwreck** - P3, S. A tilted plank hull on an ocean shore with a broken mast and a cargo chest.
  **Hook:** a surface template; needs a coast rule in `RuinPlacement.TrySurfaceGround`, which refuses water columns.
- [ ] **`PL-2` Fallen colossus** - P3, S. Broken statue pieces (a head, a hand, a pedestal) half sunk in savanna or desert.
  **Hook:** a surface template with `maxStep`, like `fossil_ribcage`.
- [ ] **`PL-3` Wayside shrine** - P3, S. A tiny roofed niche with a candle and an offering bowl, common breadcrumbs along the
  land. **Hook:** a surface template; may want its own denser cell than `RuinCellShift`.
- [ ] **`PL-4` Step shrine** - P3, M. A small stepped pyramid in jungle or desert, one inner chamber down a corridor.
  **Hook:** a shaft- or adit-access dungeon (`data/dungeons`) with a pyramid `entrance`.
- [ ] **`PL-5` Drowned temple** - P2, L. A pillared temple half sunk in ocean sediment, flooded rooms and a few air pockets.
  **Hook:** the dungeon engine needs an ocean-floor access and water-filled rooms (a room set whose air cells become water).
- [ ] **`PL-6` Surface minibiomes** - P3, M each. Giant mushroom grove (forest, taiga), petrified forest (savanna, desert,
  steppe), burnt woodland (forest, savanna). **Hook:** a hashed-patch generator like `CenoteGenerator`, plus a tree species
  or a palette swap through `TreeGenerator.SpeciesAt`.
- [ ] **`PL-7` Underground places** - P3, M each. Glowworm grotto (a still pool under glowing strands), lake hermitage (an
  underground lake with an island hut), root cavern (huge roots under big trees). **Hook:** `WorldGen/Features/Underground/`
  or a cave-biome dressing in `CaveDressing`.
- [ ] **`PL-8` Hell places** - P3, M-L. Bridge bastion (a fortress span over a lava cavern, the `P-64` hell fortress),
  titan's bones (a charred giant skeleton), ash geyser field, hanging cages over lava with a chest. **Hook:** the hell stamp
  path (`ChunkTerrainFill.StampHell`) and `HellHalls`; the bastion can reuse `SkyCitadels`' bridge rule.
- [ ] **`PL-9` Sky places** - P3, M. Airship wreck (a crashed hull on an island edge, its hold intact), sky beacon (a tall
  crystal-lamp spire with a cache). **Hook:** `RuinPlacement` sky templates, or a site like `SkyCitadels`.
- [ ] **`PL-14` More sky biomes** - P3, M each. Left over from the sky overhaul of 2026-12-27, kept by the owner. Indigo grove: wide, flat umbrella
  trees with navy leaves on dark ribbed trunks, over teal grass with pale feather plants, the crowns' undersides glowing
  faintly at night. Amber hollows: lumpy twin-topped trees with yellow leaves, honey-colored grass, hanging seed pods that
  glow like lanterns and can be picked. Sky reef: a coral reef without water, branching pink and orange coral trees, giant fans
  and tubes, shell ridges, polyps that puff the player upward. The owner found the old crystal land too hard on the eyes, so
  keep the colors muted. **Hook:** `SkyBiomes`, `SkyCover` for the ground, `SkyWoods` for the trees.
- [ ] **`PL-15` The bells answer** - P3, M. Ringing a sky pavilion's bell makes the nearest undiscovered sky home or hamlet answer
  with a distant bell and a beam of light, and marks it on the map. The bell rings already, nothing answers. **Hook:** the
  bell's ring on the server, the `/locate sky_home` and `sky_hamlet` search off the main thread, the map marks.

### Follow-ups of the first batch

- [ ] **`PL-10` Rope bridges and ladders** - P3, M. The citadel's bridges are plank decks with fence rails and the mineshaft
  climbs a rope, because no rope-bridge or ladder block exists. **Hook:** new blocks, then `SkyCitadels.BridgeCell` and
  `mineshaft_headframe`.
- [ ] **`PL-12` Forget a cleared hideout's mark** - P3, S. A hideout whose sleepers are all gone stays pinned. **Hook:**
  `DungeonDiscovery`, reading the beds' `SleeperBed.VacatedBit`.
- [ ] **`PL-13` Sky trees inside a citadel footprint** - P3, S. A tree's crown above a keep's template height can float after
  the stamp. **Hook:** `SkyTrees.Build` refusing a root inside `SkyCitadels` footprints (as `TreeGenerator` refuses cenotes).

## Reference

- Pre-existing test failures seen during the batch, failing on the tree before it too (not caused by it):
  `TowerPlacementTests.TheGeneratedChunksHoldEveryTowerCell` (a tower chest's seal bit), `WorldGenProfileIdentityTests.LegacyGenerationMatchesFrozenEaMaster`,
  `ChunkSaveStoreTests` (two `wholeFile: True` cases),
  `TreeWorldgenTests.EveryStampedWoodCellCarriesAGraphState`, `UnbreakableTests.AFelledTreeLeavesItStanding`.
  `GroundCoverLifecycleTests.AFlowWashesOutWorldgenPlantsWithoutLootButAPlayerPlacedOneDropsIt` failed once under load and
  passes alone.
- `tools/generate-map-icons.py --check` already differs on `tower_map.png` (likely hand-edited); do not re-run it.
