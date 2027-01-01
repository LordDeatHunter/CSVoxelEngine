# Biomes

The climate grid, terrain shape, relief, water bodies, cold weather, vegetation, scenery and the cave biomes. Checklist: the `biome-worldgen` skill.

## Biomes

Eleven biomes (`WorldGen/Biome.cs`; new values are appended, never inserted, since the ordinals ride
`ColumnFileCodec` and index `TreeGenerator.SpeciesByBiome`; the network column sends heights,
water level, corner climate and sky frost, not biome bytes). **Ocean** is a
flooded basin ramping from a sandy shore down to bare stone. The original land biomes sit on a **3x3
climate grid** of temperature (cold / temperate / warm) and humidity (dry / semi-dry / wet),
`BiomeClassifier.Classify`:

|               | wet    | semi-dry | dry    |
|---------------|--------|----------|--------|
| **cold**      | taiga  | taiga    | frozen |
| **temperate** | forest | steppe   | steppe |
| **warm**      | forest | savanna  | desert |

**forest** (smooth rolling grass hills with flat valleys), **desert** (dunes of sand over
sandstone), **taiga** (a snowy spruce wood), **frozen** (a tundra: permafrost under the snow, over
stone, with sparse dead shrubs, leafless snags and occasional ice; in a Dynamic world rough cracked plains, spiky ranges
and blocky massifs, see "Frozen wasteland shape"), **steppe** (an open, dry-tinted grass plain with scattered dead trees) and
**savanna** (a dry grassland of umbrella-crowned stone pines and cotton). Forest needs wet air, so
the dry axis reads desert -> steppe -> tundra and the warm row forest -> savanna -> desert: no strip
of forest ever stands between sand and snow. Selection is a pure function of (x, z) from
low-frequency noise — continentalness (low = ocean) plus temperature and humidity, which are read
**only** through `BiomeClassifier.SampleClimate` (the one reader of the two noises) while choosing a
biome, the worldgen features that follow from it and the grass/foliage tint
(`TerrainGenerator.Climate`, see "Biome-tinted grass and leaves") — in `BiomeClassifier.BiomeWeights`
(forwarded by `TerrainGenerator.BiomeWeights`); `TerrainGenerator.BiomeAt` classifies the result.
`SampleClimate` **domain-warps** the sample position before reading either noise, with one shared
OpenSimplex2 warp (`TerrainNoise.ClimateWarp`, seed offset 151, `WorldGenerationConfig.ClimateWarp*`;
the amplitude is a FastNoiseLite `SetDomainWarpAmp` value, not blocks), so every climate border bends
and wanders instead of tracing the raw noises' smooth blobs, and the biome, the cold and warm weights,
snow and ice, the tint, the grade and the aurora all read the same warped sample
(`BiomeClimateTests.EveryClimateReaderSeesTheOneSample`); never warp anywhere else. The warp is exactly
zero at the origin, and its stretch budget is a Lipschitz bound of 2: a unit step in the world moves
the warped sample by at most 2, while the
desert/snow separation below is the tighter limit on how strong it may be. The warp (with
`TemperatureFrequency` lowered to make room for it) re-laid every seed except the origin: existing
saves regenerate their unmodified chunks under the new climate, so old worlds show seams at the edge
of their edited chunks.
**Jungle** (`Biome.Jungle = 7`, a rainforest lowland) is the hot, soaked corner carved out of the warm, wet forest arm, never a new
grid cell: `Classify` takes `Jungle` where `warm >= 0.5`, the air is wet, and `JungleOf(t, h) = min(HotOf(t), SoakOf(h)) >= 0.5`
(`TemperatureHotStart/End` 0.30..0.52 above the warm ramp, `HumiditySoakStart/End` 0.10..0.34 above the semi-dry ramp, both
read through `SampleClimate`). Its only neighbors are forest, savanna and ocean, so the desert/snow separation is untouched, and the
origin (raw climate exactly 0) stays forest. `BiomeWeights` also returns a smooth `jungleWeight` (`JungleOf` times the land
share, exactly 0 elsewhere), which `LandHeightCore` multiplies into the hill scale by `JungleHillReduction` for a gently rolling
lowland (an exact identity where the weight is 0, so no other biome moves). The jungle uses the grass-over-dirt fill and the
grass-tuft gate; its floor is **mud** (`JungleMud`, seed offset 188, `JungleMudFrequency/Threshold`) in noise patches laid by
`ColumnCache.GenerateColumn` over jungle columns only. Under Dynamic its canopy is the `mahogany`
(about 32 tall, spacing 2, `dynamicDensity` 0.13) with the emergent `jungle_giant` (about 45) over it, both hanging jungle vines
(see "Trees"); Legacy keeps the old `jungle_tree`. The Dynamic floor skips the grass patch gate
(`WorldFeatureConfig.DynamicJungleCoverDensity` of its columns grow cover, the jungle's `DynamicGroundCover` row leaning to
tall ferns and bushes) and `JungleBushGenerator` plants a bush at `JungleBushChance` of its eight-block sites. The dragonfly's
haunt widens to the whole jungle (`WildlifeSpawnRule.AnywhereBiomes`). The grass and foliage tint already read the climate's warm,
wet corner, so the jungle needed no palette row of its own. Its animals are the corpse bloom and, rarely, the giant centipede (whose home is the underground jungle, see "The insects' home" in `entities.md`; both jungle-only wildlife species, see "Corpse Bloom" and "Giant
Centipede" in `entities.md`) beside the dragonfly; the centipede's physical body is `P-63`.
Framed in `visual-examples/jungle.json` (aerial canopy, canopy level, floor with vines, up the trunks, a bloom and a centipede; seed 1337 grows a natural giant at (4004, 811), ground y 32).

**River country** (`WorldGen/RiverCountry/`, tuning `RiverCountryConfig`, switch `RiverCountry`, Dynamic only). About half of
every jungle, in broad regions, is low open land cut by winding rivers. It is no biome of its own: `JungleRivers.Weight` (0..1, a
grid of cached nodes 16 blocks apart: a province noise, offset 641, times the jungle climate's share, off sea cliffs, the
volcanic province and the spawn clearing) blends it into the dense jungle, and `IsAt` (the weight past `Line`, frayed by a per-column roll) says which columns
wear its ground, plants and trees. Every term is exactly neutral at weight 0.
- **Land**: `ReliefKept` sinks the highland, cordillera and tableland masks, the craggy and the extreme ranges away inside it
  (`TerrainRelief`, `TerrainShelves`, `CraggyRanges.Gate`, `ExtremeRanges.Profile`) and the funky terrain with them (its bands start
  just past a channel and would cut through the low bank), so it lies as a basin among the hills; hills and swell flatten too.
  The weight's nodes therefore read noises only, never a height or a relief mask.
- **Rivers** are the world's own (`WaterBodies.RiverRidge`), whose rarity mask `Opening` lifts there once the relief is gone, so
  levels, valleys, banks, mouths, the seal and every rule that keeps off a river hold unchanged. `WithArms` joins in side arms (the same
  field shifted by a noise, offset 642, at the river's own level) and narrows a river to a head where the country alone lets it
  run. `BedDepth` lays runs, pools and **fords** (one block of water) by the pool noise, `IslandRise` small islands by
  the braid noise.
- **Shores**: `WithShore` slopes the floodplain from just over the water up to the bank, narrow on the outside of a bend and wide on
  the inside (`BuildBend`, the curvature of the river's line on an 8-block grid). It only lowers land and never under the level.
  `GroundAt` tells `ColumnCache` what such a column wears (`ColumnData.RiverGround`): `jungle_mud` out to a ragged edge, grass above, no sand.
  `MirePits` lays `deep_mud` in some of the mud, a small pit in a chunk column at most, so a river is always reached on foot.
- **Plants** (`RiverCountryFlora`, stage `RiverCountry` before the jungle bushes; `DynamicGroundCover` leaves its columns out and the bushes stand
  sparser): lily pads or `water_hyacinth` rafts over the shallows, reeds and seagrass, `taro` on the mud, one-kind drifts of
  `fire_lily`, `river_orchid` and `blue_ginger`, `fan_palm`, ferns and grass. Its fallen logs are the `mossy_hollow_log`.
- **Trees**: `jungle_giant_river` and `mahogany_river` only (`worldgen.riverCountry`, see `trees.md`).
It covers 53% of the jungle on seed 1337 and 51% on seed 42. Its cost is in `plans/PERF.md` (2026-12-28).
`JungleRiversTests` (no bank under the water it holds, three seeds). Filmed by `visual-examples/jungle-rivers.json`
(`VOXEL_TIME=147`), the plants by `jungle-river-plants.json` (a flat test world).

**Swamps and mangroves** (`Biome.Swamp = 9`, `Biome.Mangrove = 10`; Dynamic only, the Legacy weights are exactly 0) are
low-lying wetlands in their own classes (`WorldGen/Wetlands/`, tuning `WetlandConfig`). `Wetland.Weights` reads the
`SampleClimate` sample and a wetland province noise (seed offset 411, `ProvinceFrequency` 1/1600): the swamp is
`min(swampProvince, wet, not cold)`, the mangrove `min(mangroveProvince, wet, warm, coast)` where `coast` ramps up with the
folded ocean weight (`MangroveCoastStart/End`), both times the land share, the Dynamic spawn clearing and a lowland mask
that fades them out over the relief's highlands, cordilleras and tablelands (pure noise masks, never a height read),
and they fade out on a sea cliff coast (`SeaCliffs.Region`), which owns its sunk sea floor and plateau. `Classify` takes
`Mangrove` then `Swamp` at weight >= 0.5 on non-cold, wet air after the charred check, and `DitherBiome` dithers their borders.
`LandHeightCore` pulls the height (after the shore clamp, before the archipelago shelf) toward a sea-level hummock profile
(`Wetland.Shape`: hummock noise 412, `SwampLevelBias`/`MangroveLevelBias`, `*HummockAmplitude`, never deeper than
`MaxPoolDepth` under the sea) by the weight's `ShapeShare` and a lowland-height fade, an exact identity where both weights
are 0. `WaterBodies.WaterLevelFor` raises a wetland column's level to the sea level, so every dip is a shallow pool (never
a dry pit) (a river through a wetland, big ones included, cuts its bed no deeper than `MaxPoolDepth` either), and the wetlands count as surface water, so ravines and canyons stay out. `ColumnCache` gives a mangrove an all
mud surface and the swamp mud in noise patches (413) over grass, with mud for its beach. Trees: the `swamp_oak` (a dark,
low oak hung with `hanging_moss`) on the hummocks and the wading `mangrove` (see "Trees"). `WetlandFlora`, a stage after
the lily pads, adds pool lily pads and reeds, bank reeds, ferns, tall ferns and grass, and mangrove root tangles
(`mangrove_roots`) on the water surface beside the mangrove's wood. Their grass and leaves wear the tint's marsh row (see
"Biome-tinted grass and leaves"), their atmosphere is `AtmosphereConfig.Swamp/Mangrove` (a misty olive haze), and the
frog, dragonfly (anywhere in them), duck, firefly, water strider and (the swamp) crow, moth and snail spawn there. The
water color is one global uniform (`WaterRenderConfig.WaterAbsorb/WaterScatter`), so the pools are not murkier: a
per-biome water tint would need a per-column water color baked into the water vertices like the grass tint, which is not
done. Framed in `visual-examples/swamps.json` (a swamp from a hummock and from above, a mangrove stand at water level, at
its prop roots and from above; `VOXEL_TIME=147` and `960` for dusk); `WetlandTests` hold the rules.

**Charred** (`Biome.Charred = 8`, Dynamic only) is a volcanic province independent of the
temperature/humidity sample. `TerrainNoise.VolcanicProvinceNoise` uses seed offset 199 and
`BiomeClassifier.VolcanicProvince` applies the land and spawn masks; `Classify` keeps Ocean and
the old Desert decision ahead of Charred, including after ecotone dither. It has charred stone,
ash patches and shallow cinder rather than a grass/beach fallback. The existing leafless
`charred_tree` is eligible on Dynamic Charred ground; its hell ownership is unchanged. This
province alone does not promise a volcano. Its animals are the scorchback and the fire salamander (`WildlifeSpawnRules`, see
"Wildlife"), and fire wisps rise over its lava lakes; it has no cave-biome rule.

Charred land holds no surface water. A pond or great lake whose center classifies as Charred
(`WaterBodies.IsCharredPool`, one verdict per lake so it never splits into water and lava) floods
with lava: `SampleSurfaceWater`'s `lavaLake` becomes `ColumnData.LavaPool` in `TerrainGenerator.Compute`,
`ChunkTerrainFill.FillWater` writes lava there and the mud stamp ignores it (`WaterBodies.WaterLevelAt(x, z, out lava)`). Its bed and the banks
it laps (up to `WorldFeatureConfig.LavaCrustBankRise` above the surface) cool to obsidian
(`Features/LavaPoolCrust`, right after the fluids), and snow skips that shore. Its rivers are lava: the
river network runs on into Charred land in the same winding channels and valleys, and a river column past the
undithered Charred line (`WaterBodies.IsLavaRiver`: province at `VolcanicClassifyThreshold`, one clean switch per
crossing, not the dithered border's patches) floods with lava (`WaterBodies.IsLavaLevel`, the same `LavaPool` mark as a
lava lake, so its bed and banks cool to obsidian too). Only a volcano's cone turns a river aside
(`WaterBodies.VolcanoRiverGate`: the river and its valley fade from the cone's foot to the caldera guard). Wherever
generated water would touch generated lava (the switch point, a lava river entering a water lake, a mouth at the sea) the
water column is quenched: `ChunkTerrainFill.FillWater` writes obsidian in place of its water
(`LavaPoolCrust.IsQuenched`, a 4-neighbor test that reads the neighbor chunk's `ColumnCache` column across a border), a
one-column cooled plug flush with the surface, so the fluids never meet and nothing wakes (generated fluid is static, see
`ScanFluidFrontier`). No waterfall opens near the line (`WaterfallSites.NearLavaRivers`, province at
`WaterfallMaxProvince`). The sea is never lava. Charred land never wears snow or ice at any height: the cold the snow
rules read (`SnowGenerator.ColdWeightAt`, climate raised by altitude) is scaled by `1 - SnowGenerator.CharredHeat`,
which rises from `CharredSnowFadeStart` to `CharredSnowFadeEnd` of the province (one ecotone band under the line, so a
dithered Charred column is covered too), so its peaks stay bare and the snow line thins out across the fringe instead of
stopping in a wall. All of it is Dynamic only: a Legacy world has no province. Obsidian is commoner too: a meteor crater centered in Charred land rolls
`MeteorCharredChanceFactor` times the chance (every other crater is unchanged), and a third of its
pebble stones are obsidian (`PebbleObsidianCharredChance`). `CharredRiverTests`;
framed in `visual-examples/charred-rivers.json`. Generated lava is always walled in: `ChunkTerrainFill.FillPool` fills a
lava column from its bed up and writes lava only into a cell `LavaPoolCrust.Holds` says is held (the cell under the
bed cell is solid, and each side is another lava-to-be cell or, inside the chunk, a non-air block after the carvers ran,
or across a chunk border a column whose ground reaches the cell); any other cell (a cave opened under the bed or beside
the shore) becomes obsidian, so no generated lava ever wakes and flows. The interior of the province is wrecked further, see "Shattered
scorchlands" below.

`WorldGen/Volcanoes/` adds rare hashed cone sites. The cached verdict reads Q0 relief,
biome/province and massif sites only; `WorldSeed.Apply` clears it. Center and eight rim samples
judge setting, while every integer column of the crater plus guard is checked for zero ocean
and desert weight, sufficient province and dithered Charred. This exact scan is a cold site
cost, not a cheap nine-point proof. The cone changes Q2 pre-feature height and Q3 final height.
Existing smooth desert and ocean lerps dilute its flanks where they cross those blends; dune/ocean
heights inside an accepted disc may change, while classification and sand-only erg ownership do
not. Outside its disc the cone is the exact identity. Peaks, knolls, lakes, ponds, oasis and hot
springs yield to accepted cone discs.
The crater floor is pinned after final water/bank composition (`VolcanoShape.CraterFloorAt`), its guard blocks cuts and
overlapping writers. It holds no lava and no magma: a `VolcanoLiningThickness` charred-stone funnel falling
`VolcanoFunnelDepth` blocks from `VolcanoSite.Floor` at the crater's edge to the throat (`VolcanoShaft.ThroatRadius`,
flat at `VolcanoShaft.ThroatTop` over it). An accepted Dynamic site also
has an integer deep axis at the floor of its fractional center, and on it the **volcano
dungeon** (pure integer geometry, every level a constant but the first hall's): `VolcanoLayout` gives a site its
entrance side (a hashed cardinal, `Forward`; rooms are authored in its local frame, `a` out along it and `b` across) and
its levels: the crater's throat (`Top`), the **gate hall** (`VolcanoGateHallRise` plus a hashed step over the
foundry), the **foundry**, the **vault** (`VaultLevel`) and the boss gate (`GateLevel`, the arena's deck), 95 to 128
blocks from throat to gate over the legal crater floors (the old spiral fell 324 to 351). `VolcanoShaft` is the open
**shaft**: a void of `VolcanoShaftVoidRadius` from the crater floor down into the chamber's roof (so the lava's glow
shows from the top), and in the band out to `VolcanoShaftStairRadius` two short helical stairs of half-block steps
(`charred_stone_slab` on the half steps, `VolcanoShaftHeadroom` air over them): crater to gate hall, and foundry to
vault. The band's lip over the void carries a `charred_stone_wall` railing with ember studs, and each hall has a railed
balcony on it. `VolcanoHalls` authors the three floors and the rooms off them, built of `charred_bricks` on
`cobbled_charred_stone` paving with basalt trim: the gate hall (waystone court with the first `waystone_volcano`, a
ruined gate, a guard room and an armory), the foundry (lava gutters under the floor's edge, casting pits, a slag store)
and the vault (a colonnade with alcoves and the dais of the site's one guaranteed ember-heart chest), then the calm
**antechamber** at the gate's level with the second waystone and lanterns, and the gate tunnel through the chamber's
wall. `VolcanoStairwell` joins gate hall to foundry and vault to antechamber with square stairwells of half steps round
a core. Every floor has one way down and one optional side room, never a maze. `VolcanoRooms` lists each floor's locked
`volcanic_chest`s (`Chests`: facing and depth tier in the state byte, tier = floor, the vault's dais chest the `*_heart`
twin table) and the guards' posts (`Posts`). Sun seeds start at a column's terrain height, so no daylight reaches down
the shaft: it is lit by `brazier` blocks (`VolcanoCell.Brazier`, a warm near-white natural light at emission 15: a post in
the helix's railing every few steps under a railing cap, the stairwells' core corners, the halls' side walls at head
height, the gate hall's and the vault's floor line, pillars, the side rooms' ceiling and end walls, the antechamber's
walls), accented by `ember_crystal` blocks (`VolcanoCell.Ember`, deep red: the lip's studs, the gate hall's ceiling, the
pillar capitals) and the lava. Block light reads as `(level / 15)^2.2` times the light's tint, so a deep red light looks
nearly black a few cells out: light floors with braziers and keep embers for accents. `CaveDressing` skips the dungeon's deep box (`VolcanoStamp.DungeonOver`), so no cobwebs
or pots grow in it.
The sealed ellipsoidal **chamber** (center `VolcanoChamberCenterY`, radius 48, half-height 24, a 3-block shell; its
outline at each height a `PixelCircle`) holds the boss **arena** (`VolcanoArena`, zones in `VolcanoArenaZone`): a round
lava lake (`PoolRadius`, source lava at `VolcanoChamberLavaSurfaceY` and below) that only the chamber's own rock meets,
a shore at the lava's level all round it and a gallery over the shore out to the wall, with a stair of half steps up
to the gallery either side of each walk. Everything else is a deck one block thick hanging `VolcanoArenaDeckRise`
blocks over the lava with clear air under it, at the gate's level: an unbreakable core ring of bricks round the well
in its middle (open lava under the shaft: `OpeningCell`/`InOpening`, where the boss sleeps, rises and its summoning
item is thrown), a breakable outer ring of `cobbled_basalt`, and four walks on the cardinals from the core to the
gallery, each an unbreakable 3-wide span with a breakable wing along either side; the first walk runs to the gate, the
locked deepest-tier chest stands on the gallery opposite (`ChestCellOf`). The 16 breakable pieces are data for the
boss fight (`PieceAt`, `PieceCells`, `PieceName`; `VolcanoStamp.OriginalAt` gives a cell's generated block and state
back), and what never breaks still joins gate, core, chest and shore by plain walking. **Ribs** (`VolcanoRib`, zone `Rib`)
jut out from the breakable pieces round the bays, over the open lava: `charred_stone_slab` stubs one block wide and one
or two long in the deck's own layer, so half a step down from it, at uneven gaps and never a rim (the table `RibLines`, the same on
every quarter; three to a bay). A rib belongs to the piece it hangs on (`TryRibRoot`; last in its `PieceCells`). `chain` blocks (climbable, like
rope) hang from the roof through hatches in the spans down to the lava, and eight basalt gallows on the core (which lies
under the shaft's void, so no roof is over it) drop theirs the same way: the ways back up out of the lake. Sixteen more
(`LakeChains`) hang one cell off the breakable pieces, over the open lake: two to a quarter off the outer ring's rim and one
off each wing's far part, a way up while the piece stands, kept out of the space between a bay and the deck beside it. The deck shades its own top from the lava, so its light comes from above and from its rims: every chain carries
a brazier three cells over the deck, the gallows' arms and the gallery's pylon tops are braziers, braziers are set into
the spans and the core (embers into the gallery), and clumps of magma in the chamber's shell
(`VolcanoChamberVeinShare`) hint at its wall and roof. `RisingSpots` (the well, then eight bays of the lake), `FootingDistance`,
`IsOpenLava`, `GroundHeight` and `ZoneAt` are the fight's queries; `InArena` (any standing cell of the chamber) keeps
other spawners out with the rest of the complex. Every round edge (the shaft's void and bands, the chamber, the lake,
the deck's rings) is a `Core/PixelCircle`: a disc of a whole radius reaches half a block past it and its outline's runs
never grow toward the diagonal. A chunk a player changed in an old save keeps the old layout; untouched chunks
regenerate as the new one. Every owned cell,
including air, is written and its state reset by `VolcanoStamp` after terrain strata on both
normal and lake-probe fills; `VolcanoShape.Classify` is the one point query.
`VolcanoSites.IntersectsOwnedBox` independently rejects underground ruin and waystone boxes
reaching the shaft and its halls (`VolcanoShaft.Reach` round the axis) or the chamber,
even outside a small
surface crater guard. `VolcanoDeepShapeTests` walks the shaft and seals it, `VolcanoDungeonSiteTests` reads real sites;
`visual-examples/volcano-shaft.json` (`VOXEL_TIME=294`). `CaveLavaLakes` plans are cleared at `WorldSeed.Apply` and quiesced
final `EndWorld`, because its seed-only cache key does not carry the profile.

The deep owned box is within the accepted cone's minimum radius. Ponds, great-lake lobes,
oases and hot springs that could touch it are refused by their cone overlap checks.
Great-lake ramps and outflows can cross the cone, but their river level is clamped at sea
level; they and ordinary rivers carve no lower than sea level minus RiverBedDepth (-3).
Ramp banks only raise ground. The Dynamic ocean profile is at least -180 before cuts; at ocean weight
at least 0.5, ravine fade is zero. In the [0.35,0.5) shore band, the land profile is
at least -13 and ocean blending is under one half, so a 26-block ravine cannot reach -182.
Below ocean weight 0.35 the shore clamp gives land height at least 1; the remaining river
level is at least sea level and its bed at least -3. Ravines remove at most 26 and canyons
cannot lower a column below their dry-floor clamp. The final integer column height is
therefore above the chamber shell top -182 throughout the owned footprint; the above-terrain
early-out cannot skip any owned deep cell. The shaft stays below the accepted floor. The
integer shell's slice radius is the maximum interior radius at heights within 3 plus 3;
every six-neighbor of its air is owned, and the shaft's ring seals its upward air. Chamber
lava has an owned bottom and four horizontal wake neighbors. A cave-lake flood from outside
cannot cross the solid shell; one started in connected chamber air reaches a 64-cell boundary
or its 16-deep/1000-area budget and rejects the whole plan. It never partially paints the
owned volume. This is a classifier/whole-plan contract, not a new generic ownership registry.
The soft ceiling bounds the cone below the
writer clearance at 186, while the nominal summit is not the final apex height.

The far LOD shows the cone, caldera and lava as the real blocks at cell resolution.
Rock/ash patches reuse the province field at a separate 48× sampling scale,
without changing the province verdict. The older imported-column edge seam
remains. `Biome` is a stored byte in imported column files only; chunk-column packets send
heights, water level, warmth and wetness. Appending value 8 needs no packet or save-layout
change; unknown values still follow their existing decoder
policy.
The new `charred_stone.png` tile is original generated art, downscaled by nearest-neighbor
from a retained 1254-square RGB source to an inspected 32-square RGBA atlas tile. The
prompt specified matte charcoal angular volcanic chips with restrained rust flecks, flat
orthographic seamless pixel art, and no glow or shadows. Source SHA-256:
`92d0779405158fe1f21f62de5ec7c87b1fbbe5309d9431a8f67e9a1b9772a481`;
shipped tile SHA-256:
`6b857e4c91c5ef03220d142da0fbe15f0fbc094cadde292389209df3ef4e20b4`.

Temperature is a **three-band axis**: the cold ramp (`TemperatureColdStart/End`, read by
`ColdWeight`: snow, ice, and taiga/frozen at `ColdBiomeMinCold`), a temperate band, and the warm
ramp (`TemperatureWarmStart/End`, read by `WarmWeight`; desert and savanna begin at its midpoint).
Humidity is a three-band axis too: the dry ramp (`HumidityDryStart/End`, `BiomeClassifier.DryOf`)
and the **semi-dry ramp** (`HumiditySemiDryStart/End`, `SemiDryOf`), which starts at or after the
dry ramp ends, so the two are exclusive and `semiDry` is 1 wherever any dryness is (a test rule,
`HumidityRampsAreExclusive`). `desertWeight = min(warm, dry) * (1 - ocean)` is exactly 0.5 on the
desert line on both borders, the humid one and the temperate one, which is the one line the dune
height blend, the surface-water fade (`WaterDesertFade*`) and the border dither are keyed to. A
third smooth weight, `aridWeight = semiDry * (1 - ocean)`, flattens `DryHillReduction` of the
forest-profile hills on dry and semi-dry land, so the steppe, the savanna and the tundra are plains
while every border stays a slope. The raw-noise gap between `ColdBiomeMinCold` on the cold ramp
and the warm midpoint classifies forest (wet) or steppe (semi-dry, dry) and keeps hundreds of
blocks of it between sand and snow: widen it by raising the warm ramp, never by moving the cold
one, and the warm ramp must start at or after the cold ramp ends (a test rule,
`TemperatureRampsAreExclusiveWithATemperateBandBetween`). The rules sit in the pure seams
`BiomeClassifier.Classify` / `ColdOf` / `WarmOf` / `DryOf` / `SemiDryOf`: `TheDryAxisNeverClassifiesForest`
locks the grid, and `DesertAndSnowAreNeverNearAndTheDryCorridorIsSteppeOrTundra` pins the band to
at least the full-detail load radius (`ChunkRadius * Chunk.Size`, Chebyshev distance) from any
column that would be desert if fully dry to any snow, and every dry land column to desert, steppe
or tundra. The origin's raw humidity is exactly 0 for every seed, so the semi-dry ramp's midpoint
sits just below 0 to keep the spawn a forest (`BiomeTests.OriginColumnIsForest`). Reaching that bar took a lower
`TemperatureFrequency` (1/5500, was 1/2300, then 1/4500 before the climate warp) and a
**single-octave** temperature noise (was two octaves), both of which re-laid every temperature value; single-octave output spans the raw
[-1, 1] where two-octave FBm was scaled by 1/1.5, so it also rescaled the cold ramp's share
(taiga, frozen, snow). The weights are smooth 0..1 and `TerrainGenerator.Compute` lerps the height
between the forest, desert-dune and ocean-ramp profiles by them, so a border is a slope, never a
cliff; the cold biomes ride the forest profile (only their surface differs), and a coherent
`TerrainNoise.BiomeDitherNoise` field (`BiomeClassifier.DitherBiome`) breaks the grass/sand material line into ragged patches
rather than a per-column checkerboard: inside the band around the desert line a savanna column may
take sand (it is always on the warm ramp, so sand never enters the temperate band), a steppe column
never does, and a desert column takes the grass biome across the line it actually borders — of the
two ramps that bind `min(warm, dry)`, a binding warmth gives steppe and a binding dryness savanna
(the label check in `BiomeBorderDitherFlipsCoherentPatchesNotSingleColumns`). The forest, steppe
and savanna borders share one grass fill and the taiga/frozen line lies under snow, so neither is
dithered. Shared yes/no biome rules live in `WorldGen/BiomeTraits.cs` (`ShowsBareRock`: the
snowless grass biomes whose stripped columns show stone; `RimsWaterWithSand`: the grass-fill
biomes whose lake and river rims wear sand), so the near fill asks one
rule. The ocean biome begins at `OceanShoreWeight`, and `Compute`
fades the land's above-the-waterline clamp out across `[OceanShoreWeight, 0.5]` — clamping only
while the biome was land put a hard step where the coast met the water, so the blended band is
ocean biome and slopes below the waterline into the sea. The ocean ramp falls to
`OceanFloorHeight` with rare warped **trenches** cut in, and its floor wears sand, gravel or stone by
depth (`OceanSandDepth`/`OceanGravelDepth`). Under a saved Dynamic profile, the temperature,
humidity and continent fields use broader frequencies, while Legacy retains the EA values and
the same undithered `BiomeAt` and height ownership. **Coast warp (Dynamic only).** The continent is
read at a domain-warped position (`BiomeClassifier.CoastWarped`, inside `PreIslandOceanWeight`, the one
reader of `ContinentNoise`; `TerrainNoise.CoastWarp`, seed offset 240, `WorldGenerationConfig.CoastWarp*`):
two progressive OpenSimplex2 octaves at 1/200 and 1/100, peak shift about 63 blocks (bound
`CoastWarpMaxShiftBlocks` 72; the amplitude is a `SetDomainWarpAmp` value, about three times the
shift), so a coast bends into bays and headlands and now and then folds into a narrow inlet, a
lagoon or a sea stack instead of tracing the smooth contour of the 4200-block continent noise.
Every reader of the ocean weight (land height, the ocean biome and its water, the island gate,
massif and peak site acceptance, volcano sites, the minimap and [M] map through the stored biome
and heights, the far LOD through the real blocks) goes through that one function, so they agree;
climate (`SampleClimate`) and every other channel read the unwarped position. The warp fades to
exactly zero inside `DynamicReliefSpawnClear*` (the spawn's coast keeps its place) and is null in
Legacy worlds (`TerrainNoise.CoastWarp` is built only for Dynamic, so Legacy coasts keep their
bits); `CoastWarpEnabled` switches it off. It re-laid every Dynamic coast: Dynamic saves made
before it regenerate their unmodified coastal chunks on the new shoreline, so an edited chunk near
the sea can show a seam (the saved profile protects only Legacy worlds). Shots in `visual-examples/coast-warp.json`. Dynamic stores a coherent, low-frequency
ecotone choice only in the column's surface biome: nearby land biomes interleave within a narrow
decision band, while a column outside the band keeps its pure biome. Trees, grass cover, flowers
and fallen logs select that Dynamic surface biome; Legacy retains their historical undithered
selection. Supplied columns keep their supplied biome. Dynamic also lowers the ocean basin and trench profiles and
adds a seed-owned abyss term only inside a broad-ocean mask. The existing shallow-shelf slope,
water-level rule, sea-stack shallow-depth admission and depth-based sand/gravel/stone materials
still apply; the S1a deeper water by itself added no underwater habitat content. Under an archipelago
the archipelago shelf lifts the floor back to wadeable water and keeps sea stacks off it (see
"Islands and archipelagos" below). A generated fallback beside
an imported source still follows the world's profile without changing supplied chunks.
The Dynamic deep floor takes a noise-shaped relief after shallow sea stacks and before
the final cut and bed assignment (`WorldGen/Ocean/OceanRelief`): rolling hills, warped ridge
ranges under a rare mask (crest height varied along the range by the hill field), and hashed
seamounts (`OceanSeamount`: one jittered site per cell at most, each an ellipse of its own
radius, heading and stretch, measured in a warped column position and roughened by a detail
noise, with a rounded-peak, flat-topped guyot or terraced profile), so no two mounts match and
none is a cone. Only real sea-water Ocean
columns with ocean weight above 0.5 and sufficiently deep incoming floor qualify
(`OceanRelief.Admission`); the whole lift
fades from zero at both admission edges, never lowers a column and stays below sea level
(`OceanRelief.Blend`). Dynamic sea stacks get a per-site stretched, turned footprint and
steepness (`SeaStackGenerator.IrregularDrop`); Legacy stacks keep their cone.
Ravine fade and canyon support are zero in that admitted range. Legacy, land, Charred and supplied columns keep their old
paths. A late `OceanFormations` pass, after VolcanoStamp and before the habitat floors, adds the
ocean's 3D rock in **regional patches**: overhanging shelves, mushroom tops, pillars and arches that
stand on the dressed floor. A
low-frequency mask (`OceanFormationRegion*`) leaves most of the sea without any, and the column
strength (`ColumnStrength`) fades in with the floor depth, so the shelf and the shore keep an open
floor. Two fields decide a cell (`IsRock`), both sampled on a world-aligned `OceanFormationStride`
lattice and blended trilinearly, so chunks agree at their seams and the stamp equals the point query
`IsRockAt` bit for bit: a y-squashed shelf noise mixed with a per-column 2D anchor (the anchor keeps
rock standing on its own column's mound; the 3D share undercuts it), tested against a threshold that
climbs with the height over the floor, and a pair of noises whose common zero is a tube of rock, an
arch, only where a second low-frequency mode noise carries arches. A column reaches at most
`OceanFormationReach` over its floor, scaled by its strength, and stays `OceanFormationTopClearance`
under the sea. Stone, or charred stone over an abyssal floor. It replaces only source water (state
0) of its own chunk, needs no climate read, and runs in normal and cave-lake probe fill; later
structures may still overwrite it. It
never writes below the floor or into the deep volcanic chamber (whose top is -182), and it
does not assume every volcano flank is non-Ocean. Generated fallback beside imported terrain
retains the existing seam limitation; supplied chunks remain authoritative
(`OceanFormationStampTests`, `visual-examples/ocean-rework.json`).
**Shores (Dynamic only, `WorldGen/Coast/CoastShores`, tuning `CoastConfig`).** The sea's coast is no longer one
sand shelf. Every column whose folded ocean weight lies in `ShoreWeightStart..ShoreWeightEnd` gets a `ShoreKind`
in `TerrainGenerator.Compute`, stored with its coast's land biome in `ColumnData.Shore` (null off the band, in
Legacy and on a supplied column, which keep the old sand). The land biome is the climate classified with no
ocean (`CoastShores.LandBiomeAt`); it picks a table of kinds in coast order (temperate: grass, sand, gravel,
rock, cliff; taiga: sand, gravel, rock, cliff; frozen: icy, gravel, rock, cliff; steppe: grass, sand, gravel,
cliff; savanna: grass, sand, rock, cliff; jungle: grass, mud, sand; desert: sand, rock, cliff; Charred: rock,
gravel), and a two-octave shore noise (offset 271, 1/260) running along the coast picks the entry, jittered by a
fine noise (272) so two kinds meet in ragged patches. The fill (`ColumnCache.GenerateColumn`, Ocean case) asks
`CoastShores.Materials` for every shore column at or above the sand shelf's foot (`-OceanSandDepth`): sand;
gravel with sand pockets (broken rock in the cold and by Charred land); stone, cobble (mossy at the waterline)
and gravel; grass to the waterline over dirt; mud with grass tufts; permafrost on the dry edge and ice, frost
cobble and gravel at the line. A shore column more than `ShoreDryReach` above the sea (and a cliff or grass column
already from 2 up) wears its land biome's own cover, so a hillside running into the sea is grass, not a sand
slope. Rock follows the land (frost stone in the cold, sandstone by the desert, charred stone by Charred).
**Wide beaches (`Biome.Beach`, `WorldGen/Coast/WideBeaches`, tuning `BeachConfig`, switch `WideBeaches`, Dynamic only).**
Stretches of warm or temperate sea coast open into a broad, nearly level beach. `Strength` (0..1) says where: a stretch
noise (offset 801, 1/900) faded out by cold, the volcanic province, the relief's highland, cordillera and tableland masks,
sea cliff coasts and the spawn clearing, its fading part roughened by the edge noise so no end is straight. Distances are **inland units**: the folded ocean
weight turned back into the straight ramp under its smoothstep, 0 on the coast line, so a beach follows the coast's own
curve and never reads a height. `Weight` is the biome's (0.5 on its ragged line toward the land, noise 802), `Shape` lays
the profile over the land height and the sea floor: sand from the waterline up to low dunes (803) at the back, a step under
the water at the line, a gentle shoal beyond, blended into the land behind and the sea floor. It is the exact identity at
strength 0 and yields to land over `LowlandStart..LowlandEnd`. The water side stays `Biome.Ocean` with its shore kind held
at Sand; a wetland, a cliff or a ravine gives way to a beach, a river crosses it to the sea. A beach column standing over
`SandTop` takes the coast's land biome instead. `ColumnCache` fills it with sand over `SandDepth`; monoliths, spires, anomalies
and hot springs keep off it.
On it: coconut palms in groves (`beachGroves`, noise 804; see `trees.md`), `BeachProps` (stage `BeachProps` after the desert
flora: shells, starfish, seaweed, driftwood and stones, thickest on the sand at sea level; beach grass, sea oats and fronds
from `GrassHeight` up; all in patches), shipwrecks (see "Shipwrecks" in `layers-and-structures.md`) and many more crabs.
`/locate beach` (`WideBeaches.TryFindNearest`). Measured on seed 1337 (12,000 blocks square): 8.6% of the sea
shore, 18% of the shore that is neither cold nor Charred; 17 to 125 blocks deep (10th to 90th percentile, median 48, at most 259); no
step over 6 blocks on the sand. A chunk of the beach costs about 89 ms of CPU time from cold caches against 81 with the switch off (the
land it replaces); other coasts and land show no difference beyond the noise.
Filmed by `visual-examples/beaches.json` (`VOXEL_TIME=147`, `894`), the props by `beach-props.json` (a flat test world).
**Low cliffs**: on a Cliff stretch `CoastShores.WithCliff` holds the column up at a cliff top 3..7 over the sea
(`CliffMin/MaxHeight`, noise 273) from `CliffRiseStart` to a jittered `CliffEdgeWeight`, and drops it to
`CliffFootDepth` under the sea past the edge, so the coast is a short wall into the water; its strength eases in
and out across `CliffFade` of the shore noise at both ends of the stretch, fades out where a lake or river covers
the column (a river mouth keeps its banks) and inside the Dynamic spawn clearing, and is the exact identity at
strength 0. Only low shore walls: tall and undercut sea cliffs, headland arches and sea caves are not part of the
shore kinds. Lakes and rivers keep their own sand and gravel rims (`BiomeTraits.RimsWaterWithSand`). Crabs and
seagulls still want sand or gravel (`MobSpawner.IsBeach`), so a rock, grass or mud coast has none.
**Offshore features (`CoastFeatures`, stage `CoastFeatures` after the ocean habitats and before the snow).** One
site per 32-block cell at most (`FeatureCellShift`), kept by a hash (salt 0xC0A5) against `FeatureChance` times a
regional noise (offset 274, 1/700), so whole stretches of coast have none and others a cluster; a site stands only
where its column is Ocean, sea-level water `FeatureMinDepth..FeatureMaxDepth` deep, with a folded ocean weight at
most `FeatureMaxOceanWeight` (the shallow band beside land, never the open sea), off the archipelago shelf and every river's mouth, out of
the spawn clearing and clear of the `FeatureExclusion` footprints (verdicts cached in a `GenerationalCache`). The
coast's land biome picks the kind (`KindFor`): skerries (low rock mounds around the waterline), a sea stack (a
tapering pillar under a soil cap whose rim hangs stone drips), a small arch (two legs and a 2..3 cell span over a
half-ellipse opening 4..6 tall that a boat passes through, drips leaving `ArchDripClearance`) or an islet (a low
dome of grass, sand, frozen soil or mud-rimmed grass over a beach rim, with grass tufts). Frozen coasts raise
ice-capped frost-stone skerries, stacks and arches; desert and savanna coasts sandstone ones and sand islets; the
jungle mud-rimmed islets. Every shape keeps `FeatureMargin` inside its cell and a 16-block chunk lies inside one cell,
so a chunk reads one site; the stamp writes only air and source water above each column's floor, never a column
whose floor is deeper than `2 * FeatureMaxDepth`, and lays snow over a cold dry top itself (the snow pass reads the
heightmap, which the features do not change). Shots in
`visual-examples/coasts.json` (several biomes' coasts, boat height and above) and `visual-examples/coast-features.json`
(each feature kind and the low cliffs), both at `VOXEL_TIME=147`.
**The sea floor's cover.** The base fill still lays the depth bands (sand, gravel, then stone), and
on a Dynamic world `OceanSediment` then covers them: after the formations and before the habitat
floors it replaces the top `OceanSedimentDepth` cells of every sea column at least
`OceanSedimentMinDepth` deep with what `OceanSediments.Select(x, z, depth, slope)` picks, so flat
ground is soft and stone is the exception. The rule (`Classify`, pure): a floor stepping
`OceanRockSlope` or more to a neighbor is bare rock and a single step may hold gravel scree; flat
ground inside a low-frequency outcrop region (`OceanRockRegion*`) is rock; everything else is the
cover of its depth zone, the zone picked at a depth shifted by a noise dither so the borders are not
contour lines: sand on the shelf with `shell_sand` and gravel patches, mud down the slopes with
`sea_clay` and sand patches, mud in the basins with `silt` and gravel patches, and silt in the abyss.
Slope is the largest step to the four neighbors inside the chunk's own heights (`SlopeAt`, one-sided
at a chunk edge), so no neighbor chunk is read. Only the base floor is replaced (stone, gravel, sand,
and rock salt under soft ground, which a rock column keeps showing), so ore, formations and structures
keep their cells. Formation tops cap with the same rule at slope 0 (none inside a rock region).
**Ocean habitats.** Every sea column at least `OceanHabitatMinDepth` deep under sea-level water gets a
habitat label (`OceanHabitatField.Classify`, pure) from its floor depth and the ocean warmth, which is
interpolated across the chunk from the generated corner warmth of the four columns at its corners
(`ColumnData.CornerWarmth`, read from `ColumnCache` only once the profile, sea-column and Y-band
admission passed, so neighboring chunks agree along their shared edge): water at or below
`OceanColdShelfMaxWarmth` is a bare cold shelf; water at or above `OceanReefMinWarmth` is **reef** down
to `OceanReefMaxDepth`; milder water is a **meadow** down to `OceanMeadowMaxDepth`; anything deeper is
the deep plain (all in `WorldFeatureConfig`). `OceanFloorMaterials.Select` turns the label into a
floor: `coral_amber` on the reef, `sea_moss` on the meadow, and `glow_moss` on the deep plain where the
water is at least `OceanGlowMossMinWarmth` warm and `OceanGlowMossMinDepth` deep (emissive, with a teal
natural block light, so warm deep floors glow at night); cold shelves and the rest of the deep plain
keep their sediment. `OceanHabitats.Stamp` dresses the floor's top cell in patches
(`OceanFloorMaterials.Covers`, the ocean detail noise against `OceanHabitatFloorPatch`), with the
sediment showing between them, and only where that cell is still a base or sediment floor block
(`OceanSediments.IsFloorBlock`) under source water, so ore, rock salt, formations and structures keep
their cells. A second pass grows **coral mounds** on the finished reef: an interior column whose hash
(its own site salt) rolls under `OceanCoralMoundChance` grows a `coral_rose` or `coral_blue` mound when
its floor and its four neighbors' floors are amber coral, each neighbor at the same height or one
higher, and all seven target cells (three stacked over the center, one over each neighbor's floor) are
source water inside the floor's own chunk; otherwise nothing is written, so a floor in the top three
cells of its chunk grows none. Every mound cell stands on coral or on the mound's own spine
(`visual-examples/ocean-habitats.json` at
`VOXEL_TIME=147`, `ocean-habitats-night.json` at 1494 for the glow). After the floors,
`OceanFormationCaps` dresses formation tops with the same field: a formation cell with open source
water over it (across a chunk's top face that is the `IsRockAt` query, not a neighbor read), inside an
`OceanDetailNoise` patch (`OceanFormationCapPatch`), takes its column's habitat floor material, or
gravel where the habitat has none; sides and undersides stay rock. Last of
the ocean stamps, `OceanFlora` plants **kelp** and **seagrass**, both submerged plants
(`submergedIn`, see the block schema) written only into source water: kelp in noise-patched forests
(`OceanKelpForest*`) on floors `OceanKelpMinDepth..MaxDepth` deep, a stalk of `kelp` cells stacked
from the floor whose height is the column's hash scaled by the patch strength and always leaves
`OceanKelpSurfaceClearance` cells of open water over it; seagrass, one cell, in its own meadow patches
on the shallower floor. A column's plant is a pure function of position, floor depth and seed
(`PlantHeightAt`), so a stalk crossing a chunk's top face is continued by the chunk above; a column
carrying formations grows none, and a cell that is not source water, or does not stand on the solid
floor or its own stalk, ends the stalk (`visual-examples/ocean-flora.json`).
The forest floor is a broad swell plus a positive-only
hill field gated by a hill-region mask (`Hill*`/`ForestBaseHeight`), so hills rise in patches with
flats between them. A **relief layer** (`WorldGen/TerrainRelief.cs`, BIOMEGEN §6) rides
on top, orthogonal to the climate: a continent-scale **highland weight**
(`TerrainRelief.HighlandWeight`, a smoothstep of `ReliefNoise`, seed offset 153, about 5000 blocks,
two octaves, over `HighlandMaskStart/End`) lifts the base of the forest and dune profiles
(`HighlandBaseLift`, added right after the swell) and multiplies the hill amplitude
(`HighlandHillGain`); `DryHillReduction` still applies after it, so an arid highland is a lifted
plateau rather than broken country. **Mountain ranges** rise only inside highlands: the rarity mask
(`MountainMask*`) is multiplied by the highland weight, and the warped ridge (`MountainSharpness`)
rides a lower-frequency **spine** (`MountainSpineNoise`, offset 154) and is sampled stretched
(`MountainRangeStretch`) along a hashed direction per `MountainRangeCellBlocks` cell, so a range is a
chain hundreds of blocks long; neighboring cells crossfade only in a narrow band at their borders
(`MountainRangeBlend`), and the cell lookup alone is jittered by `MountainRangeCellWarp` (offset 155)
so no straight north-south or east-west seam shows. The whole layer fades out within
`ReliefSpawnClearStart/End` (1536..2560 blocks) of the origin, so the spawn region and nearly every
scenario's ground stay as they were; highlands begin on the horizon the far LOD shows from the
spawn. A highland's lift raises the forest-profile height past `RiverLowEnd`, so its rivers dry
into washes, and its high ground reaches the rock and snow caps through the same altitude path as
before: a crest above `MountainRockHeight` in a snowless grass biome (`BiomeTraits.ShowsBareRock`)
is bare stone (`ColumnCache.GenerateColumn` reads the stripped soil), so it reads as rock rather than another wooded hill, and `SnowGenerator.ColdWeightAt` caps a
peak with snow. Every relief term is exactly neutral where the highland weight is 0 (no lift, a hill
gain of exactly 1, no range), so land with zero weight is bit-identical to the terrain before the
layer, except where an old out-of-highland mountain stood (those mountains are gone, so unmodified
chunks of an old save re-lay there; `TerrainReliefSeedTests`). **Massifs and lone peaks** (`WorldGen/TerrainPeaks.cs`, phase B) are hashed
sites rolled through the shared `TerrainSites` helper (the one lake candidates use too) and summed
into the forest profile after the ranges (`WithMassif`, then `WithLonePeak`): a rare massif rolls an
absolute summit (`MassifMinSummit..MaxSummit`) and rises from `ReliefLandHeight` to it with a pointed,
spurred body, and a lone peak stands only where the pre-feature profile (`PreFeatureLandHeight`) is
flat over its rim (`PeakSiteFlatness`), never on a massif; a site's acceptance never reads `LandHeight`,
so nothing recurses, and its cached verdict (`MassifSiteAt`/`PeakSiteAt`) is reset by `WorldSeed.Apply`.
Both terms are exactly zero outside their discs and inside the spawn clear, so land there is
bit-identical, and the soft `SoftCeiling` (`ReliefCeilingHeight`, knee `ReliefCeilingKnee`) keeps any
spur under the clouds. **Islands and archipelagos**
(`WorldGen/TerrainIslands.cs`, phase C) rise out of deep water by lowering the ocean weight itself:
`BiomeClassifier.BiomeWeights` takes the pre-island weight (`PreIslandOceanWeight`, the old ocean
expression), asks `TerrainIslands.LandWeight` for an island land weight (the max of a large-island
channel, `IslandNoise` offset 159, and a small-island one, `IslandSmallNoise` offset 160, scaled by how
far past the shore band the water is), folds it as `pre * (1 - island)` only when that weight is above
0 and hands the result to `WeightsForOcean`, so every consumer of the ocean weight (the
classification, the height lerps and shore clamp, water bodies, trees, mobs) sees island
land as ordinary land of its climate biome, sand-rimmed through the Ocean-classified 0.35..0.5 rim.
One continent read (`BiomeClassifier.ContinentAt`, at the coast-warped position) feeds both the pre-island weight and the island term
(`BiomeClassifier.FoldedOceanWeight`, which `BiomeWeights` and `LandHeight` share). **Dynamic island
relief:** an island never takes the raw inland relief, which runs on under the sea with its highlands
and ranges (a partial island weight used to stand flat-sided towers of 40..180 blocks within a few
blocks of open water, the arid ones banded by the strata). `LandWeight` also returns a **rise budget**,
each channel's `IslandLargeRise` / `IslandSmallRise`..`ArchipelagoSmallRise` ramped over its own noise
from its land threshold to the noise top, under the same depth and spawn scale; `LandHeightCore` then
splits the land profile into the mainland share (1 - pre), which keeps it, and the island share
(pre * island), which takes `SeaLevel` plus the profile's rise eased toward the budget
(`TerrainIslands.IslandProfile`, applied only where the island weight is above 0, before the ocean lerp,
so the continent and the coast band keep their bits). Near a coast an **offshore fade**
(`TerrainIslands.Offshore`: 0 at `ContinentOceanStart`, 1 `IslandOffshoreSpan` of continent noise further
out) raises both channels' noise ramps by up to `IslandShoreThresholdLift` and scales the budget down to
`IslandShoreRiseShare`, so the water just off a coast holds few islands, a weak one stays under water, a
strong core still saturates into whole land, and what rises there is low; tall islands (up to about 51
blocks on the default seeds) stand only far out. Legacy keeps its bits (no lift, no profile). `visual-examples/island-spikes.json` films the old towers' spots.
A stateless hashed **archipelago** footprint (one elongated ellipse per `ArchipelagoCellBlocks` cell,
no cache) lowers the small channel's threshold and raises its gain, so islets string out in chains.
`LandWeight` is exactly 0 wherever the pre-island weight is at or below `OceanShoreWeight` (checked
before any read) and inside `ReliefSpawnClear*`; `ContinentNoise` and `SampleClimate` are untouched. A
massif or lone-peak site is accepted all-or-nothing on the pre-island weight (wholly continental, or
wholly on saturated island land), and an island site (`TerrainSite.OnIsland`) is scaled by the island
land weight at the column, so `BiomeWeights`, the peak terms and `LandHeight` are bit-identical on the
continent and the coast band by construction. `visual-examples/terrain-shape.json` (`VOXEL_TIME=1090`,
so the long run stays in daylight) films the origin valley, a highland interior, a range along and
across, an arid plateau, a highland border, a river wash, a range crossing a cell border, a far-LOD
vista, a massif from afar, its flank and its crown, a lone peak and a massif in the far LOD, and an
island from offshore, its beach, a sand knoll, an archipelago chain and islands in the far LOD
(`island_far`, `island_beach`, `island_knoll`, `archipelago_chain`, `island_lod_vista`). On a
**Dynamic** world an **archipelago shelf** (`WorldGen/Ocean/ArchipelagoShelf.cs`) lifts the sea floor under
each archipelago ellipse to wadeable water: `LandHeightCore` hands the height after the shore clamp (so the
clamp never raises a lifted floor on an island's sand rim into a beach) to `ArchipelagoShelf.Lift`, which lerps a floor lying below the shelf top toward it by the
shelf weight and never past it. The top is `SeaLevel` minus `ArchipelagoShelfMaxDepth` 6 between the islets,
easing to `ArchipelagoShelfMinDepth` 3 where `IslandSmallNoise` climbs (`ArchipelagoShelfDepthNoise*`
-0.4..0.1) toward an islet. The weight (`Weight`, a `TerrainSites.CellRange` scan over the archipelago
cells, the reach the longest half length plus the outset, times `SpawnClear`) is 1 inside each ellipse up to
`ArchipelagoShelfRimInset` 64 blocks short of its rim and eases to 0 by `ArchipelagoShelfRimOutset` 160 past
it; the distance past the rim (`PastRim`) is the first-order distance `(e - 1) / |grad e|`, about a block per
block all around a narrow chain, floored by the distance past the half length so the footprint cull
(`TerrainIslands.TryGetFootprint`, shared with the island footprints) is exact. The shelf is the exact
identity wherever its weight is 0 (outside every footprint's reach, in the spawn clearing, on a Legacy
world) and over any height at or above the local top, so island land keeps its shape and the floor outside
the footprints keeps its bits. It reads no height, so no site factory recurses through it. The open water
between the islets is 3..6 deep, so it takes the existing floor dressing of shallow water: sand, seagrass and,
in warm water, coral reef and mounds (`OceanHabitats`). The deep relief (`OceanRelief`, below
`OceanReliefMinDepth`) is absent there. `SeaStackGenerator.TopAt` skips a Dynamic stack site whose center
carries shelf weight, since the shelf would lay a whole chain in the stacks' shallow band. Its slope back to
the ramp is at most about 1.25 blocks per block over the deepest floor
(`visual-examples/archipelago-shelf.json` films the chain of cell (0, -4) from above, overhead, at the
waterline and over its rim). A low-frequency
For worlds saved with the **Dynamic** profile, S1b adds a warped low-frequency cordillera
field on top of the earlier ranges, then a continuous flat-valley transfer, then a soft ceiling
over the entire relief forest. Massifs favor the ridge and may reach the higher Dynamic summit
band; sparse hashed knolls rise on flat low valley sites after the peaks. The query order is
Q0 relief and valley (no sites), Q2 with massifs (no peaks or knolls), peak verdict from Q2,
then knoll verdict from Q2 and the peak term, then final height. Cached site verdicts and
the three new noise channels reset only between worlds with `WorldSeed.Apply`. A short
Dynamic spawn fade leaves the new relief neutral at the origin. The final terrain height
cannot exceed 186, while the separate surface writer gates keep their blocks below the
cloud slab starting at Y 198. Legacy keeps the earlier terrain formula and the frozen EA
identity fixture. Dynamic high grass land begins showing bare rock at Y 96, occasional
a scree band of gravel patches sits on the bare rock from just above the rock line to about Y 120 (both edges wander by up to 8 blocks with offset samples of the gravel noise, and `TerrainGenerator.IsScree` allows it only where no neighbor 2 blocks away steps more than 2.5, so sheer faces stay bare; the chunk fill reads those four heights from `ColumnData.Land`, the column's own `LandHeight`, and from the neighbor chunk column's at an edge, instead of evaluating the height noise again, and the answer is bit-identical to probing; surface blocks only, heights untouched; it re-lays blocks on existing seeds' massif flanks), and snow reaches full altitude weight at Y 140;
`ColumnCache` and `SnowGenerator` use these same profile rules.
The valley transfer flattens its low band while returning continuously to the original
height at its knee; that return can steepen the upper transition band by up to about 1.22×.
This S1b stage changes relief only; cliffs, dunes, new flora, volcanoes and habitats remain
later issue #64 stages. `visual-examples/dynamic-relief-s1b.json` frames the bounded
representative range, high summit, rock/snow/scree flanks, LOD vista, spawn horizon and valley knoll.

S2a adds Dynamic-only escarpments and dry, roofless canyons. `TerrainShelves` terraces a
broad highland plateau lift before valley compression and the whole-profile ceiling; its
smooth support and spawn fade return exactly zero outside the selected region. After water
planning, `TerrainCanyons` cuts a warped ridged channel from the final heightmap beside
ravines. Its arid climate weight fades with coldness, while independent highland support and
the shoreline fade return smoothly to zero instead of ending a canyon at a classified biome
or coast line. The existing lake/river guard and ocean-shore fade protect water footprints and
banks; face-adjacent and nearby shared-water levels also bound a dry cut above elevated water.
The separate oasis and hot-spring discs and their face banks refuse an additional canyon
cut because those features assign their own pond levels outside the shared water query. Deep cuts
reuse the ravine soil-stripping rule, exposing rock. Dynamic bare Desert, Steppe and Savanna
columns then receive seeded, slightly wobbled sandstone, red sandstone, ochre clay and stone
bands under their bare top in the upper 72 blocks. This is a bounded geology slab, including
unexposed rock below canyon floors, Plain cave walls and bare arid crests; mining yields the
selected material's normal drop. The fill replaces only exact Plain-cave stone left after
carvers, ores, cave features and the cave palette; air, fluids, ores, other cave palettes,
soil and deeper rock keep their owners. Supplied columns keep saved material. `ColumnCache` and
generated chunks read the same final height; supplied chunks keep their saved
data. These terms do not change Legacy generation, the 186 terrain ceiling or S1b's surface
writer clearance gates. Optional undercuts and later issue #64
content stages are still separate. `visual-examples/dynamic-canyons-s2a.json` records
candidate shape views; `visual-examples/dynamic-strata-s2-materials.json` records the
bounded arid-band views for a separate Release visual review.

**Funky terrain** (`WorldGen/Funky/FunkyTerrain.cs`, `FunkyCleanup.cs`, `FunkyDrips.cs`, `FunkyColumns.cs`, tuning
`FunkyTerrainConfig`, Dynamic only). Rare regions where the surface stops being a clean heightmap and becomes an
old-alpha 3D density: thick grass-capped shelves cantilevered off a hillside, arches you can walk under, stone
mushrooms (a cap on a narrow stem) with drips under them and the odd big floating chunk near a cliff. **Where**:
`FunkyTerrain.Weight`, read once per column at the end of `TerrainGenerator.Compute` on its final height, is a
low-frequency mask noise (seed offset 250, `MaskFrequency`) past a threshold that drops from `MaskThresholdLowland`
to `MaskThresholdHighland` with the land's height, so hills and mountains get patches far more often than plains
(on the default seed about 8.4 % of land columns and 6 % of chunk columns hold some funk, against 3.0 % and 2.4 %
before the 2026-12-13 raise, which lowered both thresholds and kept the mask frequency, so every older patch stays
where it was and only spreads wider). It is exactly 0
in a Legacy world, in the Dynamic spawn clearing, on any column holding water, in the ocean, desert and Charred
land, and it fades out smoothly before each by the ocean, desert, surface-water and volcanic-province weights
(never a biome switch, which would cut a wall into a patch), and is capped so the band stays under the terrain
ceiling. **Shape**: `FunkyTerrain.Build` evaluates `d = (center - y) * slope + reach * noise`, solid where `d > 0`,
where the slope is `UpperSteepness` above the center and `LowerSteepness` below it (over 1 both: what the noise
raises stays near the top as shelves and crowns, and the hill under the surface is biased solid, so the noise opens
alcoves and walk-under gaps instead of riddling it). The noise is one low-frequency 3D field (seed offset 251,
`ShapeFrequency`, Y squashed by `ShapeVerticalScale` into shelves and slabs, `ShapeGain` then clamped) sampled on a
`LatticeXZ` x `LatticeY` lattice aligned to world coordinates and interpolated (the straight facets of the
reference). `center` is the height lifted by at least `Lift` of the reach and further on low land, so a band never
sinks within `SeaMargin` of the sea (low land only builds up); the reach grows from `LowlandReach` to `Reach` with
height. Each column's band (at most 128 cells) is stored as a `UInt128` bit mask in `ColumnData.Funky` (null for a
chunk column without funk, so the rest pay one null test); `Tidy` drops one- and two-cell flecks and pinholes per
column. **Cleanup**: `FunkyCleanup.Clean` then floods the chunk column's band in 3D: a solid mass joined to nothing
grounded is dropped when it holds fewer than `MinFloatingCells` cells (so only big floating chunks survive), and
every air cell more than `MaxAlcoveDepth` air steps from open sky is filled (sealed pockets and the deep ends of
alcoves, which skylight cannot reach). To stay a pure function of the chunk column it never decides across a chunk
side: a mass touching a side is kept and the air on a side column counts as open, so a feature that straddles two
chunk columns is judged the same from both. **Drips**: `FunkyDrips.Hang` hangs a stone drip of 1 to
`DripMaxLength` cells under a hashed `DripChance` share of overhang undersides, never closer than `DripHeadroom`
cells to the ground below, so a walk-under gap stays walkable. The column's **height is raised to the band's real
top**, so every heightmap reader (trees, scenery, snow, mob spawns, the map, skylight seeds, `World` height
queries) sees the true surface: trees grow on arch crowns and floating chunks, never inside a hollow.
**Fill**: `ColumnCache.GenerateColumn` hands a funky column to `FunkyTerrain.FillColumn`, which lays each solid cell
by its own cover (cells of solid right above it): the top block when uncovered, soil to `min(DirtDepth,
MaxSoilDepth)`, rock below, and the bottom `UndersideRock` cells of an overhang are rock whatever their cover, so an
arch's crown and the floor under it both wear grass while a shelf's soil cap sits on a stone underside; a bare-rock
column (mountain cap) stays all rock, and `CliffStrata` bands the exposed stone afterwards. Under water the fill is
rock: a band cell over its base up to the column's water level (`wetTop`, a wet column's level) is stone, and a band
cell over its base takes the dry land's cover (an Ocean column's from `CoastShores.LandCover` of its coast land, a
sealed column's grass straight on stone), so an islet's top never wears sea sand. A band's `FunkyColumns.Cover`
overrides the column's rule: `Earthen` wears the column biome's grass over at least `MaxSoilDepth` of soil (a
worldgen anomaly's island over the sea or a desert shore), `Bare` is rock all through (a needle, a desert anomaly). The carvers measure
depth from the raised height (`ColumnData.CarveTop`), so caves can open into the alcoves, except in a sealed column
(`FunkyColumns.Sealed`, a mega arch's), where `CarveTop` is the ground under the band and the carvers and underground
stamps (lava, pools, cave lava lakes, formations, gravel pockets) stay below it; the cave stamps (`CaveDressing`,
`GlowMushroomGenerator`) measure from `ColumnData.UndergroundTop` (the band base of a funky column), so a hollow
under the sky never grows cobwebs or glow plants. `ColumnData.LowestSurfaceY` (the lowest band base) replaces
`MinHeight` where a chunk's buried test matters (`Chunk.SurfaceMinY` for the shadow caster skip, the far-LOD
scanner's band floor). **Coherence**: the far LOD shows the real blocks; skylight is seeded from the raised height
like any cave mouth and spreads sideways one level per block (`LightFlood`, the same flood `LightFloodTests`
checks against a naive one), so under a one-to-three-block overhang it is 14 to 12 and only the downward faces and
their ambient occlusion read darker; the cleanup's depth cap keeps every hollow at skylight 15 minus
`MaxAlcoveDepth` or more (a pocket straddling a chunk side can stay darker, see Cleanup). A structure that accepts a
site on a patch sees the raised heights (the flatness tests reject most of them). **Cost**: one 2D noise per land
column; a funky chunk column's `Compute` costs about 0.2 to 0.5 ms more than plain land (2026-12-12, `PERF.md`).
`visual-examples/funky-terrain.json` films a steppe patch from the ground (standing under an arch, under a shelf,
round a stone mushroom) and a taiga patch; `visual-examples/funky-common.json` films the same spots before and after
the 2026-12-13 frequency raise. Tests: `FunkyTerrainTests`. Spires, arches and
anomalies keep their gaps and stay out of the funky patches.

**Funky spires** (`WorldGen/Spires/`, tuning `SpireConfig`, Dynamic only). Rare clusters of tall sculpted rock forms rising
30-70 blocks out of temperate and dry grassland and hill country: a steep hill whose top sweeps up into a leaning horn that
overhangs, a sheer flat-topped column, a lower crest overhanging one side, grass on every ledge and stone faces banded by
the cliff strata. **Where** (`SpireSites`): one candidate per `ClusterCellBlocks` cell (chance `ClusterChance`, kept
`ClusterCellMargin` off the cell's edges), a cluster when its center is forest, steppe or savanna below the snow line, off
an extreme range's bare body (`ExtremeRanges.FunkShare`), away from the Charred line and every `FeatureExclusion`
footprint, out of the `SpawnClearRadius`, and with no funky terrain in the `FormMaxSpread` square round its center
(`FunkyTerrain.Reshapes`, sampled every `FunkySampleBlocks`), so a cluster never piles onto a funky patch. Its `MinForms..MaxForms` forms stand `FormMinSpread..FormMaxSpread` round the
center wherever their own footprint is dry land (no lake or river weight, not ocean, desert or Charred), the rim's land
spreads at most `MaxGroundSpread` and stands `MinGroundAboveSea` over the sea; a form is cut down to stay
`CeilingClearance` under the 186 ceiling, or dropped under `MinHeightShare` of its roll. Water does not decide where a
cluster stands (on the default seed about one cluster per 1,400 x 1,400 blocks, 78 in a 12,288-block square against
34 before the 2026-12-13 raise, the forms' boxes covering about 0.3 % of land). The
verdict reads the column functions, plus the real columns (`WaterfallProbe`, computed without spires or falls) for the
water, and is cached per cell. **Shape** (`SweptForm`, shared shape code): an elliptical section swept up a spine that
leans `t^Curve` of the way to its lean vector, the radius narrowing from base to tip as `(1 - t)^Taper`, stretched along
an axis by a factor running from the foot's to the top's (a horn rises round and ends in a blade along its lean; a crest
is stretched across its lean, so it is a wall overhanging its front), a round skirt widening the foot (`SkirtPower`), and
every `LedgeBlocks` a ledge with a radius jitter (a stepped face) and two- and three-lobed bulges blended between ledges.
Below the base the foot runs straight down; the top is cut flat (a wide tip reads as a mesa, a thin one as a point).
**Columns** (`SpireColumns.Apply`, the last step of `TerrainGenerator.Compute` after `FunkyTerrain.Build`): the forms'
cells go into the funky terrain's bands (`FunkyColumns`), OR-ed onto a funky column's band or onto a new band starting at
the column's ground; a column holding river or lake water keeps no cell up to `WaterHeadroom` over its water, so the water
fills and flows under an overhang; `FunkyCleanup` then drops stray flecks and fills dark pockets exactly as for the funky
terrain (it never decides across a chunk side, so a chunk side holds every form cell and neighbors meet without a seam);
and every banded column's height is raised to its band top. So the fill (`FunkyTerrain.FillColumn`: grass on exposed
tops, soil under, stone faces and undersides), the cliff strata, trees on the tops, skylight, the map and the far LOD all
see the spires with no hook of their own. **The fall** (`SpireFalls`): when the nearest of the closest
`WaterConfirmations` lake or river hits within `WaterSearchRadius` of the center really holds water, the cluster rolls
`FallChance`; then its first form is a horn standing on the bank, leaning along the cardinal step toward the water so its
tip ends `TipOverWater` columns past the bank. The fall is an ordinary `WaterfallSite` judged on the real columns: the
spring row is the farthest column along the lean holding any of the horn's upper half, the spring a block under that
column's top, the lip the next column out, which must be clear of every form of the cluster from the water to past the
spring, the drop `FallMinDrop..FallMaxDrop`, `FallMinWidth..FallMaxWidth` lanes, and `WaterfallSites.TrySlot` (shared
with the cliff falls) joins the lip to the water; `SpireFalls.ShapeColumn` cuts the slot (the spring rows are the horn's)
and `WaterfallStamp` writes the source, lip and falling sheet and seals the spring in stone, the state the fluid
simulation settles into, so nothing moves when it wakes. A cluster with no water near has no fall; about three in four
rolled falls pass the verdict (the rest keep the horn dry). Cliff falls stay out of every cluster's box, and trees out
of a spire fall's box. The client receives the cells like any other chunk (nothing new on the wire). **Cost**: a spire
chunk column's `Compute` costs about 1.0 to 1.6 ms against 0.4 to 0.8 ms for its plain neighbors (the per-cell sweep
over the forms' boxes and the cleanup flood); the cluster verdict costs under 1 ms and the fall verdict under 2 ms, once
per cluster (`PERF.md`). `visual-examples/funky-spires.json` (`VOXEL_TIME=147`) films a river cluster's fall from the
bank, its foot and from above, a lake cluster from its bank and above, and a dry cluster. Tests: `SpireTests`.

**Mega arches** (`WorldGen/Arches/`, tuning `MegaArchConfig`, Dynamic only). Free-standing rock arches from a small
two-legged arch up to a landmass on thick legs (the Hvitserkur look): a row of 2-4 irregular pillars, wider at the
foot, under one thick roof slab with a rugged grassy top, and open arches between them, standing in shallow to
medium sea or a big lake (the arches open at the waterline) or on grassland and hill country (open ground under
them). They grow out of the existing funky shape code rather than a parallel system. **Where** (`MegaArchSites`): one
candidate per `CellBlocks` cell (chance `Chance`, kept `CellMargin` off the edges), out of the `SpawnClearRadius`, away
from the lava rivers, Charred and desert. A center on the Ocean or on lake or river water (`SurfaceWaterWeight`) is a
wet arch; any other is a land arch, which needs forest, steppe, savanna or taiga below the snow line, off an extreme
range's bare body. The size is `u^SizeSkew` of a hashed unit (so the large ones are rare: about two in three arches
are small, one in eight huge; on the default seed about one arch per 765 x 765 blocks, 258 in a 12,288-block square
against 96 before the 2026-12-13 raise, two in five of them wet) and drives the pillar count, radius and span, the crown, the roof
thickness, width and dome. The arch's box must miss every `FeatureExclusion` footprint, the volcano cones, the sea
cliffs, every spire cluster's box by `SpireGap` and the funky terrain (`FunkyTerrain.Reshapes`, every
`FunkySampleBlocks`), so arches, spires and funky patches stay apart. The floors come from the real columns (`WaterfallProbe`, computed without spires, arches
or falls): a wet arch needs every pillar and arch middle on water of the center's level, each pillar `MinDepth..MaxDepth`
deep; a land arch needs its whole footprint dry, its ground spread under `LandMinSpread..LandMaxSpread` (by size) and
`LandMinAboveSea` over the sea, and its crown stands over its highest ground. The verdict is cached per cell.
**Shape** (`MegaArch`, rolled by `MegaArchLayout` from the cell hash, so no two sites look alike): the heading is any
angle of the full turn (an arch is not symmetric along its axis). Each leg is a `SweptForm` (the spires' shape: a
skirted foot, ledges and lobes, leaning a little toward the middle and to one side) rising from its own floor into the
roof, its radius the site's times 1 +- `RadiusJitter`, each span's clear gap the site's times 1 +- `SpanJitter`. The row
wanders: each leg stands up to `RowWander` roof half-widths off the straight axis and the roof's center line follows
the legs in smoothstep S-bends (`MegaArchRow`), each leg a further `CrossJitter` off that line. The deck lifts or drops
over each leg by up to `MaxPillarLift` (less on small arches) and slopes along the axis by up to `MaxTilt`, eased between
the legs, so it steps and slopes; each span rises its own share (`SpanRiseMin..SpanRiseMax`, more over a wider gap)
with its own soffit `sin^p` (`SoffitPowerMin` a flat, squarish vault .. `SoffitPowerMax` a round, pointed one), and the
whole deck is raised where needed so every span's crown clears the floor by `MinOpening` and every seat by
`SeatClearance`. One end leg (either end) may be a spire leg (`SpikeChance`, from `SpikeMinSize`) that rises
`SpikeMinRise..SpikeMaxRise` past the roof to a point or a stub (`SpikeMinTip..SpikeMaxTip`). The roof is a superellipse
slab along the wandering line: its underside sits on each leg's seat (`PillarSeatShare` of its radius) and vaults
between the leg faces, with value-noise jitter and a lifted rim; its top carries two bump noises over one of five
profiles (`MegaArchTop`, shares `RuggedShare`..`OverhangShare`, the rest tapered; `MegaArchRoof`): rugged (a gentle
dome), flat (a level, stepped deck), domed (a high dome falling to the rim), overhang (a roof `MaxRoofWidthScale`
wider over slimmer legs, `OverhangPillarStretch`, its underside lifting toward a thin lip) or tapered (sides leaning in
toward a narrower ridge). A column holds one roof run, and where a leg reaches near its full height in a column
(`JoinDepth`) but stops up to `JoinGap` cells under the underside, the cells between are rock (`JoinFrom`), so no fleck
floats and no pocket hides inside.
**Vines** (`MegaArchVines`, in the cliff vines' stage of the fill): a site whose climate is neither cold (`ColdOf` under
`VineMaxCold`) nor dry (`DryOf` under `VineMaxDry`) carries vines with `VineSiteChance`, at a rolled density: strands of
hanging moss (jungle vine where `JungleOf` reaches `JungleVineMin`) hang `HangMinLength..HangMaxLength` from the roof's
underside, and `cliff_vine` runs `SideMinLength..SideMaxLength` down its outer walls (facing away from the rock). Each
strand is a function of the arch and its column alone: it starts on the arch's rock with air under or beside it, runs
only through cells off the rock and stops `VineClearance` over the water or the column's ground, and is written only
into air. Its band (`WriteBand`) runs from the lowest floor of the arches meeting the chunk column to their top.
**Columns** (`MegaArchColumns.Apply`, the last step of `TerrainGenerator.Compute`, after the spires): the arch's cells are
OR-ed into the funky bands (a new band starts at the column's ground or sea floor) and the height is raised to the band
top; each touched column is sealed, so the carvers and underground stamps measure from its ground (`CarveTop`) and no
cave, lava or gravel pocket opens in a pillar. No cleanup runs (the shape is whole), so a chunk side never cuts it and
neighbors meet without a seam. Water stays: a wet column keeps its bed and level, and the fill floods every band cell the
arch leaves open up to the level, the cells in the band under the level are stone. The fill, the cliff strata and the ores
(exposed coal reads as dark patches on the walls, as on any cliff), skylight (the vault centers keep 8 or more), the map
and the far LOD all see the arch with no hook of their own. Trees (`TreeFooting`), ruins, towers, cliff falls and the
offshore features stay out of an arch's box. The server generates the cells and a client receives them like any other
chunk (nothing new on the wire). **Cost**: a chunk column an arch crosses pays about 0.3 ms more in `Compute` (about
1.5 ms against 1.2 ms warm); every other column pays one cached cell lookup (well under 0.01 ms) (`PERF.md`).
`visual-examples/mega-arches.json` (`VOXEL_TIME=147`) films a small, a medium and a huge arch on the sea and on land
from the water or the ground, and through each one's first arch; `visual-examples/mega-arch-variety.json` films twelve
sites side on and from above (every top profile, wandering rows, spire legs at either end, mossy and jungle vines).
Tests: `MegaArchTests`.

**Shattered scorchlands** (`WorldGen/Scorch/`, shared shapes in `WorldGen/Shapes/`, tuning `ScorchConfig`, Dynamic only).
The Charred province's interior is wrecked land: almost no stretch is plain. **Strength** (`ScorchStrength.Of`) rises
from 0 at `StrengthStartProvince` (one ecotone band past the Charred line, so the fringe and Legacy worlds are untouched
bit for bit) to 1 at `StrengthFullProvince`, and fades under desert weight, surface water and a volcano's cone.
**Districts** (`ScorchDistricts`): a jittered Voronoi (`Shapes/JitteredCells`, cells of `DistrictBlocks`, salt `SCHD`)
gives each cell one `ScorchDistrict` kind (Shattered plateaus, Fissured, Cratered, Ridged, Sinkholes, Dunes, Slabs,
Shards), blended with the second-nearest across a `DistrictFade` band so district borders slope instead of stepping.
Every district also carries a sparse share of its neighbors' features (fissures, craters, sinkholes), so even a dune
sea is cut.
**Heightmap** (`ScorchRelief.Apply`, in `TerrainGenerator.Compute` after the crater soil, noise offsets 401..410; a
column already holding a lake, pond or river level is left alone, so its level stays the far LOD's pure one):
shattered plateaus lift jittered blocks by their own tilted planes with cracks between them; fissures are warped
ridged-noise lines cut 16..30 deep with raised lips (a coarse and a fine set), the deep core of a strong fissure holding
static lava one cell over its floor; craters (`ScorchCraters`, hashed, dense in Cratered districts, sparse elsewhere)
are bowls with a raised rim and an outer apron, about half floored with obsidian glass; ridges are warped upthrusts
with a steep scarp, a gentle back and broken teeth on the crest; sinkholes (`ScorchSinkholes`, cached verdicts) are
collapsed shafts with a slumped rim, a ledge and, in most, a shallow lava pool; ash dunes are warped crescents of ash
(`ScorchSurface.Ash`, laid `DuneAshDepth` deep by `ColumnCache`); obsidian scars are thin glassy streaks
(`ScorchSurface.Glass`). The column keeps its cinder soil everywhere (never bare stone, which would grow rock-salt
patches), and the height is clamped `CeilingClearance` under the relief ceiling. Lava columns lose their cave entrance.
**Forms** (`ScorchForms`, cached per `FormCellBlocks` cell, by district kind): obsidian **shards** (leaning `SweptForm`
needles), basalt **slabs** (`Shapes/TiltedSlab`: thick, jagged-edged plates tipped up out of the ground, half buried)
and **floating rocks** (`Shapes/FloatingRock`: flat-domed, keeled, lobed masses hovering `RockHover` over the ground).
A form needs strength `FormMinStrength` and dry ground, and its ground is `ScorchRelief.GroundAt`, so it stands on the
wrecked surface. `ScorchColumns.Apply` (after the mega arches) ORs the forms' cells into the funky bands (through
`Shapes/BandShapes.Bits` over any `ISolidShape`), keeps `LavaHeadroom` air over lava, runs `FunkyCleanup.Clean` with
`OpenAirDepth` (so small floaters are dropped but the lit air under a floating rock is not filled into a stalk), seals
the touched columns (no cave or ore pocket opens in a form) and raises the heights; `ScorchColumns.StampMaterials`
(after `BiomeStone`) paints shards obsidian and slabs basalt. Ruins and towers stay out of a form set's box
(`ScorchForms.Meets`). All of it is a pure function of position and seed with no cross-chunk writes; `WorldSeed.Apply`
reseeds the noises and clears both caches. The far LOD, map, server and clients read the real blocks (nothing new on
the wire). **Cost**: a fully scorched chunk column pays about 1.9 ms in `Compute` warm against about 1.0 ms for a
temperate one (`PERF.md`); every column outside the province pays one province read. The shapes in `WorldGen/Shapes/`
(`JitteredCells`, `ISolidShape`, `BandShapes`, `TiltedSlab`, `FloatingRock`, and `SweptForm` now implementing
`ISolidShape`) are shared for later anomalies elsewhere. `visual-examples/scorchlands.json` (`VOXEL_TIME=147`) films two
wide aerials, one shot per district kind, the floating rocks, a fissure, the lava pits and eye-level views. Tests:
`ScorchTests` (every kind appears inside and none outside, almost nothing plain, determinism, seams, no small floaters,
lava walled in).

**Frozen wasteland shape** (`WorldGen/Frost/`, tuning `FrostTerrainConfig`, Dynamic only). The Frozen tundra is no
longer an arid flat: its land is rough plains split by cracks, spiky ranges and blocky massifs. **Weight**
(`BiomeClassifier.FrostOf`, out of the nine-out `WeightsForOcean`): `smooth(ColdBiomeMinCold, ColdFull, cold) *
smooth(0.5, DryFull, dry) * (1 - ocean)`, faded out across the ecotone band below a Charred province (which outranks the
frozen line in `Classify`), so it is above 0 only on the frozen side of the Frozen line and exactly 0 in a Legacy world.
**Shape** (`FrostTerrain.Apply`, in `LandHeight` on `forestHeight` after the knolls and before the river valley, so a
river dries out as it climbs into a range): a zone noise (`ZoneFrequency`, offset 881) gives the plains where |n| is
small, **spiky ranges** where it is high and **blocky massifs** where it is low, each faded in across
`ZoneStart..ZoneEnd`, so a range and a massif always meet through plains. The plains take broad frost-heave swells and
low pressure ridges (`Plain*`, `Heave*`); a range takes a warped ridged octave squared into knife ridges with a finer
one riding on it (horns where they cross) and a faint third for teeth, raised to `SpikePower` under a broad height
envelope (`Spike*`, `Envelope*`; crests past `SpikeBareShare` of the height are bare rock the strata band); a massif
is a broad lump terraced into `BlockyStep` treads with sheer risers (`MathUtils.Terrace`), broken into
`BlockCellBlocks` Voronoi blocks each 0..`BlockMaxExtraSteps` steps higher (salt `FROB`). The sum is scaled by the
weight and passed through `TerrainPeaks.DynamicSoftCeiling`; off the weight `Apply` returns its input itself.
**Cracks** (`FrostCracks`, cut into the heightmap in `Compute` with the ravines and canyons, so the far LOD shows them
and a deep one strips its column to rock the cold strata band): the edges of a jittered Voronoi (`Shapes/JitteredCells`,
`CrackCellBlocks`, salt `FRCR`) looked up at a warped position (`CrackWarp*`), so a crack runs in kinked straight
segments and meets others at three-way junctions; a mask noise keeps only some edges (finite cracks, tapered ends)
and a sparser finer partition (`BranchCellBlocks`, salt `FRBR`) adds side branches. Width (`CrackMinWidth..Max`, an
edge gap of about twice the half-width) and depth (`CrackMinDepth..Max`, skewed shallow) vary along a crack, each block
jitters the width (salt `FRJT`). Cracks key on the plains' share (`FrostTerrain.Apply`'s `crackShare`: the weight times
the share no mountain zone takes) and the ravines' shore and surface-water fade. **Water**: a crack never opens on a
column that holds water, nor within `CrackWaterClearance` blocks of any (`FrostCracks.ClearOfWater`: every column of
the square round it has no `WaterBodies.WaterLevelAt` level and no hot spring meets it, `HotSpringGenerator.Meets`), so
no sea, lake, river, wetland or spring can drain into one; a chunk's columns share those samples through
`CrackWaterMemo`. `TerrainGenerator.CutDepthAt` includes the cracks (its `out crack` overload reports them alone), so a
worldgen anomaly keeps its foot off them. Shots: `visual-examples/frost-terrain.json` (`VOXEL_TIME=147`). The rules:
only on Frozen land and never in Legacy, mountain zones rougher than the plains and the massifs
stepped, cracks in the heightmap and never beside water.

**Worldgen anomalies** (`WorldGen/Anomalies/`, shared shapes in `WorldGen/Shapes/`, tuning `AnomalyConfig`, Dynamic only).
Old-alpha oddities over the rest of the world, each one big coherent form. **Where** (`AnomalySites`): one candidate per
`CellBlocks` (176) cell, rolled with `Chance`, kept `CellMargin` off the edges; the land at the center picks the kind from
a weighted table (`KindFor`): a **coast** (the Ocean biome no deeper than `CoastMaxDepth`, or land with ocean weight over
`CoastOceanWeight`) draws floating islands, sea needles and overhangs; **mountain** land (over the rock line) needles,
overhangs, slots and islands; then forest (islands, hollow hills, overhangs, sinkholes, a few of the rest), taiga and
frozen (needles, slots, overhangs, sinkholes, hollow hills), steppe (pillars, mushroom rocks, slots, hollow hills),
savanna (mushroom rocks, pillars), jungle (islands, sinkholes, pillars) and the desert (mushroom rocks, slot canyons,
needles, sinkholes, all bare rock: `BandCover.Bare`, so no sand hangs). None stands on Charred land or its fringe (the
scorchlands have their own), in a wetland, by a lava river, in the `SpawnClearRadius` or the deep sea. The kind's
builder (`AnomalyForms`) is tried at the center and then at up to `SpotTries` spots of the cell on the same land, the
first whose ground holds it kept, and the whole box must miss the volcano guards and the erg (`FeatureExclusion`),
every spire cluster and spire fall, mega arch, sea cliff and waterfall, every hot
spring and oasis pond (each digs and floods its own pool, which a cut or form would split), and the funky terrain (sampled every
every spire fall, sea cliff and waterfall, every spire cluster's, mega arch's and rock monolith group's box by
`LandmarkGap` more (so two
kinds of landmark never crowd one spot), and the funky terrain (`FunkyTerrain.Reshapes`, sampled every
`FunkySampleBlocks`, since the forms are measured on the plain land height). Every spot a form stands on is dry, not
ocean (but a coast's shallow sea) and uncut by a ravine or canyon (`TerrainGenerator.CutDepthAt`). The verdict reads
the column functions and those features' verdicts only (they measure `WaterfallProbe` columns, which carry no
anomaly), so it is cached per cell and ruins and towers keep clear of it (`AnomalySites.Meets`).
**Kinds**: **floating islands** (`FloatingRock`, `IslandMinRadius..Max` 8-15, hovering `IslandMinHover..Max` over the
highest ground under them or over the sea, a keel of 1.1-1.9 radii, up to two lesser islands); **giant overhangs** (one
`TiltedSlab` 24-40 long, 12-20 wide, 4-7 thick, its long axis down the steepest of eight headings, its back buried in the
hill and its front at least `LedgeMinGap` over the ground); **skinny pillars** (4-9 near-straight `SweptForm` posts 1.3-2.6
in radius rising 16-42 over the highest ground round their foot); **sky needles** (a tall `SweptForm` needle 60-118 high
on a skirted foot, up to two lesser ones, bare stone); **sinkholes** (`SinkholeCut`: a sheer wobbling shaft 6-12 in
radius, 32-62 deep but never under `SinkholeMinFloorY`, a shelf spiraling down half its wall, a slumped mouth; the ring
round it level within 12 and dry; its floor is uneven in every biome: hashed value-noise mounds up to
`SinkholeMoundHeight` over the lowest level one per `SinkholeMoundBlocks`, plus jittered rubble up to
`SinkholeRubbleHeight` banked against the wall from `SinkholeRubbleFrom` of the radius out, never under the floor level; a
desert one (`SinkholeCut.Desert`, the site's bare flag) is sandstone through: `SinkholeStone`, run in the fill right after
the cave palette and before `BiomeStone` and the arid strata, turns every plain stone cell of a column inside the shaft or
within `SinkholeShellThickness` of its wall, from its top down to `SinkholeShellDepth` under the floor, to sandstone, so the
slumped rim keeps its sand over sandstone and the ledge, the walls and the floor show no plain stone, and a loose pocket
(gravel, sand) under the column's soil turns to sandstone too, so none hangs over the shaft; ores, the rock salt
patches, caves and other blocks keep theirs; `visual-examples/desert-pits.json`); **slot canyons** (`SlotCut`: a 2.4-5 wide slot winding up to `SlotWander` off a line
of 70-120 blocks along the first of four headings whose middle stands `SlotMinHill` over both ends, its floor ramping
from one end's ground to the other's, so it daylights at both; `SlotBridgeChance` of them carry a **natural bridge**, a
level `TiltedSlab` spanning the slot under the lower rim with `SlotBridgeHeadroom` under it); **mushroom rocks** (1-4
stems with a `FloatingRock` cap 5.5-10 in radius, the stem lengthened by the rise of the ground under the cap); **hollow
hills** (`Shapes/HollowDome`: a lobed grassy dome 14-20 in radius on ground level within `HollowMaxGroundSpread`, its
shell `HollowShell` thick round a hall floored at the highest ground, lit by an oculus over `HollowSkylightShare` of the
hall's radius and a 4-wide, 5-tall doorway). **Columns**: `AnomalyColumns.Gather` collects the sites reaching a chunk
column once before the column loop; `Cut` lowers a sinkhole's or slot's columns there (bare walls inside, the slump keeps
its soil) on a dry column; `Apply`, after the scorchlands, ORs the forms' cells into the funky bands (`BandShapes.Bits`),
fills one-cell pinholes, runs `FunkyCleanup` with `OpenAirDepth`, seals the touched columns (no cave or ore pocket in a
form) and marks their `FunkyColumns.Cover`: `Earthen` (grass over dirt on every exposed top whatever the biome or shore
under it, so an island over the sea is green, and `ColumnCache` keeps at least `MaxSoilDepth` of soil) or `Bare` (rock all
through) for needles and desert sites. Both run only with `waterfalls` (the real columns), never in the probe. The fill,
the cliff strata, trees (they root on islands, roofs and caps), snow, skylight, the map and the far LOD all read the
real columns, so none needs a hook; the server generates the cells and a client receives them like any chunk (nothing
on the wire). **Frequency** (default seed, a 12,288-block square, 151 km2, after the 2026-12-13 raise of the other funky
features, which `Chance` 1 offsets so the anomalies hold their count): 996 sites, one per about 390 x 390 blocks: 253
floating islands, 237 needles, 154 sinkholes, 117 mushroom rock groups, 101 pillar clusters, 66 hollow hills, 41 overhangs
and 27 slot canyons. **Cost**: an anomaly's chunk column pays about 1.8-2.0 ms in `Compute` against 1.2-1.3 ms plain, other
columns one cached lookup per chunk column (`PERF.md`). `visual-examples/anomalies.json` (`VOXEL_TIME=147`) films every
kind. Tests: `AnomalyTests`.

**Rock monoliths** (`WorldGen/Monoliths/`, tuning `MonolithConfig`, Dynamic only), after the Wuyi mountains: rare
landmark groups of one to three massive freestanding rock towers, fins and domes, the big cousins of the anomalies'
skinny pillars. **Where** (`MonolithSites`, its own site grid, salt `MONO`): one candidate per `CellBlocks` (384) cell,
rolled with `Chance` and kept `CellMargin` off the edges, tried at up to `SpotTries` spots of the cell. A spot holds a
group when it is forest, steppe, savanna, jungle or taiga, below the snow (`SnowColdThreshold`) and the rock line, off an
extreme range's bare body (`ExtremeRanges.FunkShare`) and a wild massif, away from the Charred province, the lava rivers,
the volcano cones and guards and the erg, and out of the `SpawnClearRadius`. Every monolith's footprint (sampled every
`SampleStep`) is dry land of those biomes (no lake or river weight, no sea, desert, wetland or Charred column) uncut by a
ravine or canyon, its ground spreading at most `MaxGroundSpread` and standing `MinGroundAboveSea` over the sea. The
group's box misses every spire cluster and mega arch by `LandmarkGap` more, every spire fall, sea cliff, waterfall, hot
spring and oasis (`AnomalySites.SmallWaterMeets`) and the funky terrain, and no sea column lies within a footprint's
radius plus one of any monolith (`SeaReach.Meets`). The worldgen anomalies keep their `LandmarkGap` from a group, and
ruins and battle towers keep out of its box (`MonolithSites.Meets`), never the reverse, so existing spires, arches and
falls stay where they were. **Shape** (`Monolith`): the main monolith is a **tower** (`TowerShare`; 16-28 across, 1.8-3.2
times as tall as wide), a **fin** (`FinShare`; a slab 1.8-2.5 times longer than wide) or a **dome** (24-40 across, about
as tall as wide, its shoulder rounding a third of its height), 40-90 high over the highest ground round its foot; with
`SecondChance` and `ThirdChance` a lesser one of any kind (`SatelliteMinScale..MaxScale` of the size, never as tall)
stands beside it, `SatelliteMinGap..MaxGap` from its outline (a negative gap merges them at the foot). The section is an
ellipse times the low lobes of a `LobedOutline` (`Lobing`), bulging out by up to `MaxBulge` at mid height and leaning up
to `MaxLean` by the crown; integer-count vertical ribs (`RibDepth`) and a hashed per-column jitter streak the faces,
`MinClefts..MaxClefts` clefts run down them, up to `MaxLedges` ledges step the face back on one side (green collects on
the step), and each `BedBlocks` bed shifts by up to `BedJitter`. Over its last few blocks a tower's or fin's section
rounds in as a superellipse (a tight rounded shoulder) and a dome's over a third of its height, stopping short of the
point so the crown stays level and wide enough for trees. A talus skirt (`SkirtMinWidth..MaxWidth`, fading over
`SkirtHeight`) and `MinBoulders..MaxBoulders` boulders out to `BoulderReach` past the outline meet the ground; the body and
every boulder run straight down under them, so they sit on any slope. The crown stays under the ceiling and at most
`MaxCrownOverRockLine` over the rock line, so no altitude snow settles on it. **Columns** (`MonolithColumns.Apply`, in
`Compute` after the mega arches, only with `waterfalls`, never in the probe): the forms' cells are OR-ed into the funky
bands from each column's ground, a one-cell pinhole filled, every touched column sealed (no cave or ore pocket in the
rock) and raised to its band top. No cleanup runs (the shape is whole), so a chunk side never splits it. The fill wears
the biome's cover straight on the stone (a sealed band), so the crown and every ledge are green and the faces bare stone
banded by the cliff strata; trees root on the crown, and skylight, the map and the far LOD read the real columns, so
none needs a hook; the server generates the cells and a client receives them like any chunk (nothing on the wire).
**Frequency** (a 12,288-block square round the origin, 151 km2): seed 1337, 15 groups (22 monoliths) against 93
skinny-pillar clusters; seed 304621033, 13 groups (20 monoliths). The nearest group to (-6221, -2915) on seed 304621033
stands at (-7092, -3198), about 915 blocks west, a savanna pair. **Cost**: folding a group into a chunk column costs
0.1-0.3 ms (per-level tables built once per monolith, the angle terms once per column); other columns pay one cached
lookup per chunk column (`PERF.md`). `visual-examples/rock-monoliths.json` (`VOXEL_SEED=304621033`, `VOXEL_TIME=147`)
films six groups from a distance, from the ground and over the crown. Tests: `MonolithTests`.

**Giant leaning rocks** (`WorldGen/LeaningRocks/`, tuning `LeaningRockConfig`, switch `LeaningRocks`, Dynamic only): huge
single wedges of bare gray rock standing alone on open grassland like a shark's fin, more than half of them with a
smaller one beside them leaning the same way. **Where** (`LeaningRockSites`, salt `LEAN`): one candidate per `CellBlocks` (384) cell, rolled
with `Chance` and tried at up to `SpotTries` (200) spots, the first that holds the large rock kept: steppe, savanna or a forest's
open stretch (`ForestOpenness` over `MinOpenness`), below the snow, off the Charred province, the plain level within
`MaxPlainSpread` on a ring `PlainRing` past the rock and within `MaxGroundSpread` under it, dry and uncut. Each rock's box misses every
other landform (ranges, rock towers, earth pillars, lava rivers, falls, sea cliffs, hot springs, funky terrain, and by
`LandmarkGap` more the spires, arches, monoliths, anomalies, desert formations and karst islets) and every cliff prow's box (the prows never ask back), so none of them moves.
Ruins and towers keep out of the box (`Meets`); trees by their own crown's reach (`TreeFooting`), and ents, boulders, logs and
hill outcrops by a few blocks, off the rock itself (`IsNear`). Nothing clears the grass round it, so a field may run up to it.
**Shape** (`LeaningRock`): a ramp climbs the back from the ground to the tip, 44-64 high, never steeper than `MaxStep` a block
(so the level crest up it is walked in single-block steps, tail to tip); the sides fall steeply from the crest, each with its
own reach, which makes the plan a teardrop; the front leans out `MinOverhang..MaxOverhang` of the height over its own foot and
draws back at the sides into a prow. The sides are a height per column, so they step in tall vertical columns, swelled by a
lattice field, fluted in two-block strips and squared off into flat plates where a second field runs high. Each column is one
run of cells; `Carve` works them all out on the first read and drops any chip not joined to the rock. **Columns**
(`LeaningRockColumns.Apply`, in `Compute` after the karst islets and every cleanup, only with `waterfalls`, never in the probe):
the runs are OR-ed into the funky bands, sealed, with the cover `BandCover.Boulder`: bare rock, while the ground
under the overhang keeps its own grass. `LeaningRockColumns.Stamp`, in `ChunkTerrainFill` (and `DistantTerrainFill`) after the ores, the cave palette, the
biome stones and the strata, then lays every cell of the rock as plain stone with cobble patches (most near the foot), so it is
one gray stone in every biome and holds no ore. Skylight, the map and the
far LOD read the real columns, and clients receive the cells like any chunk. **Frequency** (a 12,288-block square round the
origin, 151 km2): seed 1337, 49 sites, 28 of
them pairs (38 on the steppe, 5 savanna, 6 forest clearings); seed 304621033, 21 sites, 14 pairs (13, 5, 3).
**Cost**: `PERF.md`. `visual-examples/leaning-rocks.json` (`VOXEL_TIME=147`). Tests: `LeaningRockTests`.

**Dry towers** (`WorldGen/DryTowers/`, tuning `DryTowerConfig`, switch `DryTowers`, Dynamic only): rows of two to four colossal,
sheer rock towers side by side in the drier lands, after the Tre Cime, parted by clefts down to their feet and standing on the
shoulder of a wide scree slope. **Kinds** (`DryTowerKind`, no two alike in a row): flat and broken with a tooth, a blade under one
slanting plane, rounded, stepped, horned. **Rock** (`DryTowerRock`, `DryTowerPaint`): pale gray limestone on the steppe, buff or
gray in the savanna, red or pale sandstone in the desert, with thin level beds that break off, stains down the faces and dark cracks.
**Where** (`DryTowerSites`, salt `DRYT`): at most one group per `CellBlocks` (1536) cell, in two stages. `CandidatesAt` tries up to
`SpotTries` spots and keeps up to `MaxCandidates` whose land fits: steppe, savanna or desert off the coast, the Charred province
and the snow, dry, uncut and level enough round the towers, and none of the `EarlyLandforms` (funky terrain, ranges, ergs, oases...)
on the towers' own ground. `SiteAt` then takes the first the `LateLandforms`, whose verdicts cost more, leave room too (`Settle`); it is
asked only where a chunk column meets a candidate's box. **Nothing else moves**: dry land is full of small landforms, so only the
ground within `CoreClear` of a tower must be free of them. Farther out the slope gives way: `DryTowerGround` marks the `ClearTile` tiles
another landform holds, and the scree banks down to nothing before them (`Room`, `BankSlope`), as it does before a river. None of those
landforms asks back. Ruins, battle towers and mires keep out of a group's box; trees, ents, boulders, logs, outcrops and wheat off its slope.
**Shape**: `DryTowerPlan` is a convex outline of turned faces with cut corners, its walls battered a little and split into
columns, flutes, ledges and cracks by `RockStrips`; `DryTowerCrown` cuts the top; `DryTower` carves the column tops once and trims
needles. `DryTowerSlope` sinks along the row toward its low end and runs out in a hollow curve, farthest in front, with a cone of debris
out of every cleft. **Scree** (`DryTowerPaint.Scree`): the gray and red slopes mix close tones in fine streaks; the buff and pale
sandstone ones, whose rubble stands out against the ground, are one calm ground tone with rubble only in large patches: in the cones,
under the faces (`DryTowerSlope.DebrisAt`) and in a few long streaks. **Columns** (`DryTowerColumns.Apply`, in `Compute` after the leaning rocks, only with `waterfalls`, never in the
probe): the scree raises the heightmap over whatever the land does, so its edge has no step; towers and boulders are sealed funky
bands with the cover `BandCover.DryRock` (bare). `Stamp`, in `ChunkTerrainFill` and `DistantTerrainFill` after the leaning rocks', lays the
rock and the scree. The map and the far LOD read the real columns, and clients receive the cells like any chunk. **Frequency** (a
12,288-block square round the origin, 151 km2): seed 1337, 4 groups; seed 304621033, 3. **Cost**: `PERF.md`.
`visual-examples/dry-towers.json` (`VOXEL_TIME=147`). Tests: `DryTowerTests`.

**Desert rock formations** (`WorldGen/DesertRocks/`, shapes in `WorldGen/Shapes/`, tuning `DesertRockConfig`, Dynamic
only). Classic desert rock scattered over the open desert: **buttes** (a wide, low `LayeredRock` base of stepped 2-block
beds, each rolling a set-back of up to 12 %, under a sheer, squarish tower that barely tapers and rounds only at its
shoulder, two in five crowned by a narrower summit block, with up to two smaller buttes or hoodoo `SweptForm` spires
standing apart beside it and, a third of the time, an alcove eroded into the base), **slender arches** and **great
arches** (one `ArchRib`: a rib swept along the upper half of a vertical ellipse from foot to foot, its section thick at
the feet and thinner over the crown, one leg up to 18 % thicker, roughened per 3-block stratum and by a lattice noise;
each foot on a low plinth pushed outward, and a great arch, thick on broad buttresses, now and then running on into a
long rock fin past one foot), **wave rock** (`WaveSwell`: three to five rounded elliptical domes summed into smooth
swells, a winding sine trough scoured through them) and **cave rocks** (a domed `LayeredRock` with a walk-through
tunnel the short way and one or two alcoves from its long ends, or one deep grotto you can stand in and look out of;
every hollow a `RockBore`: flat floor, rounded roof, flared mouths, roughened walls, height cut to leave
`HollowMinRoof` of rock over it). **Where** (`DesertRockSites`): one candidate per `CellBlocks` cell (chance `Chance`,
kept `CellMargin` off the edges, salt `DROK`), the hash picking the kind by weight (`KindFor`); the builder
(`DesertRockForms`) is tried at up to `SpotTries` spots of the cell whose center is desert by at least `MinDesertWeight`,
off the spawn clearing, the volcanic province and the lava rivers, and needs every form's ground dry, uncut desert
(`Fits` at the center and eight rim points), spreading at most `MaxGroundSpread` under it, and its top under the ceiling;
an arch also needs its opening clear (`OpeningClear`: `ArchMinOpening` cells of air under the crown over the middle of the
span). The whole box must miss the erg and the volcano guards (`FeatureExclusion`), every anomaly by `AnomalyGap`,
every waterfall and hot spring, every oasis by `OasisGap` and every desert sinkhole. The verdict reads the column
functions and those features' verdicts only (they measure `WaterfallProbe` columns, which carry no formation), so it is
cached per cell and ruins and towers keep clear of it (`DesertRockSites.Meets`). **Columns**
(`DesertRockColumns.Apply`, after the anomalies, only with `waterfalls`): each column's formation cells (the forms less
the hollows) go into the funky bands over its ground, tidied (`FunkyTerrain.Tidy`: a one- or two-cell fleck over air
drops, a pinhole fills); the columns are sealed (no cave, lava or ore pocket in the rock), `FunkyCleanup` runs with
`OpenAirDepth` (a pocket sealed between a leg and its plinth fills, every hollow stays open), heights rise to the band
tops, and the band's cover is `BandCover.Layered` (wave rock: `Swirled`). **Paint** (`DesertRockStrata`, from
`ColumnCache.GenerateColumn` after the fill laid the band as bare rock): layered rock wears 2-block beds warped by
`LayerWarpBlocks`, drawn from a warm palette (mostly red sandstone with orange, dark red and a rare cream bed) or a pale
one (mostly plain sandstone with cream, a little orange and red) by a region field over `RegionSpacing`, so one
formation reads canyon red and another Saharan pale; wave rock wears a repeating run of 1-block orange, red and cream
laminae (the red deepened to dark red in some runs) swept by a strong two-octave warp (`WaveWarpBlocks`), so the
stripes curve round the swells; an exposed top `SandDrift` over the ground, on the ground, drifts to sand. Three tiles
were added for the beds (`orange_sandstone`, `cream_sandstone`, `dark_red_sandstone`, placeholders in `USER_TODO.md`).
No flora of its own: the desert flora's own rules decide what grows near the rock. The fill, skylight, the map and the
far LOD read the real blocks; the server generates the cells and a client receives them like any chunk (nothing new
on the wire). **Frequency** (default seed, a 13,000-block square round the origin): 87 formations (21 buttes, 23
slender and 18 great arches, 16 wave rocks, 10 cave rocks). **Cost**: a chunk column a formation touches pays about 2.6
ms in `Compute` against 1.1 ms plain; the verdict about 0.4 ms per cell, once. `DesertRockTests` (every kind turns up,
only in the desert; spawn, erg, volcano, anomaly, oasis and tower clearance; nothing floats; an arch's span is open under
its crown; every hollow is roofed and reaches the sky from its mouths; the rock shows several sandstone strata and no
plain stone; pure of the seed); `visual-examples/desert-rocks.json` (`VOXEL_TIME=147`, or 760 for golden hour).

**Desert hollows** (`WorldGen/DesertHollows/`, tuning `DesertHollowConfig`, switch `DesertHollow`, hash salts `HO..`, no noise
offsets: every field is a `ValueLattice`, Dynamic only): wide basins of bare layered rock sunk into the red desert, with a few deep
winding clefts ("slots") in their floor where tall dark ironbarks reach for the light.
- **Where** (`DesertHollowSites`): at most one per `CellBlocks` (1,024) cell, rolled at `Chance`. Red desert is patchy, so the cell's
  spots (a jittered grid of `SpotStep`) are tried in a rolled order, first at the rolled size, then at the smallest. A spot is red
  (`DesertZones.RedGroundAt`), desert all over, dry, uncut inside the rim and within `MaxLandSpread`. `RangeChance` of them first look for
  room for a raised rim, whose foot may stand on any dry land that is not too uneven, and keep a level rim where the cell has none (many do
  not, so the chance is far above the share that comes out). It gives way to the mountain ranges (`RangeSites.IsNear`), sand seas, volcanoes, pyramids, trails, oases, hot
  springs and dry towers (`TowerGap` blocks off their slopes). The small features give way to it in turn: ruins, battle towers, wells,
  boulders and mires keep clear (`Meets`), and underground rooms stay under it (`GroundPoints.CoverTop`). Desert rocks, anomalies,
  sinkholes, oil pools and salt flats stand in verdicts the towers read, and a hollow reads the towers', so **none of those verdicts may
  ask for a hollow**, not even through the probe columns they measure (`Compute` with `waterfalls` false): they keep their own, and one
  that a hollow swallows is left out only where it is written or looked up as written (`InHollow`, `TryGetWritten`).
- **Shape** (`DesertHollow`, plan `HollowPlan`): every column is one sealed funky band from `Datum - DatumRow`, so no cave opens in the rock
  and a bed lies at the same height in every wall, fin, tower and cleft. The outline (`HollowRim`) is lobed and longer than wide, with
  alcoves bitten out of it; a wall is beds that stand out and back, under a softer neck and a pale cap where one is left, parted by
  upright joints (`HollowJoint`); a lower bench, fins that break into columns, capped towers (never above the plain), rubble at
  the feet, fallen slabs and shallow gullies. A run of rock that hangs is kept only within `CarrySteps` columns of grounded rock.
- **Level rim** (`HollowEdge`): the land eases to the datum over `ApronBlocks`. The pale cap is left in patches, mostly on noses and
  on most fins and towers, and the bare rock between is worn lower; one side stands higher than the other; sand spills over the rim in
  places and lies in a fan down to the floor, and `OpenSideChance` of the basins open out into the desert on one long side.
- **Raised rim** (`HollowRange`, about one hollow in three): a small range of layered red rock round the basin, 30 to 38 blocks at its
  highest summits. It has no caps and no spills; it climbs from the basin's wall to an uneven crest and falls outside in a long slope
  (`RangeRun` blocks a row) with a gradual foot under rubble and sand, stepped by its beds and cut by gullies. `HollowPass`es part it: one low
  one where the way out crosses, and 1 to 3 saddles. Its band starts higher (`RangeDatumRow`), so the summits fit in the 128 rows, and past
  the foot the land is left alone.
- **Clefts**: the main one comes down a ramp from the basin's floor and winds across the middle, 2 to 6 branches leave its floor
  sideways and pinch out. They are cut last, row by row, leaning and fluted with the height; the lowest rows keep the floor's width. A
  line that would cut the ramp is turned down (`CrossesRamp`, `MeetsOwnRamp`), no other cleft cuts the ramp's rows (`RampRow`), the loose ground
  slopes down to its head (`RampBowl`), the way out is rolled again while a cleft parts it from that head (`LeadsToRamp`), and a notch with a fan of rubble leads from the basin over the
  rim (`Way`), so whoever falls in can walk out without a tool.
- **Dress** (`DesertHollowStrata`, `BandCover.Hollow*`): red, dark red and orange sandstone beds, folded and darker in the clefts,
  cream caps, red sand on floors only and always on rock. `GroundAt` says what grows: ironbarks in the clefts' rooms (`worldgen.hollow`,
  see `trees.md`), dead trees and a few dry shrubs on the basin, nothing else.
- **Frequency** (default seed, 16,384 blocks square): 12 hollows, 3 of them raised. Good sites:
  raised (3233, 4440) beside a dry tower group, (-5801, 4685); level (2935, 5530), (1523, 3890). `visual-examples/desert-slots.json` (`VOXEL_TIME=285`). Cost: `PERF.md`. Tests:
  `DesertHollowTests`.

**Double hills** (`WorldGen/Uplands/DoubleHills.cs`, `DoubleHillClimate.cs`, `DoubleHillTiers.cs`, tuning
`UplandsConfig.DoubleHill*`, Dynamic only). Hills on hills: most temperate hill country (forest, taiga, steppe, savanna) carries
stacked hills, so from a distance a big hill reads as carrying further hills on its shoulders. `DoubleHills.HeightDelta` is one term
added to the forest profile in `TerrainGenerator.LandHeightCore` right after the cordillera (so every height variant, the site
verdicts and the far LOD see it); it only ever raises land. Three tiers (`DoubleHills.Tiers`), each a smoothstep of its own noise
from `*Start` to `*End`, so each has a flank and a flat crest above `*End`, and each next tier eases in only where the tier
below's noise has climbed well past its crest's edge (`DoubleHillBackRide*`, `DoubleHillHumpRide*`). So a tier stands centered on
the crest below with a bench of plain crest round it, which is what makes the stack read:

- the **base**, a broad swell (offset 339, ~1/600, up to 20 blocks) hundreds of blocks across; below `DoubleHillBaseStart` it is 0
  and the valley between bases stays open;
- the **back hill** (offset 338, ~1/260, up to 14 blocks) on the base's crest;
- the **hump** (offset 340, ~1/130, up to 8 blocks) on the back hill's crest.

The weight is a regional mask (offset 337, ~1/1600, set low so only some regions stay plain) times
`(1 - ocean)(1 - desert)(1 - jungle)(1 - highland)(1 - Wetland.ShapeShare(wetland))`, eased down by `DoubleHillAridReduction` on the
semi-dry plains and faded out in the Dynamic spawn clearing (`TerrainRelief.DynamicSpawnClear`, so the spawn stays the lowland its
fixtures and the spawn rules know). The wetland fade uses the marsh's own shape share, so the term fades exactly where
`Wetland.Shape` pulls the land onto the marsh. On temperate land the term changes by at most two blocks between neighboring
columns (about 1.7 at most on the default seed): its flanks break into grassy steps, never a cliff or an overhang. The term is an
exact `0f` outside the mask, on sea, desert, jungle, highland and wetland land and at the spawn, so that land keeps its bits. On
the default seed (12,000 x 12,000 blocks, every Forest/Taiga/Steppe/Savanna column) about 54% of temperate columns are raised and
41% by 3 blocks or more (51% of the non-highland ones; 0.4% before the rework); about 26% carry a back hill and 9% a hump
(15% and 3% before the 2026-12-13 raise, which widened the base crest and let the back hill and the hump ride lower on
the tier below). The term
costs about 73 ns a column (at most four one-octave noises). `visual-examples/uplands.json` (`double_hills_*`,
`stacked_hills_*`).

**Earth pillars** (`WorldGen/Uplands/EarthPillars.cs`, `PillarSite.cs`, `EarthPillarStamp.cs`, tuning `UplandsConfig.EarthPillar*`,
Dynamic only). Tall, narrow, tapering dirt spires (12-26 above the ground, 3-5 wide at the base) with stone strata, grass on every
ledge and a stepped one-column point, standing in groups in snowless forest and taiga meadows. **Where**: a two-level hash: a field
per 192-block cell (chance 0.3, salt `EPFI`, a disc of 40-80 blocks) and inside a field one candidate per 24-block cell (chance 0.5,
salt `EPPI`), whose verdict (`EarthPillars.SiteAt`, a `GenerationalCache`, reset by `WorldSeed.Apply`) needs its center in a field,
`EarthPillarSpawnClearRadius` (128) from the origin, clear of every `FeatureExclusion` footprint, a Forest or Taiga biome below the
snow line (`ColdWeight < SnowColdThreshold`), no lake or river weight at the center or the rim, the rim's land height within
`EarthPillarMaxGroundSpread`, at least `EarthPillarMinGroundAboveSea` above sea and the top under the rock line. It reads only
`LandHeight`, never a pillar. **Shape** (`PillarSite.TopAt`): per level a turned, stretched ellipse whose radius tapers by
`(1 - t)^taper` with a per-ledge wobble, its center drifting along a whole-block lean, so the top level is exactly one column.
**Heightmap**: `TerrainGenerator.Compute` raises each covered column to its pillar top (`EarthPillars.Raise`, after the ravine cut and
the funk weight; a raised column's funk weight is zeroed so the funky terrain never reshapes a spire), deepening its soil by the raise
so the whole spire is dirt under grass, which the fill, the far LOD, the flowers and the cliff vines all see. **Blocks**
(`EarthPillarStamp`, stage `EarthPillars` after the cliff vines): the stone strata (`PillarSite.IsStone`: bands of
`EarthPillarMinBand..MaxBand` alternating dirt and stone up from the ground, a column's band edge jittered a block, a stone band covering
a column by `EarthPillarStoneCover`, the top `EarthPillarTopDirt` always dirt) replace pillar dirt only, after `TerrainStrata`, so their
stone stays plain. **Trees** (`EarthPillars.ClearsTree`, read in `TreeGenerator.TryGetSite` under the density gates): a field is an open
meadow keeping `EarthPillarFieldTreeKeep` of its candidates, and no trunk stands within `EarthPillarTreeClearance` of a pillar's widest
reach; the slope gate keeps them off the ledges anyway. **The cobwebbed alcove** (`EarthPillarStamp.TryPlanAlcove`): a pillar of base
radius at least `EarthPillarAlcoveMinRadius` rolls one by `EarthPillarAlcoveChance`, facing a hashed cardinal; walking out from the
center, the last pillar column is its mouth side and the one before its back, the first column past the pillar is the ground it opens
onto (within a block of the pillar's ground), and both alcove columns must keep a roof over the two-block hollow inside their dirt band.
The back holds a `pillar_chest` (Cobwebbed Chest, the `earth_pillar` loot table) facing out with a cobweb over it, the mouth a cobweb on
its top cell and air below, and plants on the two cells over the mouth's ground are cleared. The chest is sealed by the chunk fill like
every generated loot chest (`LootChestSeal`), so it rolls on first open, saves and syncs like the ruin and den chests.
`visual-examples/uplands.json` (`pillar_*`).

**Hill outcrops** (`WorldGen/Uplands/HillOutcrops.cs`, `OutcropShape.cs`, `OutcropSite.cs`, `HillOutcropStamp.cs`, tuning
`UplandsConfig.HillOutcrop*`, Dynamic only). Tilted, half-buried ribs of stone (a stratum breaking the surface) and a few low
rounded stones poking out of grassy slopes in loose clusters, 1-6 blocks over the ground. **Where**: a two-level hash like the
pillars': a field per 80-block cell (chance 0.85, salt `HOFI`; about 180 sites per km2 of the default seed's land round
the origin, 77 before the 2026-12-13 raise, a disc of 14-32 blocks, the cluster) and inside a field one
candidate per 11-block cell (salt `HOSI`), whose verdict (`HillOutcrops.SiteAt`, a `GenerationalCache`, reset by
`WorldSeed.Apply`) needs its center in a field, the rock clear of `HillOutcropSpawnClearRadius` (96) round the origin, off every lifted-land rim (`LiftedLand.CrossesRim`), a Forest,
Taiga or Steppe biome (none in the desert, savanna, jungle, snow or wetlands), a dry center column, a rim (radius
`HillOutcropSlopeRim`) whose ground spreads at most `HillOutcropMaxGroundSpread`, clear of every `FeatureExclusion`,
`SurfaceStructureFootprints` and `WaterfallSites` footprint, and passes `HillOutcropChance` scaled from `HillOutcropFlatKeep` on flat
ground to all of it once the rim spreads `HillOutcropSlopeFull` (so they crowd the slopes and hills and are rare on the flat). It
reads the column heights (`ColumnCache`), never a tree or a boulder. **Shape** (`OutcropShape.Build`, voxelized whole per site
so every chunk stamps the same cells): a rib is a thin (1-2 block) superellipsoid plate (`HillOutcropSquareness`) whose length
runs up the slope (the rim's uphill direction, jittered by `HillOutcropSlopeYawJitter`; a hashed heading on the flat), leaned up
to `RibMaxLean` round its length axis and pitched up `RibMinPitch..MaxPitch`, steeper than the hill, so its top climbs the slope
in a clear diagonal staircase like the reference's leaning slabs; a rounded stone (`HillOutcropRoundShare`) is low, squat and
elongated (`HillOutcropRoundAspect`), never a cube. Its center sits so the top reaches the hashed rise over the center column's
ground but no higher than `HillOutcropMaxLift` of its half height over the ground surface, so a good share stays buried; each
cell's inside test is roughened by a per-cell hash. The shape's cells are kept down to `HillOutcropBurial` under their column's
ground, and every column it reaches above the ground is filled with earth from the ground up to the shape's lowest cell there, so
the stone band rests on a soil bank, nothing floats and nothing overhangs; no higher than `OutcropShape.MaxRise` over the center's ground; and a site with a kept column over water
or under two blocks showing is dropped. **Material**: mostly plain stone, with sparse accents (about a tenth of the rock):
`HillOutcropCobbleShare` cobblestone and, on a mossy site (`HillOutcropMossyChance`), mossy cobblestone on `HillOutcropMossShare`
of its column tops. Most rocks (`HillOutcropCapChance` of ribs, `HillOutcropRoundCapChance` of rounded stones) wear a soil cap,
grass over dirt, on `HillOutcropCapCover` of the column tops along their low stretch (up to a hashed `HillOutcropCapShare` of
the rise over the ground), so the back blends into the hillside and the high end stays bare stone. **Blocks** (`HillOutcropStamp`, stage `HillOutcrops` after the dungeons, before the ice spikes and the
snow): cells above their column's ground go into air only, cells at or under it replace the soil but never a cave's air or a
fluid, each zeroing its state byte; after `TerrainStrata`, the cave palettes and `BiomeStone`, so the rock stays plain stone,
and before the surface scatter, whose plants need grass under them, so none stands on or floats beside the rock. Its band
reads the neighborhood maximum (`ChunkTerrainFill.FeatureReachChunks` includes `HillOutcrops.Reach`). **Clearance**
(`HillOutcrops.IsNear`, within `HillOutcropClearance` of a site's widest reach): no tree trunk (`TreeGenerator.TryGetSite`),
boulder (`BoulderGenerator.TryGetBoulder`) or fallen log (`FallenLogGenerator.TryGetPlacedLog`, both ends) stands there. The far
LOD shows the real blocks. Known gap: snow does not settle on an outcrop's top (the snow pass reads the column heights).
`visual-examples/hill-outcrops.json` (`outcrops_*`, low shots beside single ribs on the steppe, in the forest and
the taiga, and one from above).

**Big boulders** (`WorldGen/Features/BigBoulders.cs`, `BoulderShape.cs`, `BoulderSite.cs`, `BigBoulderStamp.cs`, tuning
`BoulderConfig`, Dynamic only). Lone angular rocks from knee-high stones to rare giants 6-10 blocks over the ground, sunk into
it, about a third of them a cluster of a big one and 1-3 smaller ones fanned out on one side, now and then standing in a lake's or
river's shallows. **Sites**: one candidate per `BigBoulderCellBlocks` (36) cell (`TerrainSites.TryRoll`, salt `BBLD`), kept with
`BigBoulderChance` times its center biome's share (`BigBoulders.BiomeShare`: the forest and taiga all of it, the steppe,
savanna, jungle, frozen, Charred, swamp and desert less, the ocean and mangrove none; the erg's dunes keep none through
`FeatureExclusion`), off `BigBoulderSpawnClearRadius` round the origin and every `FeatureExclusion`,
`SurfaceStructureFootprints`, `WaterfallSites`, cenote, desert sinkhole and jungle shaft footprint within `BigBoulders.Reach`,
and off a hill outcrop (`HillOutcrops.IsNear`). The verdict (`BigBoulders.SiteAt`, a `GenerationalCache`, reset by
`WorldSeed.Apply`) is the whole cluster voxelized (`BoulderShape.Build`) as a `BoulderSite`, so every chunk stamps the same
cells. **Shape**: each rock is a superellipsoid (`BigBoulderSquareness`) in its own frame, turned by a hashed yaw and leaned by
up to `BigBoulderMaxLean`, its half height hashed (skewed small; `BigBoulderGiantChance` of the main rocks are giants), its two
horizontal half extents a hashed aspect of it; cut by a near-flat top, `BigBoulderMinFacets`..`MaxFacets` steep facets (normals
within `BigBoulderFacetTilt` of horizontal, so they stand as flat walls rather than terraced slopes) and up to
`BigBoulderMaxChips` chips on the upper edges, each at a hashed share of the body's support in its direction; the inside test
is roughened per cell and every column filled as one span (the body is convex). It sinks `BigBoulderMinSink`..`MaxSink` of its
height under its center column's ground; cells deeper than `BigBoulderBurial` under their own column's ground are dropped. A
column hanging over its ground by at most `BigBoulderMaxGap` (or `BigBoulderMaxGapPerHalfHeight` of a big rock's half height)
is propped with stone down to it, a larger gap (a cliff edge) drops the rock, as do lava, the ocean biome, water deeper than
`BigBoulderMaxWaterDepth` at its center, a top past `SurfaceClearance` and fewer than three blocks shown. The main rock decides
the cluster; a failing satellite is left out. **Material** by the center's biome: sandstone or red sandstone in the desert,
basalt in the Charred land, stone elsewhere, with cobble where a hashed sinusoid field passes `BigBoulderCobbleThreshold` plus a
`BigBoulderCobbleSpeckle`, and on the upper side of the wet and wooded biomes' rocks moss (mossy cobblestone; overgrown stone
in the jungle) where a second field plus the biome's moss bias passes `BigBoulderMossThreshold`. A cluster whose center wears
snow (`SnowGenerator.HasSnow`) caps every column top with snow, since the snow pass only covers the column heights.
**Blocks** (`BigBoulderStamp`, stage `BigBoulders` right after `HillOutcrops`, same reasons): a cell above its column's ground
goes into air, a tree's leaves or water (a crown over the rock is pushed aside, a rock in the shallows breaks the surface),
never into wood or another stamp's block; a cell at or under it replaces the soil but never a cave's air or a fluid; every
write zeroes the state byte. Its band reads the neighborhood maximum (`FeatureReachChunks` includes `BigBoulders.Reach`).
**Clearance** (`BigBoulders.IsNear`, within `BigBoulderClearance` of any column a rock covers): no tree trunk
(`TreeGenerator.TryGetSite`), fallen log (both ends) or small boulder stands there, so no tree grows through a boulder. The far
LOD shows the real blocks. Known gap: the shaft head over an abandoned outpost (`OutpostShafts`) is missing from
`SurfaceStructureFootprints`, so it can be stamped through a boulder; `BigBoulderTests` (the same cells from every chunk across
borders) fails on one at (-56, 10, 51) until it is there. `StampGateTests` (`BigBoulders`);
`visual-examples/big-boulders.json` (`boulders_*`: a steppe cluster, the savanna and steppe giants, a desert sandstone rock, a
rock in a stream and a vista over the open steppe near the spawn).

**Lifted land** (`WorldGen/Uplands/LiftedLand.cs`, `LiftedLandSite.cs`, outline `Shapes/LobedOutline.cs`, tuning
`UplandsConfig.LiftedLand*`, Dynamic only). Irregular blocks of ordinary grass land pushed up whole: the top keeps the
land's own surface (grass, trees, the hills' shape), the sides are steep, battered walls of rock. **Where**: one candidate per
120-block cell (chance 0.85, salt `LIFT`), radius 9-38 (skewed small), kept outside `LiftedLandSpawnClearRadius` (96) plus
its reach, clear of a larger neighbor (`TerrainSites.YieldsToSizedNeighbor`, gap 8), and only where its center and eight
rim points all lie on dry grass land (ocean and desert weight 0, a `BiomeTraits.GrassFilled` biome: forest, taiga, steppe,
savanna, jungle), and no rock tower outline runs within its reach plus the gap (`RockTowers.IsNear`). The verdict reads only the climate and the tower verdicts (climate only too). **Shape**: a `LobedOutline` (three hashed cosine lobes summing to
`LiftedLandLobing` of the radius) pushed in or out per column by up to `LiftedLandRimJitter`, so the rim is broken rock;
the lift is 4-15 blocks, tilted up to `LiftedLandMaxTilt` rim to rim on a flat block; in `LiftedLandSlopeChance` (half)
of the blocks the top instead tilts steeply as a whole, a sharp `LiftedLandMinSlope..MaxSlope` (0.35-0.75) grade in a hashed
direction capped at `LiftedLandMaxSlopeTilt` center to rim on a wide block, with the rise raised so the low side (out to the
farthest lobe) still stands `LiftedLandMinRise` over the land as a wall; a hill outcrop stays off such a top too, since its
grade reads as a rim to `CrossesRim`. A block of radius 15+ is stepped in 45% of
cases by an inner block (35-65% of the outline) 3-7 higher. **Height**: a `LandHeightCore` term after the desert lerp
(`LiftedLand.Apply`), faded by the desert, wetland, range and coast weights, so every height reader (water, peaks, map,
far LOD) agrees; it is never added to the forest profile, so a river crossing a block keeps its lowland and cuts a gorge.
**Walls**: a wall leans out below its rim instead of standing straight up. Past the smooth outline (not the jittered
rim, so the face falls off monotonically along a heading) a column keeps `LiftedLand.Batter` of the rim's lift:
`(1 - t)^LiftedLandWallRunCurve` (1.4, steepest under the rim) over a horizontal run of 0..`LiftedLandWallMaxRun` (4)
blocks, dropped once it is under a block. The run is `LiftedLand.WallRun` of the outline point on the column's heading
(so it holds down the whole face): two octaves of hashed value noise (`LiftedLandWallRunPeriod` 12 and
`LiftedLandWallRunDetailPeriod` 5 blocks, the detail weighted 0.25, salt `LFR3`) through a smoothstep over
`LiftedLandWallRunLow..High` (0.27-0.73), so some stretches stand sheer, others spread over 2-4 blocks, changing smoothly
along the wall. The inner tier's wall leans out the same way over the block's top. `LiftAt`'s `wall` is negative on a
face column, so `Compute` (`LiftedLand.WallSoil`) bares the face (soil 0: stone on top, no grass) and thins a column
within `LiftedLandWallBand` inside a rim to `LiftedLandWallSoil`, a grass lip over rock, which the cliff strata band; the
arid strata (`TerrainStrata.OwnsColumn`) skip a face column (`LiftedLand.OnFace`), so in the steppe and savanna it keeps
the plain stone of the wall above it. Bare stone, the face takes the rock salt patches like any other bare column
(`RockSaltGenerator`). `MaxReach` and the per-site reach grow by the run; the verdict's own reach (spacing, grass-land
rim test) does not.
`visual-examples/rock-islands.json` (`lifted_*`); `visual-examples/lifted-slope.json` (steeply tilted blocks side-on,
and one up the slope from its low side); `visual-examples/lifted-walls.json` (`wall_*`: six walls side-on at eye level
from the ground, `VOXEL_TIME=147`).

**Foot shelves** (`WorldGen/Uplands/FootShelves.cs`, `FootShelfSite.cs`, tuning `FootShelfConfig`, switch `FootShelves`,
Dynamic only). Small flat grass shelves on rock, a form of lifted land: one candidate per 50-block cell (salt `SHLF`), kept
with `NearChance` within `NearBlocks` of a craggy range's foot and `FarChance` elsewhere, on dry grass land clear of rivers
(`MinRiverClearance`), the spawn, rock towers and wild massifs. The top is level, `MinRise..MaxRise` over the ground at its
middle; a third to half of the outline, facing roughly downhill, is a rough boulder wall with a bare lip, and the rest falls
at `SkirtGrade` (under one, so the steps down to the land are single blocks). The term is `max(land, top - drop)`, after the
lifted land: it only raises, is the land itself elsewhere, and where shelves overlap the higher one stands on the lower.
The verdict reads `TerrainGenerator.ShelfFreeLandHeight`. On sloping ground the wall can stand up to `MaxWall`.
`visual-examples/craggy-mountains.json` (`shelf_*`).

**Mountain passages** (`WorldGen/Passages/`, tuning `PassageConfig`, switch `Passage`, Dynamic only). Wide open ways
straight through a mountain, daylight at both ends, under a rough arch of rock with the mountain's own turf on it.
**Where**: one verdict per `CellBlocks` cell (`PassageFinder`, cached, salt `PASS`). `PassageScan` reads the finished land
on a coarse grid and lists the lines that go from level ground over a mountain to level ground of about the same height; the
shortest way under the most rock scores best, so thin places win. **The host is a mountain** (`PassageHost`): from over the
way the crest is followed outward to both sides at the arch's top, and it must run on at least `HostRun` blocks past the
opening on one side, on both where a rock tower carries the way; mountain on both hands scores better (`HostWorth`), and
only `LoneShare` of the cells take a lone block too. Besides, `HeartShare` of the cells look for a long way through the
middle. Up to `Tries` of them are screened on the grid and then judged on the exact land: the size is rolled and shrunk
until the land carries the roof from wall to wall, both mouths open on a dry forecourt at floor level, the whole way from
foot to foot goes by single steps, and the footprint holds no water, cut, trail, funk, sea, desert, wetland or Charred land
and keeps off every form that folds rock into columns. The verdict reads nothing that reads a passage; what is placed later
keeps off through `MountainPassages.Meets` (structures, boulders, outcrops, leaning rocks, ent sites), `CoverTop` (dens,
outposts, and through `GroundPoints.Covers` the chambers, worms and rail tunnels) and `ClearsTree`. **Shape**
(`MountainPassage.At`): a bowed axis, a superellipse arch, walls and roof broken into upright columns of `ColumnBlocks`,
rubble banked at the walls, mouths flared. **Cut** (`PassageColumns`, the end of `Compute`, only with `waterfalls`): a
cutting in front of a mouth lowers the heights; the way under the rock keeps its height and is opened in the column's band,
at least `MinRoof` rows under the top. Way and walls are sealed from the carvers and the band reaches `SealDepth` rows under
the floor. **Dressing** (`PassageDressing`, beside the trail paving): turf as far in as `TurfFull`, gone by `TurfEnd` into
earth, gravel and mossy stone, grass and ferns, glow mushrooms deep in; stone and cobble columns on the walls; permafrost
and frost stone in frozen land. Counted over a 12,288-block square: 22 on seed 1337 (one through a lone block) and 31 on
seed 4242 (four), 11 to 26 blocks high, 16 to 43 wide and 14 to 54 long. `MountainPassagesTests`;
`visual-examples/mountain-passages.json` (`VOXEL_TIME=147`).

**Karst islets** (`WorldGen/Karst/`, tuning `KarstConfig`, Dynamic only), after Ha Long Bay: clusters of sheer rock islets
with green tops standing apart from the shore. **Where** (`KarstIslets`, verdicts cached per cell, reset by
`WorldSeed.Apply`): sea clusters roll one candidate per 144-block cell (chance 0.85, salt `KARS`) whose center lies in
the ocean biome over land `MinSeaDepth..MaxSeaDepth` (3-40) under the sea with a grass coast behind it
(`CoastShores.LandBiomeAt`); a cluster scatters 6-15 islets over a 28-90-block disc (up to `PlacementTries` candidates
each), radius 2-17 skewed small, and keeps an islet only where its center and eight rim points past its farthest lobe
(plus `WaterMargin`) lie in that depth band, clear of the cluster's other islets by `IsletGap` and of every mega arch and
funky spire (whose verdicts measure the probe columns, which never fold the islets in). Lakes (never a grand lake, which has islands of its own), small next to the
sea, roll their own 40-block grid (salt `KLAK`) of 1-3 islets of radius 2-6, kept where every sample sees the same lake
surface at a lake weight of at least `LakeMinWeight`. The verdict reads the climate, `LandHeight` and the lake sample,
none of which include the islets. **Shape** (`KarstIslet.TryColumn`): a jittered `LobedOutline`; the cap stands
`MinRise..MaxRise` (5-18) over the water at the rim (a narrow islet rolls toward the tall end, a lake islet keeps 60%),
domed up to `DomeShare` of the radius, tilted up to `MaxTilt`, roughened a block per column, and a wide islet is stepped
in half the cases by an inner tier; the rim within `NotchDepth` (1-2.6) is undercut at the waterline,
`NotchHeight` (1-2) cells over the water. **Columns** (`KarstIsletColumns.Apply`, in the full `Compute` pass after the anomalies, never in the probe columns): every
column an islet holds whose water stands at the islet's level over its bed, and that no other form has banded, gets a
sealed funky band from its floor to the cap with the notch cells open (the fill floods the lower one), soil
`CapSoil`, and the islet's land biome, so the fill wears grass straight on the rock, the cliff strata band the walls, and
the ground cover and map treat the top as land; `TerrainGenerator.FloraBiomeAt` returns the land biome on a sea islet,
so trees and plants grow there.
`visual-examples/rock-islands.json` (`islets_*`, `islet_lake`).

**Sea cliffs** (`WorldGen/Coast/`, tuning `SeaCliffConfig`, Dynamic only). Rare stretches of coast where the beach gives
way to tall pale cliffs rising sheer out of deep water, with grottos, arches and passages cut into them (the Capri / blue
grotto look). **Where**: `SeaCliffs.Region` is a low-frequency mask noise (seed offset 310) past `RegionThreshold`,
non-zero only on the coast band (folded ocean weight above 0 and under `DeepFadeEnd`), outside the spawn clearing, away
from the volcanic province and off the islands of the deep sea (a continent's coast only); exactly 0 in a Legacy world. **Shape**: `SeaCliffs.Shape`, called in
`TerrainGenerator.LandHeightCore` before the archipelago shelf, lerps by the region strength: a land column (ocean weight
under `OceanShoreWeight`) rises to a plateau `SeaLevel + TopAbove` (311, `MinTop`..`MaxTop`), full within
`PlateauFullWeight` of the coast, and an ocean column drops to `SeaLevel - FootDepth` (312) until the deep sea fades it
out, so the face stands exactly on the ocean biome's line: land is always dry over the sea and the sea always under it
(no beach, no dry pit). **Sites** (`SeaCliffSites`, a `TerrainSites` cell grid of `SiteCellBlocks`, salt 0x5C1F, cached
verdicts): a jittered point projected onto the coast line (bisection of the ocean weight before the headland fold, so the
factory never reads `LandHeight` or its own fold), kept where the region holds and the plateau is tall enough, rolls
one of four kinds (`SeaCliffSiteKind`) with its size: an **Arch** (a headland finger folded into the ocean weight by
`FoldHeadlands`, like an island, with a half-ellipse opening across it near its tip that a boat passes under), a
**SeaCave** (a low wide mouth at the waterline, a passage bending once, a domed chamber; half of them with a skylight
shaft, which lowers those columns' heights to the sea so skylight falls in), a **CarveIn** (an open-fronted bite with
a deep roof sloping down to the back, the floor rising to shallow water over shelves and boulders, a dry ledge along
one wall) and a **Through** (a straight passage to a pool under a rock arch opening onto a sheltered clearing, whose
columns `CutHeight` lowers to a bowl one block over the sea, so grass and trees grow in it). **Blocks**
(`SeaCliffCarver`, its own `Stage.SeaCliffs` after the jungle shafts, `StampGateTests` row): the cliff's rock is the
pale sandstone in `RockBandBlocks` bands with one gray stone band in `RockStoneBandEvery` on a warm or temperate coast
(the cliff strata dress those), plain stone on a cold one (`ColdBiomeMinCold`); the face leans out over its foot
(`MaxLean` by a noise, 313, much less on a headland so the finger keeps its body) with a notch at the waterline and
vertical grooves (315), rubble lies at the foot (314), and the sites' shapes (`SeaCliffSiteShapes`) hollow their cells.
A hollowed cell at or under the sea is a still water source and air above, so a grotto's water rests at the sea's level
and never flows at load: a carved cave that meets it at or under that level is sealed with rock. Deeper than
`GlowFromMouth` in a grotto, patches of glow moss (316) on the floor under the water light it turquoise from below (the
blue grotto), worldgen only: no renderer change. `SeaCliffColumns` (null on a chunk column the coast never reaches, so
the rest pay one null test) holds each column's strength, distance behind the face and cold flag; `CarvesAt` is the
stamp's exact point twin. **Coherence**: heights are the real surface (cliff tops, a skylight shaft, the clearing
bowl), so the skylight seeds, the far LOD and every heightmap reader agree, and the hollows lie under the surface like
funky alcoves (`ColumnData.LowestSurfaceY` reaches down to `SeaCliffColumns.LowestHollow`); `TreeFooting` rejects a
trunk over a hollow; the cave dressing hangs no web and sets no pot within `DressingClearance` of a sea hollow;
ruins and battle towers refuse a footprint a site reaches (`SeaCliffSites.Meets`). Multiplayer needs nothing: the
server generates the cells. **Cost**: on cliff chunk stacks the stage takes about 0.4-0.6 ms a chunk (6-10 % of the
fill, tiering off, 2026-12-12); elsewhere one region noise per coast column. `visual-examples/sea-cliffs.json`
(`VOXEL_TIME=200`) films each kind from a boat, inside and from above. Tests: `SeaCliffTests`.

**Cliff strata** (`CliffStrata`, Dynamic only, run at the end of `TerrainStrata.Stamp`, so after the carvers, ores and cave palettes). Non-arid land (not Ocean or Charred) bands its exposed rock: a bare column (soil 0: a crest above the rock line, a ravine or canyon wall) down to `StrataMaxDepth`, and a soiled column only where a cardinal neighbor's ground is at least `CliffStrataMinDrop` lower, from that ground up (a cliff face). Flat soiled ground is untouched. The band is a table lookup on `y + warp(x, z) + tilt`: one `StrataNoise` read per column scaled by `CliffStrataWarpScale`, times `CliffStrataWarpBlocks`, plus `CliffStrataTiltX/Z` per block, in `CliffStrataBandBlocks` bands; temperate land cycles stone, dirt, stone, stone, ochre clay, stone, a frozen or taiga column stone, frost stone, permafrost. Only exact plain stone (Plain cave cells) is replaced, so ores, air, fluids, soil, cave palettes and every feature keep their cells and ore counts are unchanged; the far LOD reads the real blocks, so it shows the same bands. `visual-examples/cliff-strata.json`.

**Tablelands** (`TerrainShelves.TablelandMask` / `WithTablelands`, Dynamic only). A rare,
low-frequency lowland region (`TablelandNoise`, seed offset 230, 1/1100) where the land climbs inward
in broad flat treads joined by short `smoothstep` risers: badlands in the desert. The mask is a
smoothstep of the region noise times a coast fade (0 at `OceanShoreWeight`, so no column that can sit
under the sea is touched), the Dynamic spawn clearing, `1 - highland` (the highland shelves above own
stepped highland relief) and `1 - CordilleraSupport`; the rise climbs linearly with the noise toward the
region's heart. The stage terraces `height + rise` with the shared stair `MathUtils.Terrace` (the one
step rule, also used by the shelves, the canyon walls and the terraced seamounts) on absolute
`TablelandStepHeight` levels, never below the incoming height, lerped in by the mask, and returns its
input float itself where the mask is 0. It runs on the forest profile after `FlattenValley` (massifs,
peaks, knolls and the river valley stand on it; a river on a raised tread dries into a wash) and on the
dune profile after the erg, faded out across a sand sea, before the mesa. A riser column at a mask of at
least `TablelandRockMask` is bare rock (`LandHeightCore`'s `bareRock`, shared with the mesa walls), so a
ledge reads as a rock band and an arid one wears the strata bands; `BiomeStone` leaves every bare
Dynamic arid column (`TerrainStrata.OwnsColumn`) to the strata, so desert walls show the bands rather
than the desert echo's sandstone. About 11 % of land carries some mask and 2.8 % a full one, in every
land biome; outside it the land is bit-identical except for lone peaks, knolls and massifs whose rim
samples land in it (re-judged on the terraced land).
`visual-examples/terrain-tablelands.json` frames a forest tableland and desert badlands.

**Extreme ranges** (`WorldGen/Ranges/ExtremeRanges.cs`, tuning `ExtremeRangeConfig`, Dynamic only). Rare, elongated
chains of sheer, jagged summits that rise out of the land within a few dozen blocks, like a sawtooth skyline over a
plain. **Where**: `Profile` (0..1, the share of the climb to the summit) is a low-frequency region noise past
`RegionStart..RegionEnd` (seed offset 271) times the relief spawn clearing (`TerrainRelief.SpawnClear`) and a coast fade
on the pre-island ocean weight (0 at `OceanShoreWeight`, so no island or shore grows one); inside it the zero line of a
spine noise (272) read through a two-octave domain warp (273) is the crest line, so a range is a winding ridge, not a
blob. **Shape**: the cross section is a steep wall (`SpineStart` plus `WallWidth` of ridge value, a few dozen blocks)
up to a shoulder at `ShoulderShare`, then a dome toward the crest line; two ridged crest fields read on the warped point
(the broad `CrestNoise` 274 and the finer `CragNoise` 275) cut it into horns, saddles (`SaddleFloor`) and valleys.
`Apply` climbs from the incoming height toward `SummitAt`: `WetSummit` lowered toward `AridSummit` by the arid weight,
minus up to `SummitVariation` of a summit noise (276), so humid and cold ranges stand near the ceiling with snow caps
while arid ones stay lower with at most a dusting. The faces are terraced (`MathUtils.Terrace`, `StepHeight` with a
riser from `StepRiserStart`, the levels jittered by the crest field) and the steps fade in from the foot. `Apply` never
lowers land, never passes the summit (every summit stays under `DynamicReliefCeilingHeight`) and returns its input float
where the profile is 0, so land off a range keeps its bits. It runs on the forest profile right after the Dynamic soft
ceiling (which would round the horns) and on the dune profile after the mesa, so a desert range stands too; massifs,
peaks, volcanoes and knolls see it through `ReliefLandHeight` and are refused or ride on it by their own rules, lakes
read it through `LandHeight`, and rivers dry into washes on it. **Materials**: a column at `BareProfile` or more is
bare rock (`LandHeightCore`'s `bareRock`): no soil, no trees, the arid strata band an arid range red, ochre and
sandstone and the cliff strata band the others, and the snow rules cap it by altitude. The foot band
(`ScreeProfileStart..End`) sheds gravel scree below the rock line on gentle ground (`TerrainGenerator.IsScreeCandidate`,
`ExtremeRanges.IsFootBand`). The funky terrain is held off a range's bare body (`FunkShare`, read in `Compute` only where
the funk is above 0), whose faces it would shred into floating lumps. The far LOD shows the real blocks. On the default
seed about 6 % of land within ±9000 carries a bare range body. `visual-examples/extreme-ranges.json`
(`VOXEL_TIME=147`) films a snowy gray range from the plains and from its cliff foot, along its crest and down a flank, and
an arid banded range from its foot and its crest.

**Rock towers** (`WorldGen/Ranges/RockTowers.cs`, `RockTowerSite.cs`, tuning `RockTowerConfig`, Dynamic only). Blocky
rock that rises abruptly out of gentle land, a common sight in every non-desert climate. **Where**: a region noise (offset
541) marks tower fields; inside one, one candidate per `CellBlocks` cell (salt "RTWR", center anywhere in the cell) rolls a
tower with `DolomiteChance`/`KarstChance` times the field's strength. A cell's verdict (`BuildSite`, cached in a
`GenerationalCache` and read through a per-thread 4x4 window stamped with the cache epoch) refuses the spawn clearing
(`DynamicReliefSpawnClearEnd` plus the reach), a highland past `MaxHighland` (karst: `KarstMaxHighland`), a cordillera past
`MaxCordillera`, an extreme range, and any ocean, desert, wetland or Charred weight at the center or its 8 rim points; it
reads climate and noise only, never a height, so nothing recurses through it. The center's climate picks the kind: a
jungle weight from `KarstMinJungle`, or warm and wet air, makes a **karst** cluster (2-4 round, domed limestone towers
standing apart, a green ledge partway up, `KarstMinHeight..Max` tall), anything else a **Dolomite** massif (1-3 squarish
superellipse lobes overlapping, each a base tier, an upper tier and by chance a narrow summit tower, a crenellated crown
from the quantized crown noise 543, and a scree apron). **Shape**: every tier adds its height across a wall
`WallBlocks` thick, so a tier is a near-vertical wall of many blocks; the outline wobbles with a 2-octave noise (542).
`Apply` runs on the forest profile after the tablelands and before `DynamicSoftCeiling`, adds the tallest lobe's rise and
is the exact identity (same float) off every tower. **Surface**: a column is bare rock (`LandHeightCore`'s `bareRock`)
where its radial slope passes `GreenMaxSlope`, on a Dolomite crown, or on the inner apron (`ApronScreeShare`), whose
gravel-noise (544) patches are scree (`IsApronScree`, read by `TerrainGenerator.IsScreeCandidate`); ledges and karst tops
keep grass and grow trees. The cliff strata band a tower's faces all the way to its foot with pale `limestone`
(Dolomite: gray stone beds; karst: overgrown-stone beds) instead of the biome's bands (`CliffStrata`, `RockTowers.KindAt`).
No funky terrain on a tower (`FunkShare`), and within `MeadowBlocks` of an outline only `MeadowTreeKeep` of the tree
candidates stand (`ClearsTree`, the tree gate), so a tower rises from open ground. On the default seed: 186 towers within
±7680 (145 Dolomite, 41 karst), and 2.2 % of land within ±5000 under one. Cost: one region noise read per column outside a field;
about 1.4 us per column inside a dense field (a quarter of `LandHeight` there).
`visual-examples/rock-towers.json` (`VOXEL_TIME=147`) films a snowy taiga massif, a green-meadow Dolomite group from the
ground and the air, a jungle karst cluster and a forest karst pair.

**Wild massifs** (`WorldGen/Ranges/WildMassifs.cs`, `WildMassifSite.cs`, tuning `WildMassifConfig`, Dynamic only). Rare
landmark mountains between a gradual rise and a sheer wall: one to three horn peaks with concave flanks, a notched saddle
that may hold a tarn, and terraced foothills, in **any** land biome (desert, savanna, jungle, forest, steppe, taiga,
frozen). **Where**: one candidate per `CellBlocks` (640) cell (salt "WMAS", `Chance`); the cached verdict (`BuildSite`,
read through a per-thread 3x3 window like the rock towers) refuses the spawn clearing, a neighbor candidate within two
reaches (`TerrainSites.YieldsToNeighbor`, so massifs never overlap), any ocean, wetland, Charred or extreme-range weight at
the center and two rings of rim points, and a rock tower within `TowerGap` (`RockTowers.IsNear`). It measures its base
(the mean land at the center and an inner ring) with `TerrainGenerator.WildFreeLandHeight`, the relief land without this
term and without the lifted land, so the verdict never reads what it feeds; the horns are shrunk to keep every tip
`CeilingMargin` under the Dynamic ceiling, and a massif squashed below `MinClampedHeight` (a high plateau) is refused.
**Shape**: each horn rises `H (1 - r)^p` over the base (`p` 2.1-2.6: a sharp, steep tip sweeping out to a shallow foot),
`r` its distance over a radius of 0.62-0.8 times its height, lobed by a `LobedOutline` (`Lobing`, the aretes and gullies)
and domain-warped (`WarpBlocks`, offset 621); the second horn stands a spacing (0.72-0.95 of the mean radius) along a
hashed heading, the third off the far side, and the highest horn wins, so they meet in a notched saddle. A ridged noise
(offset 622, `RoughBlocks`) crags the faces, faded in from the foot; below `TerraceTopShare` of the main height the
rise is cut into `TerraceStep` stairs (`MathUtils.Terrace`), eased out over the top third. **Height**: `Sample` gives a
`WildColumn` (absolute target, fade, bare); `LandHeightCore` lifts the forest profile toward it after the river valley
(so a river's lowland reads the lifted land and dries into a wash, and no valley presses into a tarn's lip) and the dune
profile after its range, so the desert blend lerps between two lifted profiles; it never lowers land except into a tarn's
bowl, fades out from `FadeStart` to the outline, and returns its input float itself off every massif. **Tarn**: on most
multi-horn massifs (`TarnChance`) a tarn sits at the lowest point of the crest between the first two horns, where the
water and its lip lie inside the massif's full body on water-holding, non-desert land with no river channel near, shrunk until its lip keeps `TarnTipClearance` of each horn's radius clear
of the tip; its
surface is the spill height (the lowest massif ground just past its lip, 16 samples) less `TarnSink`, the bowl is dug
`TarnDepth` under it, and a moraine lip `RimHeight` over the water all round (`RimWidth` wide) falls away as a dam at
`DamSlope`, so the water is walled in on every side. `TerrainGenerator.Compute` floods the water columns to that surface
(`WildMassifs.TarnAt`, after the oasis and hot spring, the oasis pattern) and keeps ravines and canyons out of the
tarn's guard. **Surface**: a column whose horn slope passes `BareSlope`, or a terrace riser, is bare rock
(`LandHeightCore`'s `bareRock`), which the cliff strata band; gentler columns keep the biome's ground (grass, sand,
permafrost), above the rock line grass biomes go bare as everywhere, and the snow rules cap the massif by altitude and
cold; the steepest faces past `SnowShedSlope` shed their snow where the crag noise passes `SnowShedThreshold`
(`ShedsSnow`, read by `SnowGenerator.StampGround`), so rock shows through. No trees on bare columns (`ClearsTree`), no
funky terrain on a massif (`FunkShare`). **Exclusion**: lifted land, massifs, lone peaks, knolls, volcanoes, ponds, great
lakes, winding lakes, mega arches and funky spires refuse a site within their reach of a massif (`WildMassifs.IsNear`,
which reads only the verdicts). On the default seed about 39 massifs within ±10000 (5 with a tarn), in every land biome
but the wetlands and Charred. `WildMassifsTests`; `visual-examples/wild-massifs.json` (`VOXEL_TIME=147`) films a snowy
frozen twin and its frozen tarn, a taiga twin, a forest twin and its tarn, a desert and a savanna massif, with
before/after pairs taken from the parent commit's build at the same spots.

**Craggy ranges** (`WorldGen/Ranges/CraggyRanges.cs`, `CraggyRangeSite.cs`, `CraggyColumn.cs`, `CraggyHollows.cs`,
`CraggyRangeVerdict.cs`, tuning `CraggyRangeConfig`, switch `CraggyRange`, Dynamic only). The common mountains of ordinary
land: long, bent, uneven bodies with ribbed walls, a wooded shoulder, slanting ledge paths and hollows under the ledges.
**Where**: one hashed candidate per 640-block cell (salt `CRAG`), which tries up to `SpotTries` spots and headings;
`CraggyRangeVerdict` keeps the first whose body stays off the spawn clearing, the sea, desert, wetland and Charred land,
extreme ranges, wild massifs, rock towers (`TowerGap`) and the lines a winding lake may take (`WindingLakes.MayLieNear`,
climate only). It reads no height with its own term in it (`TerrainGenerator.WildFreeLandHeight`), so it never recurses.
**Shape**: the rise over the base land follows the share of the way from foot to crest line (apron, wall, shoulder, crest
wall), with the crest line bent, the summits and saddles uneven, the outline warped, the walls shifted and in part melted
by a form noise, and ribs and gullies down the faces. Rivers, coasts and the refused climates shrink the climb through one
gate, so a river keeps its channel. Where two ranges overlap the higher owns the column. **Ledge paths**: 4-6 per range,
each climbing `Min..MaxLedgeGrade` (under one block per block, so a path is walked by single steps) along the crest with a
wander, 3.5-7 blocks wide, ended by a noise along the face and meeting where two cross. **Hollows**: the height term
already holds a hollow's lip and floor; `CraggyHollows` (a band pass in `Compute`) only removes the rock between them under
a roof of at least `HollowMinRoof`, and leaves out any column that does not reach the roof, so heights agree in the map,
the far LOD and every probe, and nothing floats. **Surface**: past `BareSlope` the flank is bare gray rock with
the biome's bands far apart (`CliffStrata`, the arid ones too) and little rock salt (`RockSaltThreshold`), gentler ground keeps `GreenSoil` up to `GreenTopHeight`, and trees grow `TreeLineLift` higher there;
no ravine, canyon, cave entrance or funky terrain opens on a range. **Exclusion**: other landforms, ponds and lakes ask
`RangeSites.IsNear` (wild massifs, craggy and trailed ranges together) or `RangeSites.IsRangeNear` (without the massifs). On
the default seed about 70 ranges within ±10000 (about 90 where no great range takes a place). `CraggyRangesTests`;
`visual-examples/craggy-mountains.json` (`VOXEL_TIME=147`).

**Cliff prows** (`WorldGen/Prows/`, tuning `CliffProwConfig`, switch `CliffProw`, noise offsets 831-833, salt `PROW`, Dynamic
only): large rock extensions growing out of a mountain's or a cliff's wall. The turf top runs on nearly level 42-76 blocks past
the edge and narrows to a blunt tip, the underside sweeps back down to the cliff foot in one curve, and the hollow under it is
open to walk. The anomalies' giant overhangs are the small cousin.
- **Where** (`CliffProwSites`, `CliffProwScan`): one candidate per `CellBlocks` (320) cell. The scan reads `LandHeight` on a
  `GridStep` grid (the land without any prow, so a verdict never reads its own rock), ranks the wall edges by drop, the open land round a prow there (`OpenScore`), level land
  behind and water in front (`WaterScore`), moves the best `EdgeTries` onto the break of the slope and shrinks the reach by
  `ShrinkStep` until one `Fits`: land behind within `MaxLandUnderRoot`/`MaxLandOverRoot` of the top, `MinProudBeside` over the land at
  its sides, an open drop far ahead (`MinProudFarOff`), **out in the open** (`StandsInTheOpen`: from half its reach to the tip, all land
  within `OpenBlocks`, 60, on both sides and in a fan past the tip lies `MinOpenDrop`, 22, or more under the top, so it shows against sky,
  water or a valley instead of reading as a ledge in a bay), `MinGapUnderTip` of air under the outer part, no ravine, lake
  or river through the root, no path raised (below). It gives way to every older landmark (`IsClear`: spires, arches, monoliths,
  anomalies, desert rocks, mountain passages, sea cliffs, karst, falls, springs, funky terrain; none asks back); ruins, towers, bamboo and mire pits keep out of its box
  (`CliffProwSites.Meets`), and `GroundPoints.FormsMayReach` knows it.
- **Shape** (`CliffProw`): `At(along, across)` in the prow's own frame. Behind the edge the top is held to the ground plus a steep
  curve, so it leaves the land with no notch or step; the thickness runs from the tip's 6-9 blocks to the foot's by `Sweep`, thinner toward
  the sides, both faces fluted by noise that fades where the rock is thin. The root is at most `MaxRootHalfWidth` wide to a side and the
  belly hangs lower past `LitDepth` from the open side (`KeelRate`), because skylight only reaches 15 blocks in: the hollow is dim, black
  only in its deepest corner.
- **Columns** (`CliffProwColumns.Apply`, in `Compute` right after `CraggyHollows`, only with `waterfalls`): the cells are OR-ed into the
  funky bands over the column's own ground and sealed (no cave opens in the rock). A column off the footprint is bit for bit the same. Water under a prow stays, with
  `WaterHeadroom` over it; a ledge path or trail passes under or through the rock with `PathHeadroom`, and a site that would raise one by more
  than `MaxPathLift` is turned down (`KeepsPaths`). About a third of the trees stay on the top and none near the tip (`ClearsTree`).
- **Dress**: a prow wears the land it grows from, never what lies under it. `CliffProwShape.Land` is the biome most of the land behind
  the root is (a shore counts as its land), and every column of the prow takes it in `ColumnData.Biomes`, so the cover
  (`BandCover.Turf`: grass, permafrost, charred stone, jungle mud), the rock (`BiomeStone`, down to the belly: frost stone in frozen land
  and taiga, charred stone with none of the sea cliffs' pale bands in charred land), the plants and the snow follow from it; the ground or sea bed below keeps its own (`FunkyColumns.Ground`, read by
  `ColumnData.GroundBiome`). In steppe and savanna the prow shows the rock layers (`BandCover.LayeredTurf`, `TerrainStrata`) only where the
  wall beside its root is bare (`GrowsFromBareWall`). The snow pass also covers a prow's top on a chunk's last row, which it skips on
  other land: a level top would show it as a bare stripe.
- **Frequency** (a 12,288-block square round the origin, 151 km2): seed 1337, 69 prows (22 on a range); seed 4242, 69 (27 on a range).
  The least drop from the top to anything within 60 blocks of the outer half: median about 35 and 38, worst 13 and 19 (between the samples).
- Good sites on seed 1337: (4447, 556) off a forest cliff over a swamp, (-4135, 1517) off a snowy range, (-2148, 1878) over a frozen sea.
  `visual-examples/cliff-prows.json` (`VOXEL_TIME=147`) films them. Cost: `PERF.md`. Tests: `CliffProwTests`.

**Trailed ranges: great ranges and mountain trails** (`WorldGen/Ranges/Trail*.cs`, `RangeTrail.cs`, `RangeColumns.cs`, tuning
`TrailRangeConfig`, switch `TrailRange`, Dynamic only). Two more classes of range with the craggy body (`CraggyRanges.FlankOf`,
`Dress`, `CraggyHollows`) under skylines of their own (an even ridge, one horn, twin summits, a stepped climb;
`TrailRangeVerdict.Skyline`), each a `TrailRangeTier` on a lattice of its own (`TrailRangeLattice`: a cache of bodies, one of
settled sites, a per-thread window). **Great** ranges rise 190 to 236 blocks, about twice a craggy one, through the block clouds
up to their own ceiling (`CeilingHeight` 286, just under the sky's cloud sea at 290, so a summit is still overworld for the map,
the climate and the spawns); **mid** ranges are craggy-sized. About one range in five is great.
- **Who stands where.** A great range tries `FreeSpotTries` spots clear of every craggy range, and only then takes the place of
  the craggy ranges it would run into (`TrailRanges.TakesPlaceOf`; the cell stays empty). All others are bit for bit what they
  would be without it. A mid range keeps off both. `CraggyRanges.IsSpotNear` asks over the craggy spots before that choice, so the
  verdicts never ask in a circle. Feet may meet: whichever lifts the column higher owns it, a trail keeps its floor (`RangeSites.Sample`).
- **The trail.** Every site has one, or it is dropped. `TrailWalk` walks the smooth face (`CraggyRanges.SmoothRise`) from the foot
  round its contour at `MinGrade..MaxGrade` to `GoalShare` of the summit's rise, doubling back in a switchback where a leg ends and
  trying other turns where that leads nowhere; `TrailTracer` lays the line, moves it into the face or out of it by stretch
  (`TrailStretches`: carved, plain, extruding), rounds the switchbacks, clamps the grade under one block per block and refuses
  kinks and legs that come too close. So a trail is walkable by construction: 3 to 5 wide, single steps, no gap.
- **The rock round it** (`TrailShape`): a carved stretch has at least `Headroom` rows under a roof of at least `MinRoof` that grows
  out of the flank and leans over the drop side; an extruding one stands on a shoulder that falls away gently; the drop side now
  and then keeps a low broken rim. The room under a roof is opened by the same band pass as the hollows (`CraggyHollows`), and no
  hollow opens within `HollowGap` of a trail. `TrailPaving` lays the floor in frayed patches: cobble, mossy cobble, gravel, stone
  and a little grass; frost stone and gravel in the cold; a little red cobble and ochre clay between the gravel and cobble in dry land; nothing green over
  `BareTrailHeight`. Trees, boulders, ruins, plants and snow keep off it (`FeatureExclusion`, `TrailRanges.HasTrailIn`), and so
  does the cave dressing's loam.
- **High up.** Over `GreenRise` the gentle ground is bare as well, in every biome. The altitude's snow begins `SnowLift` higher on
  a great range (`WarmSnowLift` over a warm or dry climate), so a band of bare rock lies under the white, and steep faces shed it.
  The block clouds thin out and part round the rock (`TrailRanges.CloudGap`). No tree or structure stands over the clouds
  (`SurfaceClearance`).

- **High meadows.** About one great range in four carries grass (`TrailRangeVerdict.MeadowSide`: `MeadowChance`, and `MeadowKnots`
  of its crest's points in forest, steppe, savanna or jungle with no desert, burnt or frozen land on the rest). The range
  keeps its shape and its trail to the block; only what was bare changes its dress (`TrailRanges.Meadow`). One flank, the
  meadow side, wears turf wherever it is no steeper than `MeadowMaxSlope`, the other on its shoulders and ledges only, and the
  walls keep their own rock; the dress is the alpine regions' (`AlpineTurf`, see "Alpine regions"), the snow begins
  `MeadowSnowLift` higher and the grass takes the lush meadow tint. Switch `AlpineMeadow`.

`TrailRangesTests`; `visual-examples/great-ranges.json` (`VOXEL_TIME=147`).

**Alpine regions** (`WorldGen/Alps/`, tuning `AlpineConfig`, switch `Alpine`, Dynamic only). Whole mountain countries after the Swiss
Alpstein: three broad parallel ridges `RidgeSpacing` (505) apart, wide valleys between them and one to three horns over the rest. A
region is 1400 to 1800 blocks along its ridges and 1600 to 1740 across, at most one a `CellBlocks` (5000) cell; about a fifth of the
cells hold one on the default seed, so roughly one every 11 km, the nearest at (-2213, 2401) and (-2807, -2169).
- **Where** (`AlpineVerdict`, `AlpineRegions.HeldAt`). In forest, steppe, savanna, jungle and taiga; toward the sea, a desert, a
  marsh, scorched or frozen land and the extreme ranges the rim draws in, `MinHeldShare` of the region must be left, and a
  horn needs its whole foot. Of a few such spots the one whose ridges stand most nearly whole wins. The spot
  must keep off the lakes, massifs, towers and ranges that `IsNear` can answer for without a height, so the verdict never asks in
  a circle: it reads `WildFreeLandHeight` and no other landform's settled site. Everything else keeps off a region through
  `RangeSites.IsNear`. Rivers run dry at its rim (`RiverKept`; the wild massifs' tarns,
  which the verdict reads, ask `UndriedRiverWeight` instead), and river levels are measured without it (`ValleyFreeLandHeight`).
- **Shape** (`AlpineShape`). Mountains with a body, wider than they are tall and still thick at half height. Every flank follows an
  `AlpineProfile` in shares of the mountain's own rise, so a lower one is narrower and never steeper: foothills first, then the
  long grass slope, then rock, steepest at the top. A ridge is grass to its crest on one side, the same side all over the region,
  and ends in cliff bands on the other; a horn's foot lies about 1.1 to 1.25 times its rise from its axis, more along its ridge
  (`HornStretch`), and a shoulder leans on it. Spurs and combes swell every flank (`SpurShare`) and bodies melt into each other
  (`Join`). A ridge sinks toward land that carries no region (`AlpineRidge.Kept`), so it always has room for its whole width and
  is never cut into a wall. Tips stand under the trailed ranges' ceiling (`CeilingHeight` 286). The valley floors roll gently
  on their own (`ValleyRoll`), over `RiverLowEnd`. At the rim all of it eases into the land over `RimFade`, bit for bit the land
  outside.
- **Rock** (`AlpineFlank`). It stands in sheer bands about `BandSpacing` high with ledges between them, cut by ribs and gullies, and
  every band gives out somewhere along the face, so no side is one wall from summit to valley. The lower ledges are green, and
  rubble fans out of the gullies onto the slope below.
- **Dress** (`AlpineTurf`, laid out along the contour and down from the crest, so it follows the slope): tongues of turf between
  ribs of rock that close up toward the crest, slanting rows of tilted slabs (fins), pale streaks and stones. `CraggySurface.Turf`,
  `Pale`, `Loose` and `Bare` in `ColumnData.Alpine`; the turf is the block `alpine_turf`, green on its sides too, which neither
  spreads nor withers. `AlpineSkin` (from `CliffStrata`) seals the faces: no cave, ore or foreign stone shows, ribs are limestone
  and gullies stone, and turf hangs down a step. `AlpineFlora` adds tufts and patches of buttercup, cornflower and poppy; woods
  with clearings stand on the lower slopes up to `TreeTopRise`, hardly a tree on the valley floors, no vine on the walls.
- **Snow** lies only in gullies and on ledges of the rock (`HoldsSnow`), also in the taiga, where the region stays green.
- **The way up.** Every region has an open trail (`AlpineTrailFace` for the walk, `AlpineTrailCut` for the ground) from a valley to
  a crest, traced and paved like the ranges' (`TrailTracer`, `TrailPaving`). Mountain goats spawn there by their height rule.

`AlpineRegionsTests`; `visual-examples/alpine-ranges.json` (`VOXEL_TIME=100`). Cost: `PERF.md`.

Dynamic deserts add a low-frequency erg field only where desert weight is positive. In its
support, wind-aligned dunes have a long gentle stoss rise and a shorter steep slip face;
outside support the earlier dune calculation is unchanged. A hard sand-sea core is an entire
chunk column whose center has strong erg weight and whose 256 stored, dithered biomes are all
Desert. Its pure classifier verdict is cached per chunk column and reset on a quiescent seed or
profile change. Outside the hard core, existing deterministic density rolls for trees,
dead shrubs, pebbles, flowers, boulders, wells, pillars, cairns, meteors and surface
ruins retain a share of `1 - ergWeight`; this is exactly the old admission when erg weight
is zero or the profile is Legacy. Oasis water planning and tower rolls keep their original
chance outside hard cores; their complete footprints are still excluded from cores. No site may
put even part of a tree, log, boulder, well, ruin, waystone, tower, oasis disc or other
surface scenery into a core. Core ground is sand through the usual sandstone depth plus
six cells (eleven cells including the top), with caves and ores retaining their existing
ownership; ordinary stone and cave palettes still begin below that cover. Sand is a
falling block, so edits and fluid exposure can move this thicker upper cover. Legacy terrain and
saved-world profile selection are unchanged. Small desert flowers and cactus variants,
richer vegetation, volcanoes and ocean habitats are later stages.

Dynamic desert mesas rise above the dunes as rare, flat rock caps with steep banded sides
and sandy aprons. `TerrainMesas` derives its sites from the world seed and desert climate,
reserves entire sand-sea cores and possible oasis footprints, and shares the final height
with chunk generation. The inner face strips soil so the existing arid rock
strata appear below the top. Ravines and canyons can still cut through the rock. Legacy
saves keep their terrain recipe. In existing Dynamic worlds, saved chunks can meet new
mesa terrain where their neighbors regenerate. A mesa
keeps across a chunk seam: one plateau height on both sides, and a filled cap of bare rock (any
solid, non-falling, pickaxe-mined block, so stone, sandstone and every strata band count)
with nothing solid on it; `visual-examples/dynamic-desert-mesas.json` films them.

**openness** mask (`Openness*`) flattens the hills a little and thins the trees toward none, so the
forest alternates between rolling woodland and open grass instead of one uniform canopy
(`TreeGenerator.TryGetTree` reads `TerrainGenerator.ForestOpenness`, scaled per species by its
`worldgen.openness`, so a taiga keeps more of its spruce, while the desert's cactus takes all of it and spacing 4, so a desert alternates
between cactus groves and empty dunes). On land a hashed lake bowl and a warped river ridge carve below
their own water level and flood only those (every land biome but the desert; both fade out toward a
desert so a pond closes on its own rim) — see the Water invariant below. A river runs in a **valley**
(`WaterBodies.WithRiverValley`): over a band of its ridge field about seven channels wide the forest
profile eases down to a flat floodplain `RiverValleyFloorHeight` over the sea and rises smoothly back to
the land, so its water sits a block or two below open sandy banks between terraced slopes instead of at
the bottom of a walled trench; the valley shallows as the land climbs past `RiverValleyLandStart` (the
channel fades with it, so a river dries into a wash rather than gorging a range) and yields to an
elevated great lake (`GreatLakes.RiverValleyShield`), whose verdict reads valley-free land
(`TerrainGenerator.ValleyFreeLandHeight`). Far from the spawn (past
`GreatLakeSpawnClearRadius`, 1536 blocks) rare **great lakes** (`WorldGen/GreatLakes.cs`, phase D)
spread over lobed bowls a few hundred blocks across: their surface is chosen from their rim like a
pond's, they stand only on lake-holding ground with no ocean, desert, massif or lone peak inside and no
interior rise over the rim, ponds give way to them and a ravine guard keeps ravines out of their banks.
A river reaching one never refuses it (phase E): past an elevated lake's shore the river level steps
down a block at a time over a ramp from the lake's own surface to `SeaLevel`, so the river meets the
lake at its surface, and an outflow channel may leave the lake's low side down the same ramp; a lake
whose rivers cannot step down from it rests at `SeaLevel` instead. A cold great lake freezes like any
lake (one bare ice lid in a frozen tundra, open in a taiga; see "Cold weather"). `visual-examples/terrain-shape.json` shoots them (`great_lake_shore`,
`great_lake_height`, `great_lake_bay`, `great_lake_island`, `great_lake_river`, `great_lake_elevated`,
`great_lake_outflow`, `great_lake_inflow`, `great_lake_lod_vista`). Those poses are from Legacy worlds. A Dynamic
world's land rolls some 50 blocks over a lake's width, so the Legacy rim tolerance (`GreatLakeSiteFlatness`) refused every
candidate looked at there; a water lake has its own (`DynamicGreatLakeSiteFlatness`, `DynamicGreatLakeInteriorRiseMax`;
switch `RollingGreatLakes`), a Charred one keeps the Legacy tolerance, so no lava lakes are added. They stay rare
(none within 15 km of the origin at seed 1337), since few spots hold water and are level enough, and they give way to a grand lake; the
large lakes of a Dynamic world are the grand lakes. A Dynamic great lake wears shore forms (see "Shore forms" under "Big
water").
**Big water** (`WorldGen/Water/`, tuning `BigWaterConfig`, Dynamic only; a Legacy world is unchanged). Rarer,
larger shapes on top of the ordinary rivers and ponds:
- **Big rivers** (`BigRivers`): a low-frequency mask (`TerrainNoise.BigRiverMask`, seed offset 311), scaled toward its dry
  share in dry climate (`BigRiverDryShare`, read through `SampleClimate`), grades each stretch of the ordinary river band
  0..1. At grade 0 every term is the ordinary river's; toward 1 the channel widens to `BigRiverWidthScale` times, the
  valley to `BigRiverValleyScale` times (with a floodplain share that grows so a wide channel keeps a bank), and the bed
  deepens from `RiverBedDepth` to `BigRiverBedDepth`. The river field and its level are unchanged, so a big river stays
  continuous and meets the sea at sea level like any river; about a third of the river band is big.
- **Irregular rivers** (`RiverShape`, noises at seed offsets 571-575): every Dynamic river narrows and widens along its
  course (`RiverWidthMin..Max` of its width, `BigRivers.ChannelWidthAt`), alternates shallow runs with deep pools
  (`RiverDepthMin..Max` of its bed depth, skewed shallow), and bends through a second, finer meander warp
  (`RiverMeanderFrequency`, `RiverMeanderAmplitude`) whose strength a slow mask eases between `RiverMeanderMin` (straight
  reaches) and full (tight bends), applied inside `WaterBodies.RiverRidge` after the old warp so the channel, the valley
  and every river reader move together. Where the channel is at least `BraidStartScale` times the ordinary width, braid
  islands rise out of it where the braid noise passes `BraidThreshold`: `BigRivers.BedDepth` turns negative there (up
  to `BraidCrest` over the level), so the carve lifts the column dry while its level stays the river's. The level
  itself is untouched (`HighRivers`), so seals and falls are unchanged. Legacy: every scale 1, the
  meander the identity, no braid.
- **River mouths** (`RiverMouth`, the `Mouth*` constants): a river that reaches a coast runs on through the beach into
  the sea. The ocean biome begins at `OceanShoreWeight`, while its ground stands dry for some blocks more, so the channel
  is carved in ocean columns too (`WaterBodies.SeaChannel`, called in `TerrainGenerator.Compute`; it only ever lowers
  the ground there and fades out on the sea floor over `MouthSeaStart..MouthSeaEnd`, never dug through an archipelago shelf). Across the coast belt
  `MouthStart..MouthEnd` of the folded ocean weight the river gathers: its rarity mask eases open (`MouthMaskOpening`),
  its carve strengthens (`MouthStrength`), its channel and floodplain widen (`MouthWidthScale`) and its braid islands
  sink, all growing seaward, so a channel wet at the coast line stays wet to the sea and its banks open out. Its climb is
  measured on the land the coast has already lowered, and a raised river is down at the sea level before the coast line
  (see "High water"). Low cliffs fade out at the channel, and sea stacks and offshore features ask
  `WaterBodies.InRiverMouth` and keep out. Lakes are not carried past the coast line: one by the shore keeps its banks. A
  river whose mask closes inland still ends there, and a lava river still ends in its obsidian plug at the sea. Readers
  of the terrain pass the ocean weight to `RiverWeight`; the overloads without it are the inland field. The channel
  is exactly the inland one up to `MouthStart`, the climb and the raised levels change only where the ocean has weight, and
  a Legacy world has no mouths. `visual-examples/river-mouths.json`
  (`VOXEL_SEED=639535579`, `VOXEL_TIME=147`).
- **Grand lakes** (`WorldGen/Water/Grand/`: `GrandLakes`, `GrandLakeVerdict`, `GrandLakeSite`; tuning `GrandLakeConfig`;
  noises 872-876; switch `GrandLakes`): the largest lakes, 900 blocks to (rarely) 2900 long and 280 to 520 wide, 30 to 46 deep, in
  a valley of their own; about one in every 6.5 kilometers square, sea included (13 or 14 in the 24 km square round the origin at seeds 1337, 7 and 99), the nearest at least `SpawnClear` from the origin. A tier
  beside the great lakes, not a bigger one of them: a great lake takes its surface from a measured rim, which no ground
  this wide allows, while a grand lake stands at the sea level and cuts its own basin like a winding lake. One candidate
  per `CellBlocks` cell of two grids, the second half a cell over (`GrandLakeVerdict.TryRoll` counts cells in `CellStep`s, even ones
  the first grid, odd ones the second), is laid `Lays` ways as a bent line (`LakeReach`), each cut to its longest stretch whose
  water and shores hold water by climate and stay in the cell, `CellMargin` off the next; a second-grid lake also keeps `LakeGap`
  off the first grid's, which never ask back. All of them, best first by flank height, length and an open climate, are cut again
  to keep clear of mountain ranges and alpine regions, volcanoes, massifs and lone peaks, and the best one left wins; a cell where none is left
  tries as many again, up to `Rounds` times. `GrandLakes.Shape` runs before `WindingLakes.Carve` in the full land height: the bed drops off over `DropBlocks`;
  the shore stands at `BankRise` over the water, a meadow of rolled width behind it, then a flank steepening with distance
  (which only cuts), and past that a wooded mountainside is raised (`MinWall..MaxWall`, crest `WallCrest` from the water)
  along the stretches a mask opens. The raise yields to coasts, deserts, wetlands, ranges, river valleys and land that is
  high already, and is left out of the valley-free profile that river levels and great lakes read. Rock shows only where
  the side is steeper than `BareSlope`; sand only where the beach noise passes. No river runs inside the outline, ponds and
  great lakes keep off (`NearWater`), and a cold lake freezes like any other. `visual-examples/grand-lakes.json`.
- **Shore forms** (`WorldGen/Water/Shores/`: `ShoreForms`, `ShoreFormLayout`; switch `ShoreForms`): shapes set along a
  lake's shore one slot after another, a quarter of them left calm. Each is a chain of discs (`ShoreNode`), of land or of
  water: a **knob** (a neck swelling into a round head), a **tongue** (often with islets off its tip), a **hook** (a
  spit curling round a bay), a **headland** (24 to 44 blocks of rock and forest dropping straight into deep water), a
  **bay**, a narrow **inlet**, and one to three **islands**. One shore of every grand lake holds a knob and a headland side
  by side with the bay between them. Low forms have shallows along them (`ShoreSample.Apron`), headlands none, and one
  ragged noise (871) moves every outline. A great lake wears them sized to its lobes (`GreatLakeShores`), land only: its
  ground was measured with the lake, so water dug past the rim could open a bank, and a hook or tongue stands in for a bay
  or an inlet. **Their trees** (`LakeHeads`): every knob, headland and island, each islet too, rolls its own amount: bare
  (`BareHeadShare`), a few trees (`FewTreesShare`), a loose grove (`GroveShare`) or a dense wood, as the chance a column roots a
  tree (`ShoreNode.Wood`); necks, tongues and hooks keep `NeckWood`, next to none. On a form `TreeGenerator.TryGetSite` takes that
  chance for the species' density and its thinnings; spacing, footing and slope stay the species' own, and trees may stand one
  block over the water. The species' ground bands hold too, so the heads of a great lake above the tree line stay bare. Where the land is open (steppe, frozen) the species are those of the woodland of the same climate
  (taiga, forest or savanna), and a grove or a wood there wears its undergrowth (`LakeHeads.FloraBiome`, in the column's biome too).
- **Winding lakes** (`WindingLakes`, `WindingLakeSite`, `LakeReach`; noises 576-578, salt `WIND`): long, narrow,
  meandering sea-level lakes in mountain valleys, after the Diablo Lake reference. One candidate per
  `WindingLakeCellBlocks` cell (`WindingLakeChance`) past `WindingLakeSpawnClear`; a main reach
  `WindingLakeMin..MaxHalfLength` either side of its center bending with two sine bends of rolled wavelength and
  amplitude, plus up to `WindingLakeMaxArms` side arms branching off it. The water is `WindingLakeMin..MaxHalfWidth`
  either side of the line, scaled along it by a width noise and per column by the bay noise (bays and headlands); its
  ends round off; the bowl is `WindingLakeMin..MaxDepth` deep on the line, and islets rise where the islet noise passes
  the site's rolled threshold away from the shore. The candidate is laid `WindingLakeLays` ways (an angle and a center
  shifted up to `WindingLakeJitter`); a lay is kept when its line and both widest shores hold open water (no ocean
  weight, desert under `WindingLakeMaxDesert`, no Charred land or province, no snow climate, no volcano cone, massif or
  lone peak in reach), and the kept lay whose flanks stand highest on the relief profile wins, so a lake prefers a
  valley between high ground. The lake cuts its own basin: `WindingLakes.Carve` is the last term of the full land
  height (`LandHeight` and the valley-free profile, not the relief profiles the peak sites read), pressing the bowl
  under the water and a flank past it rising `WindingLakeFlankSlope + WindingLakeFlankCurve * d` per block, which only
  lowers land, never under a bank a block over the sea, and clears the terrain ceiling by `WindingLakeFlankReach`; so
  in mountains the lake lies in a steep gorge and in lowland the cut ends within a few blocks of the shore. The water
  stands at the sea level (`SampleSurfaceWater` reports the lake with weight 1 and a floor the carve leaves alone, and
  scales a river away in it), so it meets the lowland rivers and wetlands at their level; a raised river reaching the
  gorge steps down its flank (`HighRivers` reads the carved land) and its last step is sealed like any other. Where two
  footprints meet each column takes the lake whose water is nearest, so they join into one system. Ponds and great
  lakes keep off a footprint (`WindingLakes.NearFootprint`), and a ravine guard covers two guard bands past the water.
  About one lake per 4-7 km square at the default seed. Filmed in
  `visual-examples/winding-lakes.json` (`VOXEL_TIME=294`).
- **Pond islands** (`LakeIslands`): a pond of size at least `LakeIslandMinSize` holds, at `LakeIslandChance`, a wobbled
  dome a share of its radius across, off center, cresting `LakeIslandMinCrest..MaxCrest` over the surface. It raises the
  pond floor in `SampleSurfaceWater` and the carve (`LakeIslands.CarveTarget`) lifts the column to that crest, so the
  island is dry ground the shore fill and trees treat as land. A desert's or dry edge's pond never fills, so it holds no
  island either.
- **Waterfalls** (`WaterfallSites`, `WaterfallStamp`): one hashed candidate cell per `WaterfallCellBlocks` tries up to
  `WaterfallCandidatesPerCell` points standing in water (a pond, a river or the sea; not desert, Charred, near the lava
  rivers' Charred line or cold) and walks
  the four directions to a cliff at least `WaterfallMinDrop` over the water within `WaterfallMaxReach`, climbing on up a
  steep face. The verdict reads real columns (`WaterfallProbe`: `TerrainGenerator.Compute` without falls), since a column
  can sit dry above an ocean biome's sea level. A site's springs (`WaterfallMinWidth..MaxWidth` lanes) open a block under
  the lowest cliff top around them; a slot `WaterfallSlotDepth` deep and `WaterfallSlotPad` wider than the fall is cut
  from the cliff foot `WaterfallSlotOvershoot` columns into the water, its walls raised to the water level
  (`ShapeColumn`, a hook at the end of `TerrainGenerator.Compute`). The stamp (`Stage.Waterfalls`, after the surface
  scatter) writes each lane's source, a level-1 lip and falling cells down to the water, and seals the cells round each
  spring with stone. It also plugs the basin: every air cell from the slot floor up to the water level in the box and the
  column round it is made stone (the water has filled every wet column by then, so such air is a cave or a cave entrance
  breaking out beside the pool, which would drain it). That is the state the fluid simulation settles into and the cells stand above their columns'
  heights, so they are never woken and cost the simulation nothing. Neighbors resolve by lowest hash; a site whose box
  meets a structure footprint is dropped, and trees never root in a box (`TreeFooting.Holds`). A client receives the cells
  and state with the chunk like any other. Most falls pour off coastal bluffs and river banks; a raised lake fed from a
  cliff is rarer. A cliff fall stays out of every spire cluster's box; the funky spires' own falls off a horn's tip
  (`SpireFalls`, see "Funky spires") share the slot rule (`WaterfallSites.TrySlot`) and the stamp, whose band
  (`WaterfallStamp.WriteBand`) covers both.
`WaterfallTests`; `visual-examples/big-water.json` (`VOXEL_TIME=294`).
**High water** (`WorldGen/Water/HighRivers`, `WaterSeal`, `ElevatedWaterSeal`, tuning `HighWaterConfig`,
Dynamic only with lakes and rivers on; a Legacy world keeps every river at `SeaLevel`). Inland water stands at its own
elevation instead of the sea level, every raised surface is flat and banked, and every step pours down as an open
cascade, all in the state the fluid simulation settles into, so it stays static when the simulation wakes it:
- **River levels** (`HighRivers.LevelAt`): a coarse grid (`RiverGridBlocks`) of nodes, each the lowest valley-free land
  (`TerrainGenerator.ValleyFreeLandHeight`, which reads no river, so no recursion) over a 3x3 sample patch, is
  interpolated bilinearly into a reference height; the level is that height less `RiverLevelMargin`, floored to a
  multiple of `RiverStepBlocks` over the sea, never under `SeaLevel`. Toward a coast the reference eases down to the sea
  level over `RiverCoastStart..RiverCoastEnd` of the ocean weight, so the last steps fall inland of the beach. It is monotone in the land, so a river only steps
  down as its valley falls toward the sea, in steps of whole `RiverStepBlocks`; inside `RiverSpawnClear` and inside a
  great lake's guard (whose own ramp sets the level) the old `SeaLevel` rule stands. `WaterBodies.SampleSurfaceWater`
  reads it for every river column, and `WithRiverValley` lifts the carved floor and banks by the same amount, so the
  valley is cut down to the raised level, not to the sea.
- **Tarns**: a pond whose lowest rim stands at least `TarnMinRim` over the sea may sit on a rim up to `TarnFlatness`
  uneven (the ordinary `LakeSiteFlatness` elsewhere): a mountain lake fills the low side of its bowl. Such a steep pond
  holds no island (`PondCandidate.Steep`) and never lava (a Charred pond keeps the flat rule).
- **Banks** (`WaterSeal.Shape`, in `TerrainGenerator.Compute` after the ravine cut): a dry column beside a raised
  surface is lifted to at least that level (`WaterBodies.PotentialLevel`, the river and pond levels without the biome
  gate). A wet column is never raised: a step is not walled off. The fill (`ChunkTerrainFill.FillWater`) floods raised
  water only over its column's top (`ColumnData.UndergroundTop`), so the caves under it stay dry, and
  `ElevatedWaterSeal.Stamp` (`Stage.WaterSeal`, after the waterfalls) turns every open cell under a raised surface (the
  bed cell, and any cell beside a raised column between its top and its level, across chunk borders through
  `ColumnCache`) into stone, or obsidian at a lava pond: a carved cave or entrance can no longer drain it.
- **Cascades** (`ElevatedWaterSeal`, same stage): where a raised column's 4-neighbor holds lower water (a river's step
  down, or raised water meeting the sea or a lower lake), the lower column's open cells from its own level up to the
  higher one (`CascadeTop`, the highest non-lava neighbor) become the spill: a level-1 lip at the top and falling cells
  under it, across the whole width of the step. That is what the simulation settles a source spilling over the edge
  into (a falling cell standing on water never spreads), so the step is an open fall onto the channel and its banks
  continue, never a weir. Where the snow pass freezes the lower surface (`SnowGenerator.SurfaceFreezes`, a frozen
  tundra's river) the cascade is ice (a frozen fall, which also walls in the liquid under the upper reach's lid, so
  nothing spills when the simulation wakes it); where only the upper surface freezes the spill starts a cell under its
  ice. A taiga river never freezes, so its steps pour as liquid falls. The cells stand above their column's height, so the
  wake never schedules them. Steps are `RiverStepBlocks` high.
The far LOD and the [M] map read the real blocks and heights, so they show the raised water unchanged; the spawn stays
dry (the clearing keeps the sea-level rule). A seed re-lays its rivers, their valleys and the steep ponds; an old save
shows seams at its edited chunks. `HighWaterTests`; `visual-examples/high-water.json`, `visual-examples/river-cascade.json` (`VOXEL_TIME=294`).
A desert column is sand over `SandstoneDepth` sandstone blocks, then stone; a frozen column is a
`permafrost` top and two cells of permafrost soil over stone, under the snow layer the snow pass
lays (a ravine strips it down to bare stone, like a stripped desert column); forest, taiga, steppe and savanna share the grass-over-dirt fill
(sand or gravel only on the rims of real water); a ravined (bare-stone) column keeps those rules.
Existing saves regenerate their unmodified chunks under the current rules, so a biome change shows
as seams at the edge of the edited (saved) chunks of an old world.

**Cold weather** (`WorldGen/Features/SnowGenerator.cs`) runs last of the surface features and reads
`SnowGenerator.ColdWeightAt` — the climate's `TerrainGenerator.ColdWeight` (a biome-generation input)
so the snow line and the pack-ice band fade in as a column cools rather than snapping at a biome border,
**raised by altitude** above `MountainRockHeight` and full at `MountainSnowFullHeight`, so a warm
biome's peak wears a snow cap and the near stamp and the drawn depth read the one
function. It freezes a cold column's surface water into a
walkable ice lid (only the top water cell becomes `ice`; the water under it stays liquid and, under the
semi-transparent ice, visible), lays one **layered snow** cell above the solid ground (and on the sea's
ice deeper in the cold) and dusts the canopy tops of a cold column's trees, so a taiga or frozen
forest reads white from above. **Which water freezes** is one verdict,
`SnowGenerator.SurfaceFreezes(x, z, height, biome, out snowed)`, keyed on the column's stored biome
(the sea is never dithered): the **sea** freezes by its cold over the pack-ice band below and wears
snow only past `SeaIceSnowColdStart` (the solid sheet's start), fading in to `SeaIceSnowFullCold` through a
finer cut of the floe noise (`SnowsOnSeaIce`), so the frozen sea's fringe is bare ice and the snow's
ragged edge lies inside the ice edge; **lakes and rivers** never wear snow: a taiga's never freeze, a
frozen tundra's freeze by the climate's cold, and any other biome's only by the altitude ramp (a mountain
tarn), so a temperate lake never ices over where the colder taiga beside it stays open
(`visual-examples/frozen-water.json`). Freezing is not one line but a **pack-ice band**:
at or below `PackIceColdStart` water stays open, past `FreezeColdThreshold` it is a solid sheet, and
in between a coherent floe noise (`TerrainNoise.PackIceNoise`, seed offset 152, `PackIceFrequency`,
a wavelength of tens of blocks) decides ice or open water per column against a smoothstep of the
cold, so the edge breaks into floes and open leads whose ice share rises with the cold until they
close into the sheet. `SnowGenerator.IsFrozenWater(x, z, cold)` is that band rule, a pure function of
(x, z, seed) that `SurfaceFreezes` feeds the sea's or the lake's cold; hot springs never freeze (tested last, so
`HotSpringGenerator.IsSite` is paid only for water that would otherwise freeze) and a spring's bank wears no snow, and open water gets no
snow. A snow cell's depth is drawn from `SnowGenerator.DepthAt` when its state
byte is 0 and from the state byte when a player stacks it (`SnowShape`); each layer is 1/16 of a
block, so a full stack is solid and partial layers are walked through (`BlockType.IsSolidCell`).
`WorldGen/Features/IceSpikeGenerator.cs` grows occasional ice spikes on the frozen plains: a leaning cone of ice, wide at the foot and tapering to a point, with 0-3 shorter spikes crowded round it, each a `SweptForm` (the shape the scorchlands' obsidian shards use, only thinner and smaller). The cluster is rooted at one column (density roll + lowest-hash spacing) and reaches up to `IceSpikeReachBlocks` from it; a form writes only air above the writing chunk's own ground, so it never replaces terrain.

`ColumnData.Biomes` carries the per-column classification for the chunk mesher (`ColumnCache.GetBiomes`). The far
LOD needs no biome rule: it shows the real blocks (snow, ice, sand, rock, permafrost) at cell resolution.
Vegetation is biome-gated. Trees come from the species files (`assets/data/trees`), each planted
only in its `worldgen.biomes`: `oak` in the forest, `spruce` in the taiga, the leafless `cactus`
(a thick stem whose few arms bend upward, wearing its own `cactus_side`/`cactus_top` tiles)
in the desert (where it wins over the dead tree, since
`TreeGenerator.SpeciesByBiome` takes the first species in name order), the leafless `dead_tree` in
the desert, the frozen tundra and the steppe, and `stone_pine` in the savanna, whose umbrella crown
stands in for an acacia (its reach equals the palm's, so `ReachChunkRadius` did not grow), with the
rare Dynamic `baobab` among the pines as a landmark (`worldgen.landmarkSpacing`, flat ground only; see "Trees" in
`trees.md`), and `EveryTreeGrowsInItsSpeciesBiome` checks every land biome a species names; the forest and the steppe grow flowers in open meadows (`FlowerGenerator`), grass tufts
grow in the forest, steppe and savanna, and dead shrubs grow sparsely on desert sand and on the
frozen plains' permafrost (`FoliageGenerator.TryGetDeadShrub`). A tundra shrub replaces the snow cell
the snow pass already laid over permafrost: the one exception to the into-air stamp rule, confined
to permafrost ground (snow over any other ground is never replaced).
Bushes use overlapping sprays (`block/bush`) in the color of the grass under them (`PlantTint`). Dead shrubs keep their dry wood colors
on both sand and permafrost. The meadow flowers use individual clump sprites, with a continuous
two-tile stem for the sunflower.
Dynamic deserts also grow clumps of small cross-model cacti and short desert flowers outside the
hard sand-sea core (`DesertFloraGenerator`). The real stored Desert biome, sand ground, dry column
and empty surface cell must all agree before a plant is written; the S3a erg retention thins the
fringe. Some small cacti carry a compact flower in the cell above: the base must have been placed
in the same y chunk, so a cactus at its top cell stays unflowered. Legacy generation has none of
these plants. The same pass lays
**bones** on the open sand between the clumps (`DesertFloraGenerator.BonesAt`, a column no plant takes:
`DesertBonesChance`, a `bleached_skull` for `DesertSkullShare` of them, a `bone_pile` scatter otherwise),
under the same biome, sand, air and water checks; both are worldgen-only props mined for one to three
bones (`loot/bleached_skull.json`, `loot/bone_pile.json`). The skull is a six-element model
(`models/block/bleached_skull.json`, one hitbox per element) facing north.
`visual-examples/desert-bones.json` (`VOXEL_TIME=147`).

**Desert life zones** (Dynamic, `WorldGen/Desert/DesertZones`, `DesertConfig`): one pure field splits
the desert into **dead** sand and **lively** stretches. `LifeField` is a smoothstep of
`TerrainNoise.DesertLifeNoise` (offset 613, wavelength 520, 2 octaves). `Life` multiplies it by the
erg's survival, which is 1 at the sand sea's edge and exactly 0 from `ErgDeadWeight 0.6` (inside every
hard core), so a sand sea is dead throughout. Legacy's life is 1 everywhere and nothing below changes
there. Below `DeadBelow` nothing grows: `DesertFloraGenerator.CandidateAt` returns air, a dead shrub
is refused, a `desertLife` tree species (the saguaro, see trees.md) is refused, and bones are
`DeadBonesBoost` times as likely. The plain desert keeps the sparse clumps above. Past `LivelyStart`
the lively share fades in:
- **Ground cover** (`LivelyCoverChance`, weighted by `LivelyCoverWeights`): dry grass, wildflowers,
  `desert_shrub`, small cactus, `barrel_cactus` and `agave`. The wildflowers come in patches of one color
  (`WildflowerAt`, the nearest jittered center of a `FlowerPatchCellShift` grid): the red `desert_flower`,
  the orange `globemallow`, the blue `lupine` and the yellow `desert_marigold`.
- **Red sand** (`RedGroundAt`): the surface past `RedGroundLife` is `red_sand`, with a ragged noise edge.
  It is one cell deep over the sandstone, carries the wind ripples, and the sandworm swims through it.
- **Saguaros**: the cactus species's `desertLife 1` keeps `PlainTreeShare` of its density in the
  plain desert and all of it in a lively stretch.

Every plant stands on sand or red sand (`DesertFloraGenerator.IsGround`).

**Dune ridges** (`DesertZones.RidgeDelta`): the dead sand outside a sand sea gets transverse ridges.
They are `RidgeWavelength 62` apart, `RidgeAmplitude 9` high, and their crests are bent by the erg ridge
noise. They fade in from the desert edge (`RidgeDesertStart/Full`), fade out toward life
(`RidgeLifeStart/End`) and into a sand sea, which keeps its own dunes. The erg's dunes and these ridges
share `DesertZones.DuneProfile`: an eased windward rise to a sharp brink, then a steeper slip face.

**Skeletons** (`DesertSkeletons`, the `DesertSkeletons` stage after the wells): a large bleached skeleton
lying on dead sand. There is one candidate per `SkeletonCellShift` cell at `SkeletonChance`, axis-aligned,
`SkeletonMinLength..MaxLength` vertebrae long. A site is kept only if all of these hold: it is not
excluded, it is Desert, it is dead, it is dry, it is clear, every spine column is stored desert sand,
and the spine's ground varies by at most `SkeletonMaxStep`. Each vertebra is a `bone_block` on its own
ground. Every other vertebra carries face-joined rib arcs, tallest at the chest; the hash weathers a few
rib cells away; a `bleached_skull` lies past the head. It stamps into air only, inside
`WriteBand(nbMax)`. `visual-examples/desert-dunes.json` (`VOXEL_TIME=780`).

**Fossils** (`WorldGen/Fossils/`: `FossilSites` where, `FossilFind` what; tuning `FossilConfig`, Dynamic only): a skull or a rib cage of `old_bone`
sunk a block into what it lies in, small for a raptor or a pterodactyl and large for a triceratops or a T-rex, with two
`<dinosaur>_fossil` cells that give its parts (see "Museum pedestals" in `content-blocks-items.md`). Three kinds of site, each a pure function of its
square: the underground jungle's floor and walls (one to a `JungleCell` square, a wall's skull looking out over the ground; off
trails, water and shrine gates, under the trees), the edge of some of its tar pits (small ones), both stamped by `UnderJungleStamp`; and
a skull in the foot of some of the desert's rock formations, looking out over the sand (`InRock`, `StampDesert`, `Stage.Fossils`, after the skeletons). FOUND_COORDS `visual-examples/fossil-find.json` (`VOXEL_TIME=147`).

Dynamic forest, jungle, savanna, steppe and dry Taiga also use a denser wetness-driven ground-cover
roll (`DynamicGroundCover`): it chooses weighted grass, fern, tall fern or bush only on actual dry
grass, with Jungle mud admitted in Jungle only. Snow-covered Taiga remains bare. A tall fern's
lower half holds a named-supported top and the two sway as one stem in the same y chunk; at the top boundary it
falls back to a single fern. `JungleBushGenerator` admits sparse horizontal two- or three-cell
bushes on equally high grounded grass or Jungle mud, all-or-nothing inside one chunk column.
Bushes are non-solid, slow movement and cannot hold another block or a full-face attachment;
they are not species leaves, so a fluid washing them away does not schedule tree leaf decay.
Hard erg-core intersections, occupied cells, water and insufficient cloud clearance reject whole
plants. Legacy's former tuft and shrub decisions are unchanged.
**Dense Dynamic ground cover** (tuning in `GroundCoverConfig`; Legacy reads none of it). Where the weighted roll
grows nothing on open grass of the forest, steppe, savanna or taiga, `MeadowGrass` may still add plain `tall_grass`:
its share follows a meadow field (seed offset 261, `MeadowGrassFrequency`) through a smoothstep from `MeadowGrassThin`
to `MeadowGrassThick`, scaled down to `MeadowGrassDryScale` in a dry climate, so thick meadows alternate with thinner
patches and the fern, tall-fern and bush counts stay the weighted roll's. Dynamic flowers come from `MeadowFlowers`
instead of the Legacy spread rule: a clump field (262, `FlowerClumpFrequency`) admits a column only above
`FlowerClumpThreshold`, its share rising from the rim's `FlowerClumpEdgeDensity` to the core's
`FlowerClumpCoreDensity`, scaled by forest openness (`FlowerOpennessMin..Full`), in the forest and steppe (an oasis
plants its own flowers, `OasisFlora`); a coarser kind field (263) bands the clumps into one kind each (`MeadowFlowerKinds`: `poppy`,
`buttercup`, the two-tall `sunflower`, the large `rose`, `cornflower`, each with its own density scale), so each
clump is one color. A sunflower stand and a rose bed are sparser than the small flowers, and a sunflower needs its head's air cell in the same chunk, or it is left out (its
`sunflower_top` holds only on its stem, `supportBlock`, and sways with it as one stem). `CliffVineGenerator`
(its own `Stage.CliffVines` after the foliage) hangs `cliff_vine` strands on forest, jungle and taiga cliff faces:
where a column's ground lies at least `CliffVineMinDrop` under a horizontal neighbor's, a strand hashed from
(column, direction) with `CliffVineChance` fills the low column's air beside the wall from the neighbor's top cell
down `CliffVineMinLength..MaxLength` cells (never past the foot). The vine is a flat, grass-tinted `support:
"attached"` model block (`block/wall_vine`) whose state byte is its facing away from the wall, so it pops with the
rock behind it; a wall cell inside the chunk must hold a full face, across the chunk border the neighbor's
column fill stands in (`ColumnData.IsFilledSolid`: the heightmap, except a funky column's hollows, so no strand hangs
beside an overhang's empty underside). `visual-examples/ground-cover.json` (`VOXEL_TIME=147`).
Wild cotton grows in **clumps** in the savanna (`CottonGenerator`: a savanna center whose desert
weight stays under `CottonMaxDesertWeight`, where the savanna/sand dither starts, so a clump never
lands on dithered sand), stamped after the pebbles and before the flowers and foliage. Placement is the reusable
`PlantClumps` rule over a `PlantClumpSpec`: one candidate clump per coarse cell, its center jittered
inside the cell (so centers are at least `MinCenterSpacing` apart), a disc whose `MinMembers` nearest
cells always belong and whose rest thin toward the rim, and a column asks every cell that can reach
it, so a clump is never cut at a cell or chunk border. A pure hash of (cell, seed), no noise, so no
reseed; a later clumped plant needs only its own spec and gate. Its seeds farm it as `cotton_crop` (see "**Farming**" in
`content-blocks-items.md`).
**Wild crops** are the second user (`WildCropGenerator`, Dynamic worlds only so the Legacy recipe stays frozen):
`wild_wheat` clumps on the steppe and `wild_barley` clumps in the forest, each crop its own `PlantClumpSpec` (the
shared `WorldFeatureConfig.WildCrop*` shape, its own salt) gated by the undithered biome at the clump's center, stamped
right after the cotton on dry grass with air above, off beaches and water columns. Breaking one drops the plant
(`wheat`, `barley`) that crafts into its seeds (see "**Farming**" in `content-blocks-items.md`); `WildCropTests`.
**Wheat fields** (`WorldGen/Features/WheatFields.cs`, `WheatFieldSite.cs`, tuning `WheatFieldConfig`, switch `WheatFields`,
Dynamic only): broad, near-solid golden fields on flat open grassland. **Sites**: at most one per `CellBlocks` (384) cell
(salt `WHET`, `Chance`), at the first of `SpotTries` rolled spots, off the spawn clearing, where the center and at least
`MinOpenShare` of `SamplePoints` points spread over the disc (`MinRadius..MaxRadius`, 52-108) are steppe, or forest with
`ForestOpenness` over `MinForestOpenness`, dry, and within `MaxSampleRise` of the center's height (`LandHeightAt`, so a verdict
reads no carving or rock form, and never a tree). **Outline**: that disc pulled inward by a noise (offset 811), its last
`FrayBlocks` thinning out into the grass. **Columns** (`Stamp`, `Stage.WheatFields`, right after the wild crops, whose clumps
stay, and before the flowers and foliage, which fill the gaps): grass with air above in the steppe or forest, off beaches,
water and `FeatureExclusion`, whose ground steps at most `MaxStep` within `SlopeReach` blocks (one more halves the share; a leaning rock counts as
the ground under it, so a field runs right up to one), so a
field stops at the foot of a hill and grows round boulders, ruins and rocks. Mostly `field_wheat`, with patches of `goldenrod`
(812) and of `tall_grass` (813). A field keeps only `TreeKeep` of its trees (`WheatFields.ClearsTree` in
`TreeGenerator.TryGetSite`). **Balance**: `field_wheat` drops one wheat in fifty plants (`loot/field_wheat`), to a hand and a scythe
alike, so a cleared field of 2,000-5,000 wheat gives about 40-100, while a `wild_wheat` clump always drops. **From afar** both
plants carry `farTop` (see `content-blocks-items.md`), so the far LOD and the map show the field, and `DistantTerrainFill`
stamps it for the outermost ring. **Frequency** (a 12,288-block square round the origin): 52 fields on seed 1337, 51 on seed
424242. `visual-examples/wheat-fields.json`; `WheatFieldTests`.
How a tree is grown, stamped, felled and decays is in `### Trees`. Mob spawning (`MobSpawner`,
shared by slimes and goblins) takes a column whose biome spawns mobs (`MobSpawner.SpawnsMobs`:
every land biome, so only the ocean spawns nothing; a supplied column's stored biome, a generated column's undithered
`TerrainGenerator.BiomeAt`). Steppe and savanna hold lakes and rivers like the forest
(`WaterBodies.CanHoldSurfaceWater`: every land biome but the desert; Charred lakes and rivers are
lava, see **Charred**).

**Scenery and landmarks** are pure per-cell functions like the rest of worldgen — each decided
from a hash of (cell, seed) or a `PlantClumps` clump, stamped per chunk and clipped at its border,
into air or stone only.
Each stamp also declares a conservative
`WriteBand` (a `StampBand`: the world-y range its `Stamp` can write, derived from its own code, never
from tuning), and `ChunkTerrainFill.GenerateBlockData` skips a stamp whose band misses the chunk, so the
output is bit-identical; a new feature stamp must add its band and its row in `StampGateTests`' feature
table (`stampGates: false` is the test-only ungated path, PERF_TODO G6). A stamp whose site can sit in
a neighbor chunk column (fallen logs, boulders, wells) gets only an upper bound from
`ChunkTerrainFill.NeighborhoodHeights` (the trees, `TreeGenerator.WriteBand`, take its lower bound too: a
chunk below the neighborhood's lowest ground minus the deepest tree reach never reads the tree batches, PERF G20), and the snow canopy pass (`SnowGenerator.StampCanopy`, beside
the gated `StampGround`) is never gated, since its leaves may come from neighbor trees:
- **Fallen logs** (`FallenLogGenerator`): a rare hollow log of 3-5 cells lying along X or Z on the
  floor, one per 32-block cell (a log never leaves its cell, so two never cross). Its block is the
  `hollow_<species>_log` of the **start column's** biome tree species (`worldgen.fallenLog`,
  `FallenLogGenerator.HollowLogFor`, the mossy one in the jungle's river country; `TryGetPlacedLog` is the one placement rule the stamp and the
  tests share): oak in the forest, spruce in the taiga, stone pine in the savanna. A biome whose
  species declares none gets no fallen logs (the desert's cactus, the dead tree of the tundra and
  steppe, the oasis palm), and neither does a start column whose stored, dithered surface biome
  differs from `TerrainGenerator.BiomeAt` (so no stone pine log lies on dithered desert sand) or a
  water column. In Dynamic the start-column species follows the dithered biome, so the same
  stored-biome check admits a matching log across an ecotone; Legacy keeps its original pure-biome
  species choice. The hollow log is an ordinary `facing: "horizontal"` model block, not tree wood, so
  it never welds, fells or decays: the shared `block/hollow_log` model is a square tube authored
  along Z (3 px walls round a 10 px hole, open at both ends, each wall split at the cell's middle so
  no quad covers a whole side), its outside the species log's own side tile and its inside and end
  rings the placeholder `hollow_<species>_log_inner`/`_end` tiles. The state byte holds a facing (`FacingAlongZ` = north
  or `FacingAlongX` = west, picking the pre-turned model and boxes), never a `WoodState`. Its four
  wall `hitbox`es with `collidesByHitbox` leave the hole open to the raycast and the player body
  (only the player: mobs, drops and projectiles see a full cell). Its `hardness` is half the
  species log's full-cube one with the same axe gate, so it mines in half the time; it is
  an item of its own that drops itself, and `stumpLog` lets it stand upright on a tree stump and split there in half the
  blows (2) into half the planks (`loot/hollow_log_split.json`) of a whole log. Known gap: snow does not settle on a taiga log, since the log
  takes the cell the snow pass would cover. `visual-examples/hollow-logs.json` (`VOXEL_TIME=147`) frames one in each biome.
- **Ground sticks** (`StickGenerator`, Dynamic only, stage `Sticks` right after the pebbles, so a pebble pile keeps
  its cell, and before the flowers and the grass): a `branch_pile` of one stick, or two with `StickPairChance`, never
  more, in the air cell over the ground. One hashed roll per column: under `StickNearTreeDensity` it lies where a
  tree with leaves roots within `StickTreeReach` columns (`TreeGenerator.TryGetTree`, so a cactus or a dead tree
  drops none), under the far smaller `StickOpenDensity` anywhere in a forest, taiga, jungle or swamp
  (`StickSavannaOpenDensity` in a savanna, nothing elsewhere). The ground must be in the `stick_ground` tag (grass,
  dirt, mud, jungle mud: no sand, snow or rock), the column dry, outside `FeatureExclusion` and not one the flower
  scatter claims (`FlowerGenerator.ClaimsColumn`). A pair writes its count into the state byte and a lone stick
  leaves it 0, which `BranchPileGenerator.CountWithState` reads as one, so the count is the cell's own under any
  seed and travels to a client unchanged; breaking it drops its sticks (`loot/branch_pile.json`).
  `StickGeneratorTests`, the loopback case in `GameServerTests`; `visual-examples/ground-sticks.json`
  (`VOXEL_TIME=147`).
- **Boulders** (`BoulderGenerator`): a rare 2-4 cell blob of stone or cobblestone on the forest,
  taiga, steppe and savanna floor, never beside a Dynamic hill outcrop (`HillOutcrops.IsNear`, see
  "Hill outcrops", which are the tilted, half-buried bigger rocks of the same biomes) or a big boulder
  (`BigBoulders.IsNear`, see "Big boulders").
- **Cairns** (`CairnGenerator`): a three-cell cobblestone stack with a one-stone pebble hat on a
  local summit.
- **Ruined pillars** (`RuinedPillarGenerator`) and the **desert well** (`DesertWellGenerator`):
  broken stone columns on the surface, and the desert's ring-and-roof well dug into sand over
  sandstone.
- **Sea stacks** (`SeaStackGenerator`): stone stacks rising out of the sea near a shore.
- **Hot springs** (`HotSpringGenerator`, its bowl a `Shapes/BowlPool` of `HotSpringGenerator.Shape`, tuning `WorldFeatureConfig.Spring*`): steaming pools on cold
  dry land, at most one per 2^`SpringCellShift`-block cell (chance `SpringChance`, salt 0x5F1D, cold weight at least
  `SpringMinCold`, never on Charred, desert or ocean columns), cached per cell and reset in `WorldSeed.Apply`. A site is
  a bowl, or two overlapping ones (`SpringTwinChance`), each a `LobedOutline` of a radius rolled from `SpringMinRadius`
  to `SpringMaxRadius` with skew `SpringSizeSkew` (most are pools of 2-3 blocks, a few reach 7-9), plus a rim jitter,
  so no outline is a circle. Its floor is a sphere cut by the surface: `SpringDepthBase + SpringDepthPerRadius` times
  the radius deep in the middle (at most `SpringMaxDepth`), falling as 1 - t^2 to nothing at the outline. The water
  stands at the lowest rim (the lowest ground of the dry columns beside the water), so it meets the shore there and
  stands under it everywhere else; a bank `BankWidth` wide (`SpringBankWidth` plus `SpringBankPerRadius` per block of
  radius) rises from the water's jittered edge one block per block, cutting only ground over it, so no column beside
  the water is more than a step over it. A site whose footprint holds ground higher over the water than its bank is
  wide is tried again `SpringShrinkStep` smaller, and refused below `SpringMinRadius`; one whose footprint meets a
  `FeatureExclusion` footprint, a volcano cone, the sea (Dynamic), or any lake, river, swamp, tarn or ravine guard
  column is refused outright. `TerrainGenerator.Compute` shapes the footprint (`ShapeColumn`), floods the water to the
  level and suppresses its cave entrances; `HotSpringGenerator.StampFloor` turns the floor of every water column to
  `sulfur_block` (two cells where the water is two or more deep), which is what keeps the water hot (see "Hot water"
  in `architecture-and-worldgen.md`). Every reader asks the same site: `IsSite` (the footprint: no freezing, no snow on
  the bank, no canyon water), `IsPond` (the water), and `Meets` (one box test for any feature that must keep off a
  spring: anomalies, desert rocks, frost cracks, igloos). The far LOD shows the real blocks. The bowl itself (`BowlPool.TryBuild`: the lobed outline, the
  twin, the level at the lowest rim, the bank, the shrink-until-it-fits retry, `ShapeColumn`) is shared with the oil
  pools below; a `BowlPoolShape` carries the tuning and the refusal is the caller's.
- **Oil pools** (`Desert/OilPools`, `Desert/OilPoolDressing`, tuning `OilPoolConfig`, switch `OilPools`): small pools
  of `oil` in the deep desert (desert weight at least `MinDesertWeight`), Dynamic only, at most one per
  2^`CellShift`-block cell (chance `Chance`, salt 0x011B), cached per cell and reset in `WorldSeed.Apply`. A site is a
  `BowlPool` (radius `MinRadius`..`MaxRadius`, a twin at `TwinChance`, `MaxDepth` deep), so the oil is held on every
  side, level and flush with its lowest rim, and lands in a dip between dunes or on a flat. A footprint is refused
  within `SpawnClearance` of the origin, on a `FeatureExclusion` footprint (pyramids, ruins' sites, towers...), a
  volcano, an oasis (`OasisGenerator.IntersectsCandidateDisc`), a hot spring (`Meets`), a desert well, a surface ruin
  or a desert skeleton (each within its reach plus `FeatureClearance`), and on any lake, river, swamp, tarn, ravine or
  sea guard column (`BowlPool.IsDryLand`). `TerrainGenerator.Compute` shapes the footprint and marks the oil columns
  (`ColumnData.OilPool`); `ChunkTerrainFill.FillPool` floods them with oil over a `tar_sand` plug wherever a cave or a
  shore opens beside the oil (`LavaPoolCrust.Holds`, as for lava), so no generated oil ever flows. `OilPoolDressing.Stamp`
  stains the bed (two cells deep under two or more of oil) and a ragged rim `RimStainWidth` wide to `tar_sand`, and puts a
  `bone_pile` or a `dead_shrub` (`DressedShare`, `BoneShare`) on the first stained rim column along a hashed heading.
  Reeds, lily pads, trees, snow, waterfalls, boulders, the elevated-water seal and the near-water mob spawns skip oil
  columns. `/locate oil` (`StructureLocator.TryFindOilPool`, within `LocateRings` cells) lands on the first dry
  column east of the nearest pool. Over seeds Default, 4242, 90210 and 777 the nearest pool from a desert's middle was
  a median 400 blocks away (at most 923), against 174 (436) for an oasis. `OilPoolTests` locks the hold, the level,
  the flush rim, the clearances and that every column of a pool finds the same pool.
- **Salt flats** (`Desert/SaltFlats`, `Desert/SaltFlat`, tuning `SaltFlatConfig`, switch `SaltFlats`): rare small pans of
  cracked white `salt_flat` in the deep desert, Dynamic only, at most one per 2^`CellShift`-block cell (chance `Chance`,
  salt 0x5A17), cached per cell and reset in `WorldSeed.Apply`. The center is drawn far enough inside its cell that a
  footprint never leaves it, so a column asks one cell. The pan lies inside a lobed, jittered outline, dead level at the mean
  of its ground; in the `BankWidth` ring round it the ground is held within `BankSlope` a block of the level, from above and
  below, and a site stands only where every column of the footprint already lies within that at the ring's edge, so nothing
  steps (it shrinks to `MinRadius` before it gives up; a cell
  tries `Tries` spots, since most of a desert is too steep). It keeps off what the oil pools do (`DesertLandmarks.Crowd`) and off
  the pools themselves; desert rocks, sinkholes, big boulders and every tree keep off it (`SaltFlats.Meets`), the desert flora
  because it wants sand. `TerrainGenerator.Compute` levels the columns (no ravine or cave mouth in the footprint) and
  `SaltFlats.Stamp` lays the salt `Depth` deep, for the far LOD too, with a `lithium_crust` on `CrustChance` of the columns.
  The pan grows the crusts back (`randomTick` `growCrust`, "Random ticks" in `architecture-and-worldgen.md`). Dug up it gives
  plain salt and never itself, so lithium is always fetched from the desert. `/locate salt_flat` lands on the pan. In seed 1337, 36 of
  168 desert cells within 5,000 blocks hold one, of 160 to 530 blocks of salt with 16 to 70 crusts; the nearest to the spawn
  is at (404, 11, 178).
  `SaltFlatTests` holds the level, the bank and the crusts.
- **Quicksand and deep mud** (`WorldGen/Mires/`: `MirePits`, `MirePit`, `MireKind`; tuning `MirePitConfig`, switch `MirePits`): small
  pits of `quicksand` on the flat ground between the desert's dunes, of `deep_mud` in the swamp's and the jungle's mud
  (`Wetland.SurfaceBlock`, `JungleMud`), on some of the river country's mud shores (`RiverShoreChance`, never in the grass above them) and,
  rarely, in a forest. Dynamic only. At most one per chunk column, rolled from a hash
  (salt 0x3A1E) and built from that column's finished `ColumnData` alone, the pit and its rim wholly inside it, so nothing crosses
  a chunk border; cached per column, reset in `WorldSeed.Apply`. Since it reads finished columns, nothing
  `TerrainGenerator.Compute` depends on may ask it. A pit is the part of a lobed outline whose columns are dry, dead level and
  walled by ground at least as high on all eight sides, with `LevelRimShare` of its rim level with it; a bowl, a block deeper with
  every ring inward. It keeps off the spawn, `DesertLandmarks.Crowd`, every landmark, range and surface structure, and any
  cave right under it (`NoiseCaves`, `WormCarver` and `SeaCliffCarver` `CarvesAt`). `MirePits.Stamp` runs after the carvers and the
  water, for the far LOD too, and closes with sandstone or dirt whatever is still open under it (`BedBlocks`) or beside
  it. A few of the deepest hold a `clay_urn` (quicksand) or a `bone_pile` (mud) at the bottom. Trees (`TreeFooting`), fallen logs, boulders and
  pillars ask `MirePits.Meets`; worldgen and falling snow, plants and pebbles go by the block; mobs by `HarmProbe`. `/locate quicksand`
  and `/locate deep_mud` land beside the nearest. In seed 1337 a pit lies in 16% of the jungle's chunk columns, 15% of the swamp's, 3% of the
  desert's and 0.3% of the forest's; the nearest quicksand to the spawn is at (282, 9, 245). `MirePitTests`, `visual-examples/quicksand-land.json`.
- **Oases** (`OasisGenerator`, `OasisFlora`, tuning `WorldFeatureConfig.Oasis*`): a mini-biome in the deep desert,
  at most one per 128-block cell (chance `OasisChance`, salt 0x0A51) and never within two footprints of an earlier
  site, clear of the `FeatureExclusion` footprints and the volcanoes, and (Dynamic) never on a coast: a site whose
  footprint, grown by one column, holds a sea column (`Ocean/SeaReach.Meets`) is refused, since its basin is kept dry and
  would stand as a dry bowl in the sea (`SeaEdgeTests`). A site (`OasisGenerator.Site`, cached per cell,
  reset in `WorldSeed.Apply`) is three nested rings measured from the pond's rim (`Edge`: below 0 is water): an
  irregular pond (a `LobedOutline` of radius `OasisPondRadius`, lobing `OasisPondLobing`, plus a fine rim jitter),
  its floor stepping down to `OasisMaxDepth` toward the middle and its water at the site's surface (the lowest
  ground of the center and eight points on the pond's ring, less one), held by banks at least a block over it; a sand
  bank `OasisBankMin..+OasisBankSpan` wide (it varies with the heading); then a green ring (its own `LobedOutline`
  of width `OasisGreenWidth`) and a fade `OasisFadeWidth` wide back to the desert. `TerrainGenerator.Compute`
  flattens the land toward a gentle rise over the surface (`ShapeColumn`, the weight fading out across the fade
  ring, so the edge meets the dunes with no step), marks grass (`ColumnData.Oasis`, filled as Forest) where the
  `Lushness` (1 across the pond, bank and green ring, falling smoothly to 0 across the fade) plus two jitter
  noises passes one half, so the green frays into patches; suppresses the cave entrances by the lushness; and lerps
  the tint climate's wetness toward `OasisTintWetness`, so the grass is lush, not the steppe's straw.
  `OasisFlora.Stamp` (stage `Oasis`, after the foliage) fills any cave air under the pond and its banks with a
  sandstone bed, clears the dead shrubs, sets rock clusters (`OasisRockChance`: sandstone, cobbled sandstone and
  mossy cobble at the water's edge, rising out of the shallows), and plants the undergrowth: `OasisFloraDensity`
  times the lushness, ferns, tall ferns and bushes near the water, grass and flower patches farther out, sparse
  grass on the bank. Reeds stand in patches in the shallows (`OasisFlora.IsReedy`, read by `ReedGenerator`), and
  `OasisPapyrusShare` of those patches are `papyrus_plant` instead (`OasisFlora.IsPapyrus`), which grows nowhere else.
  Palms (`palm.json`, `worldgen.oasis`) are planted by the tree pass on the green ring, thinning out across it
  (`OasisGenerator.PalmShare`), never in the pond. **Camel hook:** `OasisGenerator.IsOasis(x, z)` (lushness at
  least one half; `LushnessAt` gives the 0..1 value) is the tag a spawn rule targets; it is a pure function of
  position and seed, so the server and every client agree. 
  `visual-examples/oasis.json` (`VOXEL_TIME=200`) films the site at (275, 383), the nearest to spawn.
- **Bamboo forests** (`BambooGroves` decides where, `BambooStamp` grows them, stage `Bamboo` before the trees; Dynamic only,
  tuning and the switch `BambooGroves` in `BambooConfig`): a mini-biome inside the jungle and the warm wet forest at its edge.
  At most one per `CellBlocks` cell, on the first of `SiteAttempts` spots whose jungle weight, relief, dryness and
  clearance (the `FeatureExclusion` and structure footprints, spires, arches, waterfalls, monoliths, anomalies) allow it; it
  keeps `CellMargin` from its cell's edge, so no chunk column ever meets two. A grove is a `LobedOutline` of culms one block
  apart at their thickest (`SparseShare..DenseShare` by a slow wave), lower and thinner toward the edge (`EdgeFade`), cut by
  two crossing families of winding ways `PathHalfWidth` to each side and a glade in the middle, on a floor of `bamboo_litter`
  that frays into the host's grass. `tools/generate-bamboo-art.py` wraps fallen leaves across tile edges and uses
  the same litter over dirt on the sides. `TreeGenerator.SpeciesAt` grows nothing in one. The stored biome stays the host's:
  `BambooGroves.IsGrove(x, z)` (pure, any thread) is the tag the panda's spawn rule and the X overlay's biome name read.
  The `bamboo` block is a culm piece whose state is its form (bare, side leaves, crown) times its place in the cell (five);
  `needsSupport` with a `supportKin` of its own brings everything above a cut down. It splits into a branch and chars into
  charcoal; nothing regrows it. Models and tiles: `tools/generate-bamboo-art.py`. The far LOD shows the real blocks
  (`DistantTerrainFill` stamps it too). `BambooGroveTests`, a `StampGateTests` row; `visual-examples/bamboo-grove.json`
  films the one of radius 35 at (-565, 252) in seed 42.
- **Cenotes** (`CenoteGenerator`, Dynamic only, stage `Cenotes` after the meteors, tuning `WorldFeatureConfig.Cenote*`): a
  round sinkhole in the jungle or the savanna, one per 128-block cell at most (chance 0.8, salt 0x5E84), on dry ground whose
  rim ring stays within `CenoteMaxStep` of the center and clear of the `FeatureExclusion` footprints. It is cut from the
  center's ground: a lip `CenoteMinRadius..MaxRadius` wide three rows down, then widening two columns under it, dropping
  `CenoteMinDepth..MaxDepth` rows to a clear pool `CenoteMinPoolDepth..MaxPoolDepth` deep, sealed by a stone ring and a sand
  floor so no water flows out. `CenoteVineStrands` jungle vines hang from the lip's rock at hashed bearings, short of the
  water, and `CenoteLilyPadShare` of the surface cells hold a lily pad. No tree is planted within `CenoteTreeMargin` of its rim
  (`CenoteGenerator.IsNear`, read by `TreeGenerator.SpeciesAt`). `CenoteTests`, a
  `StampGateTests` row; `visual-examples/cenotes.json` (`VOXEL_TIME=147`) films the savanna one at (423, -272), the nearest
  of eight within 3,000 blocks of spawn (most lie in the jungle far to the east).
- **Reeds** (`ReedGenerator`) and **lily pads** (`LilyPadGenerator`): shore reeds on the shallow
  water edge and pads floating on ponds. Lakes, wetland pools and cenotes use a separate hash draw
  (`LilyPadGenerator.PadFor`, `WorldFeatureConfig.LilyBloomShare`) to select flowering pads without moving
  pad sites. Both variants use the same thin walkable surface and swimmer break rule.
- **Glow mushrooms** (`GlowMushroomGenerator`) on dry, dark cave floors at least `GlowMushroomMinDepth` under the
  column's top, air over a solid cell with air above. A Legacy world keeps its frozen rule (one hashed column in
  `GlowMushroomChance`, the first such floor of the chunk's column). A Dynamic world grows them in **patches**
  (`GlowMushroomPatches`, tuning `CaveLifeConfig.MushroomPatch*`): one patch center hashed per 3D cell
  (`MushroomPatchCellBlocks` across, `MushroomPatchCellHeight` high), kept a radius in from the cell's sides so a
  point query reads one cell; each patch rolls its radius (`MushroomPatchMinRadius..Max`) and peak density
  (`MushroomPatchMinDensity..Max`). A floor cell's chance is that density times `sqrt(1 - (d/R)^2 - (dy/ReachY)^4)`:
  dense in the middle, thinning to its rim, flat-topped in height so the patch lies on whatever floor it meets
  within `MushroomPatchReachY` of its center and never on the floors above or below. The patch exists when its roll
  falls under the share of the floor cell's cave biome (read from the chunk's `CaveBiomeMap`, so `ChanceAt`/`Has`
  and the stamp agree across seams): `MushroomPatchFungalShare` in fungal caves, `MushroomPatchDampShare` in plain
  caves near water (a `CaveFluidSources` pool site within `MushroomPatchDampReach`, in the pools' band) and
  `MushroomPatchDryShare` elsewhere in them, `MushroomPatchRareShare` in crystal and echo caves, none in the
  magma-touched deep. Measured over 2,592 chunks round the origin down to the barrier (seed 1337, mushrooms per
  1,000 dry floor cells, before / after): plain 36.8 / 0.3, frozen echo 37.1 / 1.6, desert echo 39.1 / 0.9, crystal
  37.8 / 0.4, fungal 38.5 / 20.0, magma deep 37.0 / 0; 7,412 mushrooms became 220. The stamp costs about 6.4 us a
  chunk (2.5 us before). `GlowMushroomPatchTests`.
- **Cave formations** (`CaveFormationGenerator`): stalactites hanging from ceilings and stalagmites standing on
  floors, every part `needsSupport` and `flowResistant` (rock: a flow leaves them standing). Every part of every rock
  is one block family, `block_families/cave_formations.json` (`BlockFamilyExpander`, see "Block families" in
  `content-blocks-items.md`): six parts for each of 18 rocks (stone, the five sandstones, frost stone, permafrost,
  ice, limestone, charred stone, mossy cobblestone, overgrown stone, rock salt, obsidian, basalt, hellrock, scorched
  hellrock; 108 ids, 18 of them the former files), each wearing its rock's own tile and digging and dropping like it.
  Skystone has none: formations grow only under a column's carved top and in hell, never under a sky island. A Legacy
  world gives sandstone and frost stone their own and every other host stone's, as before, and keeps its one-cell points (`StampCells`: a hashed ceiling or floor cell, a stalactite dripping a stalagmite
  onto its column's floor). A Dynamic world grows **tall formations** (`CaveFormationChains`, tuning
  `CaveLifeConfig.Formation*`): one to `FormationMaxLength` cells, built of parts (`FormationPart`: a thick `_base`
  at the rock, tapering `_middle`s, the tip, which keeps the one-cell block's id so older worlds keep theirs; a
  two-cell one is a middle and a tip). The pass walks each column's rooms (a run of air inside the chunk, at least
  `CaveFormationMinDepth` under the column's top; a cell outside the chunk counts as closed, so a formation never
  crosses a chunk border). A ceiling cell roots a stalactite when its hash is under `RootChance`, a `ValueLattice`
  (`FormationClusterSpacing`) that is `FormationClusterChance` in a cluster and `FormationLoneChance` between, so
  formations stand in clusters with bare caves between. In a room `FormationColumnMinHeight..MaxHeight` high,
  `FormationColumnShare` of the stalactites meet the floor as a **column** (hanging half over standing half, joined
  at their middles, no tips). Otherwise its length is `roll^FormationLengthPower` times the room's free height (the
  room's height less `FormationHeadroom`), so a low passage gets short points and a tall hall long ones;
  `FormationDripShare` of them drip a stalagmite under it, and a floor cell may root one of its own, all within the
  same free height: nothing but a column closes the `FormationHeadroom` cells a player walks through, and a room
  that low grows none. A point a lava lake will fill (`CaveLavaLakes.Contains`, a pure plan the probe builds
  without cave life) shortens a stalactite and keeps a stalagmite or column off it, so nothing floats over the
  lava. Every part is laid in plain stone; once every later stamp has laid its rock (the cave palettes, biome stone,
  strata, structures, hell), `CaveFormationRocks` gives each chain the formations of its root (the cell over a
  stalactite's top, under a stalagmite's foot), part for part, so a basalt ceiling hangs basalt points and a column's
  two halves keep their own roots' rocks. A root in the family's `embedded` list (the `ore` tag, the crystals, magma,
  fungal glow, saltpeter, sulfur) borrows a family rock beside it; any other root (soil, sand, gravel, wood, a
  structure's blocks, or air where a later stamp cut the chain off) takes the chain away. Each chain is shaped again
  for the length it has, ending in a tip or, where it meets the other half of a column, a middle: a Dynamic
  `StructureStamper.Stamp` clears formation parts from the cells of its box it leaves as they are, so a structure owns
  its whole box and a chain it cut short tapers again. **Hell's caverns** grow them too (`StampHellFormations`, the
  same pass under `HellTopY`, after hell's trees and before its ruins), so the hellrock, basalt and scorched hellrock
  halls hang long points in tall caverns, none in lava and none in a ruin's box; the volcano's and the barrier's
  insides are stamped after them and keep none. Hell's fill went from 0.24 to 0.26 ms a chunk (the hell pass 12 us,
  the rock pass 8 us); in the overworld the rock pass costs 7-60 us a chunk, and the formation stage's own figure
  includes the lava lake plans it is first to ask for (the lake stamp then finds them built: chunk totals with
  formations on and off agree within noise). The parts
  share a `supportKin` (`stalactite`, `stalagmite`), so `BlockSupport.CanHold` lets a part hang from or stand on the
  next one, and mining the rock or any part pops what it held through the usual support recursion (with loot, on
  the server for every client). Over the same 2,592 chunks the hanging lengths 1..6 came out 4,149 / 1,620 / 906 /
  601 / 405 / 265; the stamp costs about 21 us a chunk (9 us before). `CaveFormationChainTests`, `BlockFamilyTests`,
  `GameServerTests.MiningAFormationsRootBringsTheWholeChainDownForEveryClient`;
  `visual-examples/cave-formations.json`.
- **Geodes** (`GeodeGenerator`) and **meteor craters** (`MeteorGenerator`): a hollow, crystal-lined
  sphere deep in solid stone (its `sapphire_crystal` is, like the other gems, on the reflective
  material path), and a blast crater with scattered meteor rock, its bowl lined with obsidian
  (`MeteorCharredChanceFactor` times as common in Charred land). The bowl is cut dry, so in a Dynamic world a crater
  whose disc, grown by one column, holds a sea column (`SeaReach.Meets`, verdict cached per rolled crater) is refused:
  it would stand as a dry pit beside the sea or an air pocket under it.
- **Gravel and sand pockets** (`GravelPocketGenerator`): blobs of loose rock buried in stone, both
  `falls` blocks, so mining into one can bring a small collapse down. A pocket is one material: gravel, or sand
  within `SandPocketMaxBurial` of the surface where a slow noise (offset 226) says so; Legacy keeps its per-cell mix.
- **Underground pools** (`UndergroundPoolGenerator`): still water on carved cave floors.

The tuft density of the `tall_grass`/`dead_shrub` plants runs with the climate's wetness
(`FoliageGenerator.GrassDensityAt`, `GrassDensityDry`..`GrassDensityWet`) and every flower stands in
an open-forest clump (`FlowerGenerator`, the `PlantClumps` rule), spread inside it at most one per
`MeadowFlowerSpacing` square patch at a spot off the patch's last row and column, so no two flowers touch
(`FlowerGenerator.IsSpreadSpot`).

**Cave biomes** (`WorldGen/Caves/`, CB-1, tuning `CaveBiome*`/`CaveEcho*`/`CaveDeep*` in
`WorldGenerationConfig`) dress the overworld's carved caves. `CaveBiome` is its own enum, never the surface `Biome`.
Three 3D noises (seed offsets 179 echo drift, 180 deep drift, 181 selector) are sampled on a world-aligned stride-8
lattice and blended with `OreNoiseLattice.Trilinear`, and the one rule `CaveBiomes.Classify` turns them, the cell's y,
its depth under its column's top and the column's stored, dithered surface biome into a cave biome:
- **Echo**: from a jittered cover (`CaveEchoCoverBlocks` plus up to `CaveEchoCoverJitterBlocks`) under the column top
  down to `CaveEchoBottomY + CaveEchoDriftBlocks * drift`, a frozen or taiga column's caves are FrozenEcho (frost_stone,
  permafrost floors), a desert column's DesertEcho (sandstone), a Dynamic jungle column's JungleEcho down to
  `JungleTubeMaxDepth` under its top only (plain below, so the regular caves return deeper), every other column's plain.
  JungleEcho's palette overgrows only the cave faces (`CaveBiomePalette.Wall`/`Floor`/`Ceiling` `overgrown_stone`,
  `mossy_cobblestone` accents at `CaveJungleAccentRate`); the rock behind them stays stone. No echo volume carries it
  (`CaveEchoVolumes`, whose site cache is keyed by seed and profile).
- **Sub-biomes**: under the echo, MagmaDeep (scorched_hellrock, magma_block accents) at or below
  `CaveDeepTopY + CaveDeepDriftBlocks * deepDrift`; above it the selector picks Crystal (stone with sapphire_crystal
  accents), plain or Fungal (fungal_moss floors, fungal_soil ceilings, fungal_glow accents).
- Nothing at or below `BarrierTopY`, so the barrier and hell are untouched. Every palette block is reused (no new
  content id) and is solid, opaque and occluding; ice, sand, gravel and basalt are deliberately not used.

`CaveBiomes.At(x, y, z, surfaceBiome, surfaceHeight)` (the column's `ColumnData.Biomes[i]` and `Heights[i]`) equals
what `CaveBiomes.Fill` writes into the chunk's `CaveBiomeMap`, bit for bit across seams; the map is filled once, right after
the column fill (`Stage.CaveBiomeMap`), and read by every cave consumer below. The pass (`Stage.CaveBiomes`) runs after `UndergroundPools`
and before `RuinsUnderground`, gated by `CaveBiomes.WriteBand` and a `StampGateTests` row, and rewrites only cells that
are exactly `stone`, so ores, pockets, geodes, pools, lava and plants are untouched. It swaps a non-plain biome's whole
stone volume to its base stone and takes the floor, ceiling and accent from in-chunk openness (`CaveBiomes.RoleAt`),
so a cave face on a chunk plane still wears the biome stone. A per-lattice-cell `CellRule` decides most cells from the
corner ranges, exactly; only cells near a line pay their own blend, and a lattice cell wholly under every echo line is
classified a row at a time (`FillSubBandCell`). The cumulative worldgen cost against the build before the cave biomes is in
plans/PERF.md (Reference, "Cave biomes"). Known gaps: hard vertical edges in rock where the stored column biome flips
(a chunk has no climate gradient per cell); cave size and
ore richness step hard at biome borders; the cave motes' particle colors are fixed per kind, not tinted per biome, and a
client's atmosphere lags one `PlayerStatus` after crossing a biome line. `CaveBiomeTests`, `CaveBiomeSpotTests` (prints a
spot per biome), `LayerBandTests.CaveBiomeBandsLieAboveTheBarrierInOrder`; `visual-examples/cave-biomes.json`
(`VOXEL_TIME=147`), which also films each sub-biome's mob idle in its own atmosphere.

**Each biome's own stone** (`WorldGen/Caves/BiomeStone.cs`, run in `Stage.CaveBiomes` right after the palette, its own
`BiomeStone.WriteBand` and `StampGateTests` row): a material-only pass, so cave shapes, ores and the cave atmosphere keep
reading the cave biome map. The echo leaves its cover (`CaveEchoCoverBlocks` plus jitter) plain, which used to leave a
taiga's shallow caves, cave mouths and ravine walls in plain stone; now every plain stone cell in the top
`BiomeStone.ShallowDepth` blocks of a frozen or taiga column takes the frozen echo's palette (frost stone, permafrost
floors) and of a desert column the desert echo's (sandstone; a bare Dynamic desert column, a wall, is left to the arid strata),
and every plain stone cell of a Charred column down to
`CaveEchoBottomY` becomes `charred_stone` (the province had no cave stone of its own). Only exact stone is rewritten,
like the palette.

**Cave shape and ores (CB-2)**, read from the same map: crystal cells open bigger cheese rooms, fungal cells wider spaghetti
tunnels and magma-touched cells both cheese and caverns (`CaveShape`, scaled per region by `NoiseCaves`' ninth channel), and a
worm node's radius is multiplied by its center's biome factor (`WormCarver.RadiusFactorAt`, exactly 1 above the sub band, so
worms, which rarely reach it, mostly keep their size); plain and frozen echo use regular carving; desert has separate elongated tunnels and pocket rooms; the jungle echo carves tubes only (`NoiseCaves.IsJungleTube`: the wide spaghetti pair at `JungleTunnelRadius`, the narrow pair unmasked at `JungleBranchRadius`, no cheese, pockets or caverns).

**Cave chambers** (`WorldGen/Chambers/`, tuning `ChamberConfig`, switch `ChamberCaves`, Dynamic only, its own
`Stage.Chambers` right before the noise caves) are the larger caves, built from signed distances instead of thresholded
noise. Sites sit on a jittered 3D grid (`ChamberSites`, `CellBlocks` across, `CellHeight` tall, salt 0x6C01 for the
candidate, 0x6C02 for the pair roll), more of them deeper (`ChanceShallow` to `ChanceDeep`); a candidate needs
`MinCover` of rock over it, stays `BarrierMargin` over the barrier, out of the volcano's owned boxes and the underground jungle,
and a site is built only when it joins at least one neighbor (`MayJoin`: within `LinkMaxReach` cells and `LinkMaxRise`
blocks, rock over the middle; joined by the pair roll under `LinkChance` or as either end's nearest, so the answer is
the same from both ends; the lower key owns the passage). Judging a site reads whole terrain columns, so `ChamberSites`
asks the hashes first: `Gather` passes over a cell whose rolls keep it clear of the box (`MayReach`, over the roomy
`MostBox` of `ChamberLayout` and `ChamberPassages`), and `AnyTouches` (what the railways' far outposts ask) builds a whole
site only where the themes' forms could decide it: the candidate's own rooms (`LeastBox`) with one neighbor it joins, or
one passage's two ends, answer the rest. A new
room part or passage kind must stay inside those boxes, or a chunk misses it. A room (`ChamberLayout`, salt 0x6C03) is a main dome
(`ChamberDome`: a half-ellipsoid with its own aspect, heading and lean over a tilted floor with scree at the wall foot,
its outline swollen into two to four lobes) plus up to `MaxSatellites` smaller domes on its rim with floors above or
below; great halls (`GreatHall*`) are rare and only deep. Passages (`ChamberPassages`, `ChamberPassage`) are an arch, a
slope, a squeeze or a drop (a level run from the higher room ending in a lip over the lower one, the roof staying high),
sometimes a second storey over the first that opens into both rooms as a balcony; every bore flares into a wide mouth at
each end, swells and pinches along its run (`PassageSwell`), bends in a bow and an S, and a long run opens into a small
node room on its way (`Node*`), so a hall leads through smaller rooms. Landforms (`ChamberTheme`, `ChamberFurnisher`,
`Forms/`) stand in the rooms and are kept: their cells go in a keep mask that `NoiseCaves` and `WormCarver` leave
alone. The field (`ChamberField`) smooth-mins the domes, shafts and passages (`Blend`), warps the point (`Warp*`, salts
0x6C10-0x6C12), adds wall and roof noise faded out over the floor (`Detail*`, 0x6C13) and a floor roll (`Roll*`,
0x6C14), all five channels on a stride-4 lattice; `ChamberCaves.Carve` evaluates the field exactly only in lattice cells
its surface can cross (`ChamberField.SureMargin`), and `CellAt` is its point twin by the same rule. In Dynamic worlds the
noise caves' caverns are off (they merged into one flat bowl on the barrier) and every noise cave fades out over
`CaveBarrierFadeTopY`..`CaveBarrierFadeBottomY` (`NoiseCaves.BarrierFade`, exactly 1 in Legacy).
Filmed in `visual-examples/cave-shapes.json`.

**Jungle shafts** (`WorldGen/Caves/JungleShafts.cs`, Dynamic only, its own `Stage.JungleShafts` right after the worm caves
with a `StampGateTests` row): at most one per `JungleShaftCellBlocks` cell, a hashed site kept with `JungleShaftChance` where
its column is dry jungle at least `JungleShaftMinGround` high and clear of `FeatureExclusion`. A round hole (radius
`JungleShaftMin/MaxRadius`, wobbling with height, drifting at most `JungleShaftDrift` blocks) drops 24-48 blocks from the
surface into a wider bell at its foot; its mouth (each column's own top cell) is capped by persistent `mahogany_leaves` on
`JungleShaftCoverShare` of its cells, with `jungle_vine` hanging under some of them. `CellAt` is the one per-cell rule the
stamp follows; the site cache is keyed by cell, seed and profile. Trees keep their trunks off a mouth
(`TreeGenerator.TryGetTree` asks `JungleShafts.IntersectsDisc`); the cave palette dresses the shaft walls below the echo
cover. `JungleShaftTests`; `visual-examples/jungle-caves.json` (mouth, down the shaft, its bell, a tube; `VOXEL_TIME=147`).

**Desert sinkholes** (`WorldGen/Caves/DesertSinkholes.cs`, tuning `WorldFeatureConfig.DesertSinkhole*`, Dynamic only, its own
`Stage.DesertSinkholes` right after the cave dressing, so the cave palette, the strata and the dressing never repaint its walls
or hang webs in its shaft). At most one per 256-block cell (`DesertSinkholeCellShift`, chance `DesertSinkholeChance`, salt
0x5E85), kept where the center and a ring round its mouth are dry desert within `DesertSinkholeMaxStep` of the center's ground,
clear of the `FeatureExclusion` footprints and any oasis disc. A near-round shaft (radius `DesertSinkholeMin/MaxRadius`, its
outline wobbling round the circle, narrowing by `DesertSinkholeNarrowing` as it falls) drops `DesertSinkholeMin/MaxDepth` rows
from a mouth that flares out by `DesertSinkholeFlare` over its top `DesertSinkholeFlareRows` rows, every column crumbling its
own way, into a domed cavern (`DesertSinkholeCavernRows` high, `DesertSinkholeCavernWiden` wider) with a sealed floor strewn
with sandstone pebbles, from which 2-3 tunnels lead off down into the rock. The walls are a `DesertSinkholeShell`-thick shell
of strata bands `DesertSinkholeBandRows` rows high (sandstone, ochre clay, red sandstone, cobbled sandstone, stonier with
depth), each band's face stepping in or out by up to `DesertSinkholeLedge`; a malachite stain runs down one side of its lower
half. `CellAt` is the one per-cell rule (Air, Wall, Firm, Solid): a wall band replaces only the desert's own rock and sand
(`IsHost`), so ores and the caves crossing it keep their cells, and the rim's `Firm` cells firm only loose ground overhanging
the cut, so the rim keeps its sand and no falling block hangs over the hole. The heightmap follows the hole:
`DesertSinkholes.LowerColumns`, the last step of `TerrainGenerator.Compute`, drops every column the hole opens to the sky to its
first closed row, so the sun lights the shaft to its floor; the verdict measures its ground on `WaterfallProbe` columns
(built without that step) and so never recurses. No tree or cactus is planted within `DesertSinkholeTreeMargin` of the mouth
(`DesertSinkholes.IsNear`, read by `TreeGenerator.SpeciesAt`). The far LOD and the map read the real blocks. Seed 1337's
nearest lie far from spawn ((1752, 2417) on bare desert rock, (2877, -2387) in sand). `DesertSinkholeTests`;
`visual-examples/desert-sinkholes.json` (`VOXEL_TIME=294`: the rims, down the shaft, its banded wall, the cavern, up the shaft).
The jungle echo has its own fog and ambient (`SkyConfig.CaveFogJungleEcho`/`CaveAmbientJungleEcho`), mist motes and Miner's
Chest table (`ruin_underground_jungle`). The four Y-band ores shift
their thresholds per cell by biome (`CaveRichness`: malachite richer in crystal, coal in fungal and desert echo caves but leaner
in the magma deep, hematite richer there, tin in both echoes), and three exclusive ores (`CaveOres`, seeds 183-185, its own
`Stage.CaveOres` right after `Tin` with a `CaveOres.WriteBand` and a `StampGateTests` row) grow only in plain stone of their own
biome below their highest y, before the palette pass, so they survive inside the magma deep's scorched hellrock. Biome borders
step the cave size and ore richness hard, like the palette. `CaveShapeTests`, `CaveOreRichnessTests`, `CaveOreTests`,
`LayerBandTests.EveryExclusiveCaveOreGrowsInsideItsBiomesReach`.

Issue #10 regular spaghetti uses a 0.13 noise radius (variation 0.02), patch tunnels 0.18, and Y scale 1.2 instead of 1.6. Wider cores and less vertical compression provide standing clearance; surface gates and hell remain separate. Newly generated chunks intentionally change for existing seeds; edited saved chunks keep their original snapshots.

Intermediate cave pockets use seed offset 187, wavelength 36 and Y scale 1.2. Their threshold falls smoothly 0.64 to 0.38 over cover 6..320; cheese falls 0.66 to 0.46 over 8..280. The surface fade completes at cover 6 (starts at 2), retaining a protected roof outside entrances. This adds rooms between tunnels and large caverns and increases openness with depth without changing the surface heightmap.

Frozen echo volumes (issue #10) also occupy overlapping 3D ellipsoids: deterministic 128-block sites rooted in Frozen or Taiga surface-biome samples from the shared climate classifier, horizontal radius 96, vertical radius 112, clipped above -400 and at least 8 blocks below each local surface. `CaveBiomes.EchoOf` owns the surface-to-echo policy for both the original point/map band and volume seeding. This widens the material laterally into nearby columns and vertically below the original echo line, including entirely uncarved rock. `CaveEchoVolumes` applies the same containment to `At` and `Fill`; the site cache includes the seed and holds only pure values. Original echo bands remain present.

Desert sandstone uses the same 3D echo-volume rule and dimensions as frozen stone (issue #10), seeded from desert surface-biome samples. Both maps cover uncarved stone below the old echo band and may spread laterally under a different surface biome. The point query and map use the same deterministic site priority even if volumes overlap.

DesertEcho uses its own carve: the existing two tunnel fields sampled with X scaled 0.28, radius 0.075 versus regular 0.13. PR13 comment345 broadens the bounded 96x64x96 pocket sites to horizontal radii 15..39, half-heights 8..24, and independently rotated aspect ratios 0.48..1. Each site retains its connected core and independently sized/rotated 3..5 lobes and floor/roof proportions. A bounded angular displacement (up to 3.5 blocks, with site-varying phase/amplitude and coherent height variation) adds inward rock shoulders and outward alcoves at smaller scales. It displaces rays of the connected outline, rather than subtracting independent noise holes, so rooms stay navigable. All lobe centers, radii and detail taper together at the floor/roof. The site margin reserves the complete displacement bound plus at least 3 blocks of ownership wall; no clipping plane makes the room outline. Point and bulk carving use exactly the same `InPocket` rule, including negative coordinates. Immutable geometry is cached by coordinates and seed; each thread also remembers the last site it read (a chunk lies inside one site cell, so a desert chunk's carve asks the shared cache once, PERF G19). Occupancy rises 0.35 to 0.8 with cover 20..320. Desert bypasses regular cheese/caverns; separate long narrow tunnels can connect rooms through substantial intervening rock. Salt 0x5E81, no additional noise seeds; Frozen/Taiga policies and hell are unchanged.

Historical issue #10 verification used `visual-examples/cave-revamp.json` (seed 1337, VOXEL_TIME=147). Its prefilled lava-bowl fixtures predate PR13 comment319; use the follow-up scenario below for current cave verification.

**Cave dressing** (`WorldGen/Caves/CaveDressing.cs`, `Stage.CaveDressing` after the cave palette and before the spider dens,
tuning `CaveLifeConfig`, Dynamic only, a `StampGateTests` row) scatters five things through the carved caves, each a hash of
the cell and the seed read against the chunk's own cells (a neighbor outside the chunk counts as closed, like
`CaveBiomes.RoleAt`, so a face lying on a chunk plane can be missed):
- **Cobwebs** (`blocks/nests/cobweb.json`, the dens' block) in cave corners: an air cell under a rock ceiling and against a wall, at
  least `WebMinDepth` under its column's top and never in the magma deep. A coarse `ValueLattice` (`WebClusterSpacing`)
  leaves most of the caves bare and webs the rest in batches (`CaveDressing.WebChanceAt`, up to `WebChance` of the corners).
- **Pots** (`clay_pot`, one in `UrnRate` a `clay_urn`; the breakables a blade swing shatters, see `cutBySwings` in
  `content-blocks-items.md`) on cave floors: an air cell over solid rock or soil, at least `PotMinDepth` under its
  column's top and never in the magma deep. A coarser `ValueLattice` of its own (`PotClusterSpacing`) gathers them in
  hoards (`CaveDressing.PotChanceAt`, up to `PotChance` of the floor cells against a wall, `PotOpenFloorShare` of that
  out in the open). A floor cell is tried before the ceiling rules, so a low gap holds a pot rather than a web.
- **Vines** (`jungle_vine`) under the ceilings within `VineMaxDepth` of the surface in the biomes that grow them
  (`BiomeTraits.HangsCaveVines`: forest, savanna, jungle; one ceiling cell in `VineRate`, a jungle's in `VineJungleRate`),
  1..`VineMaxLength` cells, each under a solid ceiling or the vine over it. Nothing hangs under tree wood.
- **Loam**: under grassy land (`BiomeTraits.GrassFilled`) the faces of the plain caves within `LoamDepth` (plus a per-column
  jitter) of the surface are dirt with mossy cobblestone accents, their floors grass (dirt under a pool) growing ferns, tall
  grass and now and then a glow fern, thick in lush pockets (`LushSpacing`). Faces only, like the jungle echo: the rock
  behind stays stone and ores are untouched. A side counts only where the open cell is itself underground, so a cliff or a
  ravine wall open to the sky keeps its stone. It is no `CaveBiome` (no fog, mob or chest tier of its own) on purpose: the
  echo cover is plain by rule, the enum rides the wire and indexes the chest tiers, and `CellRule` decides lattice cells
  exactly, so a shallow loam biome would have touched all four for a look that needs none of them.
- **Ice** (`blocks/soil/ice.json`): in regions of the FrozenEcho caves (`CaveDressing.InIceRegion`, `IceRegionSpacing`) the frost
  stone and permafrost that face the cave turn to ice, one cell deep (gathered before any is written, since ice does not
  occlude), and still water with air over it freezes over.

**Crates** (`WorldGen/Caves/CaveCrates.cs`, tuning `CrateConfig`, switch `Crates`, Dynamic only) are stood by a pass of
their own in the same stage, right after the dressing, so they take only cells it left open. Unlike a pot a crate is
**mined** (no `cutBySwings`: a punch or a blade's swing only chips it, an axe is quick, see "Crates" in
`content-blocks-items.md`), and each kind spills its own table: the `wooden_crate` (supplies), the `provision_crate`
(food), the `tool_crate` (fittings, now and then a tool) and the rare `reinforced_crate` (cast metal, sometimes gear).
A crate takes an air cell on rock or soil with air over it, against a wall, at least `CaveMinDepth` under its column's
top, never in the magma deep, a sea hollow or a volcano's dungeon, and only where it **leaves the way round it open**
(`CaveCrates.LeavesTheWayOpen`: of the eight cells round it, the ones a body can stand in that share a face with it form
one run, so a corridor one cell wide or a corner a body would cut through is refused). It never stands on a chunk's
border cells, whose neighbors the chunk cannot read. They are lone finds: `CaveChance` of the fitting cells, about one
crate to twenty pots, `OutpostNearBoost` times likelier in a chunk within `OutpostNearRadius` of an abandoned outpost's
center. Which crate it is follows the depth under the column's top and the cave biome (`CaveCrates.KindAt`: supplies
and provisions near the surface, tool and reinforced crates a growing share from `MidDepth` and `DeepDepth` down; the
fungal, jungle and frozen caves keep more provision crates, the desert's more plain crates, a crystal cave more banded ones).
One in `StackChance` carries a second crate where the cave is high enough, each is turned by its hash, and
`AjarChance` of those that can stand open have the lid askew (never the lower crate of a stack). The ore crates belong
to the outposts and mineshafts (see "Abandoned outposts" in `layers-and-structures.md`). `visual-examples/crates.json` (`VOXEL_TIME=1494`).

A lake plan's terrain probe skips the pass, like the other cave life.
`visual-examples/cave-dressing.json`
(`VOXEL_TIME=147`).

**Black-powder minerals** (tuning `Config/MineralConfig`, Dynamic only, switches `Saltpeter`, `Magnetite`, `Sulfur` for
`VOXEL_WORLDGEN_OFF`). `WorldGen/Caves/CaveMinerals` (`Stage.CaveMinerals`, right after the cave dressing, skipped by a lake
plan's probe and in a volcano dungeon's box): under the dry biomes (`CaveMinerals.IsDry`: desert, steppe, savanna) a cave face
of stone, sandstone or limestone at least `SaltpeterMinDepth` under its column top turns to `saltpeter_crust` inside a
value-lattice patch (`SaltpeterPatchAt`, spacing `SaltpeterPatchSpacing`), its edge frayed by a per-cell roll, so the crust lies
in patches several blocks wide on walls, floors and ceilings and most of a cave stays bare; and a floor air cell at least
`MagnetiteMinDepth` under the top becomes a `magnetite_pebble_pile` of 1 to `stackMax` (3) stones in lattice batches
(`MagnetiteChanceAt`). `WorldGen/Features/SulfurDeposits`: on a dry Charred column a 2D patch noise (offset 225) crusts the top
cell with `sulfur_block` and heaps a 1-2 cell mound over the strongest patches, on gentle ground only (no in-chunk neighbor top
more than 2 off), except within `SulfurLavaReach` of a lava pool, where the thresholds fall and a column outside every patch
still crusts by its own roll (`SulfurLavaRimChance`), so every pool's rim gathers some (`Stage.Sulfur`, after the lava); in hell
a hell-rock face beside air turns to sulfur inside a lattice pocket, more often near a layer's lava (inside the Vulcanite stage).
A hot spring's sulfur floor is the spring's own (see "Hot springs").

**The underground jungle** (`WorldGen/UnderJungle/`, tuning `UnderJungleConfig`, switch `UnderJungle`, Dynamic only, its own
`Stage.UnderJungle` after the desert sinkholes with a `StampGateTests` row): one big connected cavern land under most of
every jungle, between the regular caves and hell. In the order of progression it sits beside the sandworm. It took the
place of the old jungle groves (small forested caverns at the same depth), which are gone.
The jungle shrines lead down into it from the surface (see "Jungle shrines" in `layers-and-structures.md`).

- **Shape.** It is a floor and a roof over a plane, not a 3D noise, so a column (`LandColumn`) says everything about itself.
  `JungleHalls` puts one hall in each `CellSize` square whose center and rim are jungle (a hall that does not fit shrinks,
  then falls away), so the land ends in rock at the jungle's edge. A hall and each of its four neighbors are joined by a **way**
  (`JungleWay`), narrow, middling or broad by its hash and narrowest midway; pockets hang off the halls. Two warps bend
  every outline. `LandBuilder` works a column out: a dome of height over the outline, roof roughness and rock teeth, pillars
  (never on a trail), the floor.
- **Floor.** A slow swell (`FloorY`, `FloorSwell`) cut into terraces of `TerraceStep` blocks, joined by ramps, or by cliffs where a noise asks
  for them, with bumps, mounds, scree at the walls and stretches where a cave below may break through (`Burrowed`). The
  **trail** along a way's middle and on to both halls' centers is whole and gentle wherever the ground climbs, which is what
  makes every hall reachable on foot (`UnderJungleLandTests`).
- **Water** is written settled, so nothing wakes when a chunk loads. Rivers and pools stand at a height that changes only
  where the terrace does. `LandChunk` takes the look at each column's neighbors: a bank is raised beside water, and where a
  river meets a lower terrace it goes over as a thin lip on falling cells. `JungleFall` pours falls from a spring closed in the
  roof; they are rare (`FallChance`, about one hall in five has one) and mostly a single column, a broad one a landmark. `UnderJungleStamp` turns a cave's own fluid beside the opening to stone, so no lake drains into the land.
- **Ways in** are whatever meets it: noise caves, worm tunnels and cracks stay open into it (roughly one roof column in seven on
  seed 1337). It digs no entrance of its own.
- **Ground and plants** (`UnderJungleGround`): grass, `deep_moss`, mud and overgrown stone, `glow_moss` in the walls; ferns,
  `giant_leaf`, bushes, glow mushrooms, glow ferns and `lampbell`s, thick round water, pillars and in thickets
  (`LandColumn.Thicket`), thin in the plains; `jungle_vine`, `hanging_root` and glowing `lumen_cluster`s under the roof.
- **Tar and deep mud** (`UnderJungleMires`): at most one pit per chunk column (`MireChance`), read off its finished `LandChunk` and wholly inside
  it, `tar` in the open and `deep_mud` where the ground is wet and overgrown. Its patch is `MirePatch`'s, as the surface pits' are, on level,
  whole, dry ground off the trails (`LandColumn.OnTrail`), so none cuts a way between halls; `GroundDepth` is more than the deepest
  pit, so none opens into a cave. No tree or plant stands in one and `IsOpenFloor` is false there. On seed 1337 about one chunk column of open floor in ten has one.
- **Trees** (`UnderJungleTrees`): at most one large `duskfig` per `LargeTreeCell` square, only where its own rolled height fits
  under the roof, and small `jungle_tree`s per `SmallTreeCell` square, each grown by `TreeGrower` inside its square.
- **Fossils** (`FossilSites.StampJungle`): old bones in its floor and walls and by its tar pits, written before the trees (see "Fossils" above).
- **Light.** No light sources to speak of: the haze itself glows (`CaveClimate.Glow`, see "Cave biome atmosphere" in
  `rendering.md`), by `UnderJungleLand.EyeGlow`: dim in a hall, strong in a bright section (`BrightFrom`, where the clusters hang
  thick), none in a low pocket or a cave away from it. Its water gives off a blue-cyan light, brightest on the falls, and its grass,
  leaves and moss turn a muted blue-green, both by the eye's cave biome alone (same section).
- **Asking about it.** `UnderJungleLand` is the public, pure, thread-safe query: `Contains(x, y, z)`, `IsOpenFloor(x, z, headroom)`,
  `IsOpenGround(x, z, radius, headroom, slope)` (room for a big animal or a structure), `ColumnAt`, `TryFindNearest`.
  Structures that dig keep out of it through `ChamberClearance.Meets` and `OutpostSites.NearUnderJungle` (`MayTouch`).
- **Cave biome** `CaveBiome.UnderJungle`: the land and the rock within `BiomeReach` of it, one rule for the point query
  (`IsBiomeAt`) and the chunk map (`ExpandBiome`). It carries the fog, the motes, fireflies at any hour
  (`CritterSpawnRules.NightIn`), the jungle's Miner's Chest table and a little more gold (`GoldUnderJungleShift`; the desert's caves
  have `GoldDesertShift`).

**Cost.** About 5 ms of a chunk column's roughly 170 (`Stage.UnderJungle`; a whole column with the switch on and off: 173 and 165 ms).

`/locate underground_jungle`; `UnderJungleLandTests`; `visual-examples/underground-jungle.json` and `underground-jungle-set.json` (its
blocks on a flat world), both `VOXEL_TIME=147`.

Cave scenery requires solid support: neither glow mushrooms nor stalagmites stand on cave water or lava, and stalactites need solid ceilings. A drip meeting a fluid stops without adding a floating stalagmite. This keeps the new prefilled pond surfaces clear.

PR13 comment319 follow-up: `visual-examples/cave-comment319.json` (`VOXEL_TIME=147`, seed 1337) films floor-level and wide views of real shallow/deep lava pits, two separate irregular desert rooms, and a deep Taiga cave. `CaveShapeTests` checks outline asymmetry/variation, connected slices, ownership walls, negative chunk seams, query order and reseeding. Newly generated terrain changes; modified snapshots and save/wire formats remain unchanged.


PR13 comment345 verification: `visual-examples/cave-comment345.json` (seed1337, `VOXEL_TIME=147`) retains the original corridor context and films natural shallow/deep floor depressions, two different desert rooms and close wall views. The final `shallow_open` views give a clearer shallow boundary and floor context. Only lamps are scene edits. `CaveLavaLakeTests` checks bounded spill rejection, natural support, flat closure, depth-related budgets and negative cross-chunk point/stamp/state/concurrent agreement. Full-suite results and any unresolved failures are retained with task e78b2b13; no save/wire change.

## Landforms

What stands inside a cave chamber (`WorldGen/Chambers/Forms/`, tuning `ChamberFormConfig`). `ChamberThemes.Pick` gives a
room one theme, two from radius 12, three from 20, four from 30, and a pillar theme from 16 (`AlwaysPillarRadius`; pillars are placed
right after a sinkhole and inside `PillarOpenLaneShare` may stand on a passage's line). The **lead** theme is drawn
from the candidate's own hash by its cave biome's weights (`ChamberThemes.BiomeOf`: the sub-band biome, else the echo of
the surface: crystal favors spires and shards, fungal tables and terraces, the magma deep broken pillars, arches,
bridges and basalt columns, frozen curtains, desert stacks and breakdown) and never repeats a lead any fitting neighbor
cell would draw, so rooms side by side differ; the other themes come from the layout stream with the neighbors' leads
damped. A sinkhole is always placed first so later forms keep clear of the hole.

`ChamberFurnisher` (the seam with the chambers: `Place(theme)` then `Scree()`) runs each theme through a `FormRoom`:
the main dome's floor, its roof with the lean, and the floor still free. A spot is free only off every passage's lane
into the room (rebuilt with `ChamberPassages.Build` for every joined neighbor, owned or not, along its bent centerline),
off one or two clear patches a big room keeps, off shafts and lower satellite floors, and off forms already standing.
Each theme works round its own focus (golden-angle headings), so a big room reads as parts; a room from radius 18
gets a spire pair or a heap in any quarter left bare. One class per form, each with its own placer:
`PillarForm` (`PillarSpec`: waist 1.5-6 as a share of the span, trumpet flares and aprons, 3D noise, flutes, twist,
twin stems, lean, broken stump and tooth with rubble; rows/naves, rings, a great pillar with satellites, scatters),
`SpireForm` (stalagmite and stalactite clusters of every height, pairs about to meet), `ShardForm` (hex prism druses),
`OrganPipeForm` (stepped basalt columns, standing or hanging), `PendantForm` (a `FloatingRock` hung on a neck),
`TableRockForm` (mesas, capped hoodoos, or a `HeldSlabForm`), `HillForm` (hill on a hill, heaps, scree), `TerraceForm`
(rimstone flights toward the wall, off the lanes), `CurtainForm` (parallel folded sheets, frayed hems), `LedgeForm`
(wall shelves narrowing back into the wall), `BridgeForm` (wall to wall with buried ends, or flush across a shaft),
`ArchForm` (`ArchRib`: free, in step, or buttressing the wall), `StackForm` (`LayeredRock` buttes, hoodoos,
top-heavy stacks), `BoulderForm` (breakdown heaps of `TiltedSlab`s in two tiers) and `SinkholeDrop` (a shaft or a rift
of shafts to a lower room). Every form is rooted (it runs on into floor, roof or wall), keeps tips at least a cell
thick and leaves `MinHeadroom` under anything hanging; `ChamberLandformTests` holds the rules.

### Neighbors (what reads the chamber caves)

Everything that carves, fills, probes or spawns in caves reads the chamber caves on its own side. The sea fill keeps a
chamber dry and plugs the flooded cells beside it (`Water/ChamberSeaSeal`, see "Water" in `architecture-and-worldgen.md`);
the cave lava lakes search the rooms' floors first and never cover a passage (`Caves/ChamberFloors`); the sealed
underground rooms and waystone crypts, the buried dungeons, the spider dens and the outpost halls try other depths of their
own column until none of their box meets a chamber (`Caves/ChamberClearance`, sections in `layers-and-structures.md`), so a
site no chamber meets keeps exactly its old depth and a world without chambers keeps every site. Unchanged by design: the
outposts' bridges, the railways' trestles and the lava lakes plan from finished terrain (`CaveTerrainProbe`), so they see a
chamber like any cave; the ores, the cave biome map, the eye probe, the echo volumes and the crates read cells or positions
only. Rule tests: `Tests/WorldGen/Chambers/ChamberNeighborTests`.
