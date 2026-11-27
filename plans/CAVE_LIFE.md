# Cave life
> Guide: plans/README.md

## Status
Living caves: craftable climbable ropes and timber supports, scattered cobwebs, hanging vines near the surface, loam (dirt and
lush) caves under vegetated land, ice regions in the frozen caves, abandoned outposts carved into the caves (huts with loot,
galleries, light bridges, lanterns with fragile everfuel), open forest caverns deep under jungles, and a more visible hell.
Shipped: the rope, supports and climbing (docs/agents/player-systems.md "Climbing", content-blocks-items.md "Rope and
timber supports"), the scattered cave dressing (biomes.md "Cave dressing") and the abandoned outposts
(layers-and-structures.md "Abandoned outposts"), hell's ember glow (rendering.md "Realm layer fog") and the jungle groves
(biomes.md "Jungle groves"). What is left is follow-up work. Last updated 2026-11-27.

## In progress
Nothing.

## Open
- [ ] **`CL-7` Outpost follow-ups** - P2, M. Worm cracks from the hall into the caves around (a hall in solid rock is
  reached only through its galleries); more hut templates; a loopback `GameServerTests` case that a client sees an outpost's
  lanterns lit. **Hook:** `OutpostSites.Build`, `SpiderDenSites.BuildCracks`, `structures/outpost_*.json`.
- [ ] **`CL-9` Grove follow-ups** - P2, M. Report a grove's cells as `CaveBiome.JungleEcho` (fog, motes, mobs, chest tier; needs
  `CaveBiomes.At`/`Fill` and the jungle tube carve to agree, as `CaveEchoVolumes` does for the frozen and desert echoes), and a
  way in: a worm tunnel or a jungle shaft down to it (today a grove is met only where a cave happens to cut its wall).
  **Hook:** `JungleGroves.Build`, `CaveEchoVolumes`, `JungleShafts`.
- [ ] **`CL-8` Hell scenario coordinates** - P3, S. `visual-examples/hell.json` and its siblings still teleport to the old
  hell depth (y -430; hell's top is -601 since the barrier moved), so they film the overworld's deep caves. Re-find their
  spots. **Hook:** `visual-examples/hell*.json`, `HellLayers`.
- [ ] **`CL-6` Rope loopback case** - P2, S. A `GameServerTests` case: a remote player lengthens a rope and every client sees the
  chain. **Hook:** `GameServerTests`, `BlockSupport.TryChainEnd`.

## Reference
- An outpost's bridge plan costs about 0.14 s a site (it generates the chunks its galleries cross through the probe), measured
  2026-11-27 on the dev machine when a nearest-site search still built it for all 169 cells in reach (23 s). Sites are
  cheap and plans lazy since; keep any new site search off `OutpostPlans`.
- Every new worldgen stage here is Dynamic only: `WorldGenProfileIdentityTests` holds Legacy to a frozen snapshot.
- Loam is a dressing, not a `CaveBiome`: the echo cover (the top 8-14 blocks under a column) is plain by rule, the enum rides
  the wire and indexes the chest tiers, and `CellRule` decides lattice cells exactly, so a shallow loam biome would have
  touched all four for a look that needs none of them.
- Chunks are 16 wide and a dressing pass reads only its own chunk, so a cave face lying exactly on a chunk plane is missed
  (stone patches in a loam wall, frost stone in an ice glaze), as with the jungle echo's faces.
- The player flags byte (`NetPlayerFlags`) is full, so the climb pose of a remote player is derived from the mirrored cells
  instead of a flag; a ninth cosmetic state needs a second byte and a protocol bump.
