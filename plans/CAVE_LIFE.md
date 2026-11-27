# Cave life
> Guide: plans/README.md

## Status
Living caves: craftable climbable ropes and timber supports, scattered cobwebs, hanging vines near the surface, loam (dirt and
lush) caves under vegetated land, ice regions in the frozen caves, abandoned outposts carved into the caves (huts with loot,
galleries, light bridges, lanterns with fragile everfuel), open forest caverns deep under jungles, and a more visible hell.
Shipped: the rope, supports and climbing (docs/agents/player-systems.md "Climbing", content-blocks-items.md "Rope and
timber supports") and the scattered cave dressing (biomes.md "Cave dressing"). Last updated 2026-11-27.

## In progress
Nothing.

## Open
- [ ] **`CL-3` Abandoned outposts** - P1, L. Hashed 256-block sites: a carved hall on posts and beams, 2-4 hut templates (kind
  `outpost`, some with an `outpost_chest`), mine galleries that turn into plank bridges over open cave, lanterns, ropes down from
  bridge edges planned through `CaveTerrainProbe`, `/locate outpost`. **Hook:** new `WorldGen/Outposts/`, `StructureStamper`,
  `SpiderDenSites.ShellDistance` (to be shared as a warped oval).
- [ ] **`CL-4` Jungle groves** - P2, M. Wide flat-floored caverns 40-90 blocks under jungle, reported as JungleEcho, with mud and
  grass floors, ponds, glow ferns, vine curtains and small trees. **Hook:** new `WorldGen/Caves/JungleGroves.cs` after
  `Stage.JungleShafts`, `HellTrees` as the tree pattern.
- [ ] **`CL-5` Brighter hell** - P2, S. Longer fog reach, a hell ambient floor through the eased `_hellT` in `FrameLighting`, more
  glowing accents per `HellBiomePalette`. **Hook:** `SkyConfig.Hell*`, `LayerClimate`, `WorldGen/Hell/`.
- [ ] **`CL-6` Rope loopback case** - P2, S. A `GameServerTests` case: a remote player lengthens a rope and every client sees the
  chain. **Hook:** `GameServerTests`, `BlockSupport.TryChainEnd`.

## Reference
- Every new worldgen stage here is Dynamic only: `WorldGenProfileIdentityTests` holds Legacy to a frozen snapshot.
- Loam is a dressing, not a `CaveBiome`: the echo cover (the top 8-14 blocks under a column) is plain by rule, the enum rides
  the wire and indexes the chest tiers, and `CellRule` decides lattice cells exactly, so a shallow loam biome would have
  touched all four for a look that needs none of them.
- Chunks are 16 wide and a dressing pass reads only its own chunk, so a cave face lying exactly on a chunk plane is missed
  (stone patches in a loam wall, frost stone in an ice glaze), as with the jungle echo's faces.
- The player flags byte (`NetPlayerFlags`) is full, so the climb pose of a remote player is derived from the mirrored cells
  instead of a flag; a ninth cosmetic state needs a second byte and a protocol bump.
