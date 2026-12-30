# Biome generation: handoff map and remaining work

> Guide: plans/README.md

## Status

Tests cited by name here may be gone: the 2026-12-27 test cleanup kept only what a bug would really hurt
(`git log -S <name> -- OpenGLTest.Tests` finds a removed one).

Audience: another model that will modify biome generation. The Reference section documents what
exists **today**: where each rule lives, every tuning constant, what depends on it, and the traps.
Paths are relative to the repo root; code is under `OpenGLTest/src/`. Read `docs/agents/biomes.md` ("Biomes",
"Code organization") for the standing rules, and the `biome-worldgen` skill
(`.claude/skills/biome-worldgen/SKILL.md`) for the principles, the new-biome checklist and the
seed-offset and tuning traps before any change here.

Done: the semi-dry ramp, Steppe and Savanna; a domain-warped climate sample; a permafrost tundra with
dead shrubs; a ragged pack-ice edge; the terrain-shape phases A to D
(relief highlands and ranges, massifs and lone peaks, islands and archipelagos, great lakes) and
phase E's great-lake river ramps and outflows, and the Dynamic lowland tablelands (badlands in the
desert). Each is documented where it lives: §4 (the island
fold), §6 (each mechanism), §7 (constants), §9 (invariants 11-18, 21 the winding lakes), §10 (tests), §11 (limits). Their
perf numbers are in `PERF.md`, their shots in `visual-examples/terrain-shape.json`. Also done: the
cave biomes, a 3D cave biome field under the surface biomes (§12), and the Dynamic sea floor's
habitats (coral reefs with coral mounds, sea moss meadows, glowing deep plains), documented under
"Ocean habitats" in `docs/agents/biomes.md` with their constants in `WorldFeatureConfig`.
Also done: the temperate uplands (double hills and earth pillars, `WorldGen/Uplands/`, §6 step 1 and 5,
invariant 20).
Also done: irregular rivers (width, pools, meanders, braids) and the winding lakes (`WorldGen/Water/`,
§6 Water, invariant 21).
Also done: river mouths, every river that reaches a coast cut through the beach into the sea (§6 Water, invariant 25).
Also done: the rock-sided land: lifted land (§6 step 2b) and the karst islets (§6 step 5, invariant 22).
Also done: the desert rock formations (buttes, slender and great arches, wave rock, cave rocks; `WorldGen/DesertRocks/`,
documented under "Desert rock formations" in `docs/agents/biomes.md`, §11).
Also done: the frozen wasteland's own land shape, rough cracked plains, spiky ranges and blocky massifs
(`WorldGen/Frost/`, §6 step 1c, invariant 23).
Also done: the wild massifs, biome-independent horn massifs with saddle tarns (§6 "Wild massifs", invariant 24).
Also done: the lifted land's battered walls, a 0-4 block sloped rock face varying along each wall (§6 step 2b).
Also done: the mega arches' per-site variety (any heading, wandering legs of uneven thickness and spacing, a stepped
and sloping deck, per-span rise and soffit, five top profiles, a spire leg at either end) and their vines on mild, moist
sites (documented under "Mega arches" in `docs/agents/biomes.md`, §11).
Also done: the craggy ranges, the common mountains with ledge paths and hollows, and the foot shelves round them (§6
"Craggy ranges", invariant 26).
Also done: the great ranges, twice as high and through the clouds, and the mountain trails, carved and extruding (§6
"Trailed ranges", invariant 27).
Also done: the mountain passages, wide open ways through a mountain at the level of the land outside (`WorldGen/Passages/`,
documented under "Mountain passages" in `docs/agents/biomes.md`, invariant 28).
Last updated 2026-12-30.

## In progress

Nothing.

## Open

### Terrain features (asked for 2026-12-30, from reference screenshots)

All four are Dynamic only and pure functions of position and seed, and must show in the far LOD and on the map.

- [ ] **`TF-1` Wheat fields** - P2, S-M. Broad, near-solid golden fields of wild wheat on flat open grassland, tens of blocks
  across and reaching to the foot of the hills. Mostly wheat, broken by patches of a second, deeper yellow plant and by green
  tall grass, with ragged edges that thin out into the grass. Today's `wild_wheat` only grows in small clumps on the steppe;
  those stay. Settle first: whether a whole field of wheat this easy to gather makes farming pointless (a low drop chance is
  one answer), and how a field reads in the far LOD, where single plants are not drawn.
  **Hook:** a field mask beside `WildCropGenerator` (biome and flatness gates, the `wild_wheat` block), before the flowers and
  foliage.
- [ ] **`TF-2` Giant leaning rocks** - P2, M. Huge single chunks of bare gray rock standing alone on flat plains, seen from far
  away: a wedge like a shark fin, its back a long, even ramp from the ground up to a sharp tip, its front steep and
  overhanging its own foot. Faces stepped in tall vertical columns, with patches of cobble. One large rock, often with a
  smaller one near it leaning the same way. Far bigger than the big boulders and hill outcrops, and unlike the monoliths
  (upright, bedded towers) and spires (grassy horns) in outline. Goes well with `TF-1`: a field should run right up to one.
  **Hook:** a site grid like `MonolithSites` and a wedge `ISolidShape` in `WorldGen/Shapes/`, or a new monolith kind if the
  site rules fit.
- [ ] **`TF-3` Cliff prows** - P2, M-L. Large rock extensions growing out of a mountain or cliff: the grassy top runs on nearly
  level, far out past the wall, and narrows to a blunt tip over the valley or a lake, while the underside sweeps back down to
  the cliff foot in one long curve, leaving a deep shaded hollow you can stand under. It must read as part of the mountain,
  the same rock and the same turf with no seam at the root. The anomalies' giant overhangs are the small cousin (a plate 24-40
  long and 4-7 thick stuck in a hill); a prow is several times that and thick at the root.
  **Hook:** a band pass in `TerrainGenerator.Compute` like `CraggyHollows`, sited on the steep walls of `CraggyRanges`,
  `TrailRanges`, `WildMassifs` and `LiftedLand`; site verdicts must not read a height with their own term in it.
- [ ] **`TF-4` River passages** - P3, L. The dry mountain passages are built (`WorldGen/Passages/`); this is their second kind: a
  river running along one side of the floor with a grassy bank beside it, daylight at both ends.
  **Blocker:** there is no rock over a river to cut. Every range's one gate (`WaterBodies.RiverClearance` in `CraggyRanges`)
  and the river valley term (`WaterBodies.WithRiverValley`) take the land down to the floodplain across the channel, so a
  crossing is an open gap before a passage is looked for. It needs either a gate that a chosen crossing holds back (the site
  must then be known before the land height, while today's verdict reads the finished land) or a roof added over the channel
  as a form of its own, like the mega arches' decks, joined to the walls on both sides.

## Reference

### 1. The model in one paragraph

Biome is a **pure function of world (x, z) and the seed**. Three low-frequency OpenSimplex2 noises
(continentalness, temperature, humidity) are each pushed through smoothstep "ramps" into 0..1
weights. Ocean = low continentalness. On land, temperature (three bands: cold / temperate / warm) and
humidity (three bands: dry / semi-dry / wet) form a 3x3 grid:

|               | wet    | semi-dry | dry    |
|---------------|--------|----------|--------|
| **cold**      | Taiga  | Taiga    | Frozen |
| **temperate** | Forest | Steppe   | Steppe |
| **warm**      | Forest | Savanna  | Desert |

Seven `Biome` values: `Forest, Desert, Ocean, Taiga, Frozen, Steppe, Savanna` (`WorldGen/Biome.cs`,
ordinals 0..6, appended, never reordered). Forest needs wet air, so the dry axis reads
desert -> steppe -> tundra (Frozen) and the warm row forest -> savanna -> desert: **no strip of forest
ever separates sand from snow**. Everything is a smooth weight first and only classified at the end,
so heights blend across borders (slopes, never cliffs). Temperature and humidity are sampled at a
**domain-warped** position (one shared low-frequency warp, exactly zero at the origin), so the
climate borders bend and wander instead of tracing the smooth contours of the raw noises.

---------------------------------------------------------------------------------------------------

### 2. Files

| File | Role |
|---|---|
| `WorldGen/BiomeClassifier.cs` | **The core.** `SampleClimate` (the only reader of the temperature and humidity noises and of the climate warp), `BiomeWeights` (two-out and three-out), `Classify`, `ColdOf`, `WarmOf`, `DryOf`, `SemiDryOf`, `WetnessOf`, `ColdWeight`, `WarmWeight`, `DitherBiome`. |
| `WorldGen/BiomeTraits.cs` | Shared yes/no biome rules: `ShowsBareRock`, `RimsWaterWithSand` (near fill). |
| `WorldGen/TerrainNoise.cs` | Every noise instance; `Reseed()` builds them from `WorldSeed`. `MakeNoise(seedOffset, freq, octaves)`. |
| `Config/WorldGenerationConfig.cs` | All constants (continent/temperature/humidity ramps, ocean, desert, dither, water, snow, relief highlands, mountain ranges, massifs and lone peaks, the relief ceiling, islands and archipelagos, great lakes, openness, dry hills). |
| `WorldGen/TerrainGenerator.cs` | `Compute(chunkX, chunkZ)` builds a `ColumnData`; `LandHeight` blends per-biome height profiles and adds the relief layer's terms and the hashed peaks (through the private `LandHeightCore`); `ReliefLandHeight` (no hashed peaks) and `PreFeatureLandHeight` (massifs, no lone peaks), the profiles the site tests read, and their static `Func` fields `LandHeightAt`/`ReliefHeightAt`/`PreFeatureHeightAt`; `Climate(x,z,out warmth01,out wetness01)`; public forwarders (`BiomeAt`, `BiomeWeights`, `ColdWeight`, `WarmWeight`); `PermafrostBlock`, the Frozen top and soil. |
| `WorldGen/TerrainRelief.cs` | The relief layer (§6): `SpawnClear`, `HighlandWeight` (the only reader of `ReliefNoise`), `HighlandLift`, `HillGain`, `MountainHeight(x, z, highland)` and the range field (`RangeLattice`, `RangeShape`/`RangeShapeAt`, `RangeBlend`, `RangeDirection`, `CellShape`). |
| `WorldGen/TerrainSites.cs`, `TerrainSite.cs` | The shared hashed-site helper (§6): `CellRange`, `TryRoll`, `Wobble`/`InwardWobble`, `RimPoint`/`RimRange`, `YieldsToNeighbor`; `TerrainSite` is one accepted site (`default` = none). Lakes, massifs and lone peaks use it. |
| `WorldGen/TerrainPeaks.cs` | The hashed peaks (§6): `MassifHeight`/`WithMassif`, `LonePeakHeight`/`WithLonePeak`, `SoftCeiling`, the cached verdicts `MassifSiteAt`/`PeakSiteAt` (built by `BuildMassifSite`/`BuildPeakSite`, accepted all-or-nothing on the pre-island ocean weight; an island site, `TerrainSite.OnIsland`, is scaled by the island land weight), `ResetCaches` (from `WorldSeed.Apply`). |
| `WorldGen/TerrainIslands.cs` | The island term (§4, §6): `LandWeight` (the only reader of `IslandNoise`/`IslandSmallNoise`; also the Dynamic rise budget), `Offshore` (the near-shore fade), `IslandProfile` (the Dynamic island land profile `LandHeightCore` applies), the stateless hashed archipelago footprints `TryGetArchipelago`/`FootprintWeight`/`ArchipelagoWeight` and the shared ellipse cull `TryGetFootprint`. No cache. |
| `WorldGen/Ocean/ArchipelagoShelf.cs` | The Dynamic archipelago shelf (§6): `Lift` (the floor lifted to wadeable water under each archipelago ellipse, never past the top), `Weight`, `TopAt`, `PastRim`. Stateless. |
| `WorldGen/ColumnData.cs` | Per-chunk-column arrays incl. `Biomes[]`, `CornerWarmth`, `CornerWetness`. |
| `Chunks/ColumnCache.cs` | Column cache + `GenerateColumn` (surface/soil block per biome). |
| `WorldGen/WaterBodies.cs` | Lakes/rivers/sea level; which biomes may hold surface water. Lake candidates roll, wobble and sample their rim through `TerrainSites`. `SampleSurfaceWater` is the one place ponds, rivers and great lakes compose (`WaterLevelAt`, `SurfaceWaterWeight`, `Compute`). |
| `WorldGen/Water/` | Dynamic big water: `BigRivers` (the river grade and the widths and bed it scales), `RiverShape` (width, pools, second meander, braids along every river), `WindingLakes`/`WindingLakeSite`/`WindingLakeReach` (the winding lakes and their land-height carve, salt `WIND`), `LakeIslands` (pond islands), `WaterfallSites`/`WaterfallSite`/`WaterfallProbe` (the cached fall verdict over real columns and its `ShapeColumn` hook in `Compute`), `WaterfallStamp` (`Stage.Waterfalls`). Tuning in `Config/BigWaterConfig.cs`; salt `FALL` for the fall cells. |
| `WorldGen/GreatLakes.cs`, `GreatLakeSite.cs`, `GreatLakeLobe.cs` | The great-lake tier (§6): the cached verdict `SiteAt` (built by `BuildSite`), the per-column `Sample` (bowl weight, surface, floor, ravine guard, river level, river bank, outflow weight), `RiverLevelAt` (the river ramp), `RampRiverBeside` (the bank-raise support test), `RiverShare`, `NearAnyFootprint` (the pond yield), `ResetCaches` (from `WorldSeed.Apply`); `GreatLakeSite` is one cell's verdict (`default` = none) with its ramp length and outflow channel, `GreatLakeLobe` one disc of its outline or its island. |
| `WorldGen/Features/SnowGenerator.cs` | Snow, ice, `ColdWeightAt` (cold + altitude), `IsFrozenWater` (the pack-ice rule), `SurfaceFreezes` (which water freezes and whether its ice wears snow), `SnowsOnSeaIce`. |
| `WorldGen/Features/*`, `WorldGen/Features/Underground/*` | Per-biome vegetation/scenery (see §8). |
| `Simulation/MobSpawner.cs` | `SpawnsMobs(biome)`: which biomes ring-spawn mobs. |
| `assets/data/trees/*.json` | `worldgen.biomes` per tree species. |
| `Effects/Climate/BiomeTint.cs`, `EyeClimate.cs` | Grass/foliage color from climate (not from `Biome`). |
| `Effects/Post/BiomeGrade.cs` | Post-process color grade from climate. |
| `OpenGLTest.Tests/WorldGen/BiomeTests.cs` | The rule tests (see §10). |
| `OpenGLTest.Tests/WorldGen/BiomeClimateTests.cs` | The climate-sample rules: one warped sample behind every reader, the warp's stretch bound (§10). |
| `OpenGLTest.Tests/WorldGen/BiomeCoastWarpTests.cs` | The Dynamic coast-warp rules: bounded shift, spawn and Legacy identity, climate untouched, a more ragged coast (§10). |
| `WorldGen/Caves/*` | The cave biomes (§12): the field and its point query (`CaveBiomes`, `CaveBiome`, `CaveCellRole`), the per-chunk map (`CaveBiomeMap`), the palettes (`CaveBiomePalette`), the cave shape (`CaveShape`), the ore richness (`CaveRichness`), the exclusive ores (`CaveOres`) and the eye's biome probe (`EyeCaveBiomeProbe`). |

---------------------------------------------------------------------------------------------------

### 3. The noises (`TerrainNoise.Reseed`)

All built by `MakeNoise(seedOffset, frequency, octaves)`: OpenSimplex2, seed = `WorldSeed.Value + offset`,
FBm when `octaves > 1`. Output is roughly [-1, 1] (single octave spans the full range; FBm is scaled
down, which matters for ramp thresholds).

| Noise | Seed offset | Frequency (wavelength) | Octaves | Used for |
|---|---|---|---|---|
| `ContinentNoise` | 70 | 1/2800 | 2 | ocean vs land |
| `TemperatureNoise` | 71 | 1/5500 | **1** | cold/warm ramps |
| `HumidityNoise` | 88 | 1/1700 | 2 | dry and semi-dry ramps |
| `ClimateWarp` | 151 | 1/1400 | 1 (warp) | displaces the temperature and humidity sample position |
| `CoastWarp` | 240 | 1/200 | 2 (progressive warp) | Dynamic only (null in Legacy): displaces the continent sample position (`BiomeClassifier.CoastWarped` only) |
| `CoastShores` shore / jitter / cliff height | 271 / 272 / 273 | 1/260, 1/9, 1/40 | 2 / 1 / 1 | Dynamic only: which shore kind a stretch of coast wears, ragged kind borders and cliff edge, cliff top height |
| `CoastFeatures` region | 274 | 1/700 | 1 | Dynamic only: which stretches of coast carry offshore features (hash salts 0xC0A4..0xC0A8) |
| `BiomeDitherNoise` | 89 | 1/28 | 1 | ragged desert material line |
| `OpennessNoise` | 86 | 1/900 | 2 | forest woodland vs open (trees + hill flattening) |
| `PackIceNoise` | 152 | 1/36 | 2 | floes vs open leads in the pack-ice band (`SnowGenerator.IsFrozenWater` only) |
| `ReliefNoise` | 153 | 1/5000 | 2 | the highland weight (`TerrainRelief.HighlandWeight` only) |
| `MountainSpineNoise` | 154 | 1/1400 | 1 | the spine a mountain range's ridges ride (`TerrainRelief.CellShape`) |
| `MountainRangeCellWarp` | 155 | 1/3000 | 1 (warp) | jitters only the range-cell lookup (`TerrainRelief.RangeLattice`) |
| `IslandNoise` | 159 | 1/1200 | 2 | large islands (`TerrainIslands.LandWeight` only) |
| `IslandSmallNoise` | 160 | 1/420 | 2 | small islands, eased in by the archipelago footprints (`TerrainIslands.LandWeight` only) |
| `GreatLakeShapeNoise` | 161 | 1/120 | 2 | pulls a great-lake lobe's outline inward into bays (`GreatLakes.Sample` only) |
| `VolcanicProvinceNoise` | 199 | 1/9000 | 1 | Dynamic Charred province, distinct from warped temperature/humidity |
| `BigRiverMask` | 311 | 1/1100 | 2 | Dynamic big-river grade of the river band (`BigRivers.Grade` only) |
| `RiverWidthNoise`, `RiverPoolNoise`, `RiverMeanderWarp`, `RiverMeanderMask`, `RiverBraidNoise` | 571..575 | 1/190, 1/85, 1/95 (warp, amplitude 24), 1/900, 1/34 | 1 | Dynamic irregular rivers (`RiverShape` only) |
| `WindingLakeWidthNoise`, `WindingLakeBayNoise`, `WindingLakeIsletNoise` | 576..578 | 1/170, 1/70, 1/48 | 1, 2, 1 | Dynamic winding lakes (`WindingLakes` only) |
| `DesertLifeNoise` | 613 | 1/520 | 2 | Dynamic desert life zones (`Desert/DesertZones`): dead sand vs plain vs lively, red ground, ridge fade |
| `FrostTerrain` noises | 881..889 | 1/670 (zones), 1/56, 1/29, 1/161..1/32 (spikes), 1/83, 1/222, 1/133 | 1..2 | Dynamic frozen wasteland only (zones, plains swell, heave ridges, three spike octaves, spike warp, envelope, massif lump); block salt `FROB` |
| `FrostCracks` noises | 890..893 | 1/17 (warp), 1/56 (mask), 1/33 (depth, width) | 1 | Dynamic frozen plains' cracks only; cell salts `FRCR`, `FRBR`, width jitter `FRJT` |
| `ScorchRelief` noises | 401..410 | 1/52..1/400 | 1..2 | Dynamic shattered scorchlands only (fissures coarse and fine, their warp, plateau tilt, ridges, dunes, scars and their mask, fissure lava); district salt `SCHD`, crater, sinkhole and form salts in `ScorchCraters`/`ScorchSinkholes`/`ScorchForms` |

The range ridge itself is the older `MountainNoise` (3 octaves at `MountainFrequency`) under
`MountainWarp`, gated by `MountainMask` (offset 84); those keep their offsets and frequencies.

**Trap:** `SnowGenerator.DriftNoise` also uses seed offset **89** (`TerrainGenerator.MakeNoise(89, ...)`),
the same as `BiomeDitherNoise`. Different frequencies, so not identical fields, but the same seed base.
Do not "fix" it without knowing it re-lays snow drift (or dither); it is not a bug today.

`ClimateWarp` is not a value noise but an OpenSimplex2 **domain warp** (`MakeWarp`, like `HillWarp`,
`RiverWarp` and the rest): `ClimateWarp.DomainWarp(ref x, ref z)` moves a position. One warp is shared
by both climate channels, so a border bends the same way in temperature and humidity, and it is read
only inside `SampleClimate`. Its amplitude constant is FastNoiseLite's `SetDomainWarpAmp` value, not
blocks: the peak displacement in blocks grows linearly with it but stays well under it. Offset 151 is
clear of every other channel (this class uses at most 90 besides it and `PackIceNoise`'s 152, the
feature generators and caves at most 142). `PackIceNoise` (152) is not a climate channel: it never
moves a biome border, it only decides ice versus open water inside the pack-ice band (§6).

**Trap:** OpenSimplex is exactly 0 at the lattice origin whatever the seed, so the origin's raw
temperature and humidity are both 0. The semi-dry ramp's midpoint sits just below 0 so the origin
stays Forest (`BiomeTests.OriginColumnIsForest`). The climate warp keeps that: its displacement at the
origin is exactly zero too (`TheWarpStretchesTheClimateBoundedly` asserts it), so the origin samples
the raw noises at (0, 0). A change that moves the origin's sample position, or a semi-dry ramp whose
midpoint reaches 0, breaks the test, which should then be relaxed to its real rule ("the origin is a
land biome that spawns mobs"), never tuned toward one seed.

Changing any frequency, octave count, warp amplitude or seed offset **re-lays the whole world** for
existing seeds. Temperature was deliberately made single-octave (the extra octave steepened the
gradient and squeezed the temperate band between snow and sand), which also set the share of the world
that is cold, and its frequency was lowered from 1/4500 to 1/5500 with phase 2 to leave the warp room
inside the desert/snow separation (§9).

---------------------------------------------------------------------------------------------------

### 4. Weight pipeline (`BiomeClassifier.BiomeWeights`)

Notation: `smooth(a, b, v)` = smoothstep 0 at `v<=a`, 1 at `v>=b`.

```
(cx, cz)    = CoastWarped(x, z)                          // Dynamic: CoastWarp.DomainWarp, scaled by DynamicSpawnClear; Legacy: (x, z)
continent   = ContinentNoise(cx, cz)
pre         = 1 - smooth(ContinentOceanStart=-0.30, ContinentOceanEnd=-0.04, continent)   // PreIslandOceanWeight, 1 = deep ocean
island      = TerrainIslands.LandWeight(x, z, pre)        // exactly 0 when pre <= OceanShoreWeight or SpawnClear == 0
ocean       = island > 0 ? pre * (1 - island) : pre       // the folded weight every consumer reads
                                                           // (the rest is WeightsForOcean(x, z, ocean, ...))

SampleClimate(x, z, out t, out h)       // the only reader of TemperatureNoise / HumidityNoise / ClimateWarp:
                                        //   (wx, wz) = ClimateWarp.DomainWarp(x, z); t = Temperature(wx, wz); h = Humidity(wx, wz)
cold        = 1 - smooth(TemperatureColdStart=-0.35, TemperatureColdEnd=-0.05, t)          // ColdOf
warm        =     smooth(TemperatureWarmStart=+0.05, TemperatureWarmEnd=+0.35,  t)          // WarmOf
dry         = 1 - smooth(HumidityDryStart=-0.35,     HumidityDryEnd=-0.05,      h)          // DryOf
semiDry     = 1 - smooth(HumiditySemiDryStart=-0.05, HumiditySemiDryEnd=+0.03,  h)          // SemiDryOf

desertWeight = min(warm, dry) * (1 - ocean)          // drives dune height blend, water fade, dither
aridWeight   = semiDry * (1 - ocean)                 // flattens dry and semi-dry land into plains

Classify(ocean, cold, warm, dry, semiDry):
  ocean >= OceanShoreWeight (0.35)            -> Ocean
  else cold >= ColdBiomeMinCold (0.70)        -> dry >= 0.5 ? Frozen : Taiga
  else warm >= 0.5                            -> dry >= 0.5 ? Desert : semiDry >= 0.5 ? Savanna : Forest
  else                                        -> (semiDry >= 0.5 || dry >= 0.5) ? Steppe : Forest
```

Ordering matters: ocean beats everything, then the cold biomes, then the warm row, else the temperate
row. Desert is still exactly `min(warm, dry) >= 0.5`.

**The island fold (phase C).** `BiomeWeights` is three steps: `PreIslandOceanWeight` (the old
ocean expression, verbatim), `TerrainIslands.LandWeight` of it, and `WeightsForOcean` (the climate,
the desert and arid weights and `Classify`, verbatim) over the folded weight. The first two are
`FoldedOceanWeight`, which reads the continent once (`ContinentAt`) for both the pre-island weight and
the island's offshore fade, and also hands `LandHeightCore` the pre-island weight, the island weight and
its rise budget (§6). `LandWeight` returns
0 before any noise read or hash when `pre <= OceanShoreWeight`, then 0 when `TerrainRelief.SpawnClear`
is 0; otherwise it is `min(1, max(large, small) * smooth(OceanShoreWeight, 1, pre) * clear)`, where
`large = smooth(IslandLargeStart, IslandLargeEnd, IslandNoise) * IslandLargeGain` and
`small = smooth(IslandSmallStart - drop, IslandSmallEnd - drop, IslandSmallNoise) *
lerp(IslandSmallGain, ArchipelagoSmallGain, a)` with `drop = ArchipelagoThresholdDrop * a` and `a` the
archipelago weight (`ArchipelagoWeight`: the max over the reaching cells of one hashed elongated
ellipse per `ArchipelagoCellBlocks` cell, 1 over its `ArchipelagoCoreShare` core, easing to 0 at its
rim). In Dynamic both channels' `Start`/`End` are raised by `IslandShoreThresholdLift * (1 - offshore)`
with `offshore = smooth(ContinentOceanStart, ContinentOceanStart - IslandOffshoreSpan, continent)`, so
islands thin out toward the full-ocean line (Legacy adds an exact 0). The multiply happens only when
the island weight is above 0, so land, the coast band and the spawn keep their bits. Every consumer of the ocean weight (the classification, the desert and arid
weights, the ocean lerp and shore clamp, the ravine and entrance fades, water bodies, sea stacks,
trees, mob spawns) sees the one folded weight with no edit of its own, so island land is
ordinary land of its climate biome. `ContinentNoise` is unchanged and `SampleClimate` is not warped
by it.

**Great lakes (phase D) only read the pipeline.** A great lake never changes any weight: its
verdict reads the folded ocean weight, the desert weight (through `SurfaceWaterGate`) and the biome
of every rim and interior sample (`LandHeight`'s outs), and refuses a site that touches any ocean or
desert weight or a biome that holds no surface water (§6). A great lake therefore never meets the
sea or the desert line and never moves a biome border.

The warp sits inside `SampleClimate`, before every reader: `BiomeWeights`, `ColdWeight` (so the snow
and ice lines through `SnowGenerator.ColdWeightAt`), `WarmWeight`, `DitherBiome`'s binding-ramp label,
`HotSpringGenerator` and `Climate` (§5) all see the same warped sample. The climate warp never touches
continentalness. The coast warp is a separate, smaller warp of the continent sample alone
(`BiomeClassifier.CoastWarped`, called only by `PreIslandOceanWeight`, the one reader of
`ContinentNoise`): Dynamic only, two progressive OpenSimplex2 octaves (1/200 and 1/100) with a peak shift
of about 63 blocks (`CoastWarpMaxShiftBlocks` 72 bounds it), faded to exactly zero inside
`DynamicReliefSpawnClear*`. It bends coasts into bays and headlands and folds the odd one into a narrow
inlet, a lagoon or a sea stack. Climate, the island noises, the relief and every other channel read the
unwarped (x, z); every reader of the ocean weight (land height, the ocean biome and water, the island
gate, massif, lone-peak and volcano site acceptance, the stored biome and heights the minimap and [M] map
draw, the far LOD's real blocks) goes through `PreIslandOceanWeight`, so they all see one coast.

Key structural facts:

* **Three temperature bands on raw noise `t`:** cold ramp `[-0.35, -0.05]`, temperate gap
  `(-0.05, +0.05)` and beyond (warm ramp starts at +0.05), warm ramp `[+0.05, +0.35]`. The ramps must
  not overlap (test `TemperatureRampsAreExclusiveWithATemperateBandBetween`).
* **Three humidity bands on raw noise `h`:** the dry ramp `[-0.35, -0.05]` and the semi-dry ramp
  `[-0.05, +0.03]`, wholly on its wet side. They are exclusive (test `HumidityRampsAreExclusive`), so
  `semiDry` is 1 wherever any dryness is. Bands: dry = `dry >= 0.5`; semi-dry = `dry < 0.5` and
  `semiDry >= 0.5`; wet = the rest. The semi-dry ramp is narrow (0.08 of noise space, max smoothstep
  slope 1.5/0.08 = 18.75 per unit humidity); `AridWeightIsSmooth` bounds the arid weight's per-block
  step by that slope (a product-rule bound with the measured ocean change).
* Taiga/Frozen need `cold >= 0.70`, i.e. firmly cold, not just on the ramp. Desert and Savanna need
  `warm >= 0.5` (ramp midpoint, `t ~ 0.20`); Desert also `dry >= 0.5` (`h ~ -0.20`).
* Everything between the cold line and the warm midpoint is **Forest (wet) or Steppe (semi-dry,
  dry)** by construction. That is what keeps dunes from touching snow, and what makes the dry corridor
  between them steppe instead of forest. The test `DesertAndSnowAreNeverNearAndTheDryCorridorIsSteppeOrTundra`
  pins a minimum distance (the full-detail load radius, `ChunkRadius * 16`) between "would be desert
  if fully dry" and any snow, and asserts every dry land column classifies Desert, Steppe or Frozen.
  `TheDryAxisNeverClassifiesForest` locks the grid over a lattice of (t, h).
  **To widen the temperate band: raise both `TemperatureWarm*` constants together (keeps the dune fade
  width). Never move the cold ramp.**
* `BiomesEnabled` (const) zeroes the weights and forces Forest (written as a multiplier on purpose, so
  the compiler doesn't flag dead branches; keep that style for new const toggles).
* **Taiga vs Frozen split is the dry ramp only**, at `dry >= 0.5`; a semi-dry cold column is taiga.
* There is **no** per-biome noise besides these. Taiga/Frozen/Forest/Steppe/Savanna all ride the
  **forest height profile**; only Desert (dunes) and Ocean have their own profiles, and the arid weight
  flattens the forest profile's hills on dry and semi-dry land (§6).

#### Dither (`DitherBiome`)

Only around the desert line, and only inside `|desertWeight - 0.5| < BiomeBorderDither (0.16)`. A
coherent noise (`BiomeDitherNoise`, 28-block wavelength, flips where it is > 0) flips whole patches,
giving a ragged grass/sand line. Rules:

* A **Savanna** column flips to Desert. Savanna is always on the warm ramp, so sand never enters the
  temperate band.
* A **Steppe** column never flips (it is below the warm line: the old "no sand below the warm line").
* A **Desert** column flips to the grass biome across the line it actually borders (the
  **binding-ramp label**): of the two ramps that bind `desertWeight = min(warm, dry)`,
  `WarmOf(t) <= DryOf(h)` (warmth binds) gives Steppe, otherwise (dryness binds) Savanna. Exact away
  from coasts; near a coast the ocean factor also scales `desertWeight`, and a mislabeled column is
  grass either way.
* Forest never borders Desert now, so it and every other biome are returned unchanged.

Only surface *material* flips; height already came from the smooth weight. Result stored in
`ColumnData.Biomes[]`. Note `BiomeAt()` returns the **undithered** classification, while
`ColumnData.Biomes` is **dithered** (and forced to Forest on oases); code that wants "what the world
actually placed" should read `Biomes[]` (the fill does). Classification tests read `BiomeAt`; only
`BiomeBorderDitherFlipsCoherentPatchesNotSingleColumns` reads the dithered biomes (coherence, the
label rule, never a Forest flip).

---------------------------------------------------------------------------------------------------

### 5. Climate axes for color (`TerrainGenerator.Climate`)

A second, continuous read of the same climate sample (`SampleClimate`, warped exactly as the biome's,
so colors and biomes agree), used **only** for tint/grade/aurora, never for placement:

```
warmth01  = 0.5 * (1 - ColdOf(t)) + 0.5 * WarmOf(t)          // 0 fully cold, exactly 0.5 across temperate band, 1 fully warm
wetness01 = WetnessOf(h) = 0.5 * (1 - DryOf(h)) + 0.5 * (1 - SemiDryOf(h))
                                                              // 0 fully dry, exactly 0.5 between the ramps, 1 wet
```

* Evaluated **once per chunk column at its minimum corner** and stored in `ColumnData.CornerWarmth /
  CornerWetness` (so meshers do no noise; multiplayer clients get it streamed). The call must use
  `chunkX << Chunk.SizeShift` as float so it is bit-identical to `BiomeTint.TintsAt` on the direct path;
  the warp is a deterministic function of the same float arguments, so the stored and the direct
  climate stay the same bits (`TheStoredCornerClimateReproducesTheDirectLatticeEvaluation`).
* `EyeClimate.Coldness(w) = clamp01(1 - 2w)`, `Warmness(w) = clamp01(2w - 1)` read it back.
* Wetness by biome: Desert and Frozen sit at or below the dry-ramp midpoint's wetness (about 0.25);
  Steppe and Savanna in the semi-dry band (about 0.25..0.75, 0.5 between the ramps); Forest at or
  above the semi-dry midpoint's. `ClimateAgreesWithTheBiomeClassification` checks it relationally.
* **Palette:** three rows of a cold (warmth 0) and a warm (warmth 1) corner per palette in
  `Config/SurfaceShadingConfig.cs`: `GrassColor{ColdDry,WarmDry}` at wetness 0, `GrassColor{ColdMid,WarmMid}`
  at 0.5, `GrassColor{ColdWet,WarmWet}` at 1, and the same `FoliageColor*` a little darker.
  `BiomeTint.PaletteSrgb` interpolates piecewise (Dry->Mid up to 0.5, Mid->Wet above, both exactly the
  Mid row at 0.5, so continuous), then bilinear on the 16-block lattice. Each Mid corner sits between
  its Dry and Wet corners on the red/green ratio but is yellower than their plain average, so the grass
  dries monotonically and steppe and savanna read as dry grassland (`TheGrassDriesMonotonically`).
* **Grade:** `BiomeGrade.Tint` keeps `min(Warmness, 1 - wetness)` for its warm share. With the two-ramp
  wetness the savanna (Warmness 0.5..1, 1 - wetness 0.25..0.75) **takes up to half to three quarters of
  the warm grade**, and the desert (1 - wetness >= 0.75) a stronger share than before; the temperate
  band stays exactly neutral (its warmth01 is 0.5). Intended: the warm grassland looks warm.
* Grass tuft density (`FoliageGenerator.GrassDensityAt`) also reads wetness, so tufts thin out on the
  steppe and savanna.
* The tint is **not** keyed to the `Biome` enum: two columns of equal climate tint identically. That
  contract matters, because the stored corner climate rides the network and the import files.

---------------------------------------------------------------------------------------------------

### 6. What each biome changes

#### Terrain height (`TerrainGenerator.LandHeight`)
1. Forest profile (all land): `ForestBaseHeight 12 + swell (±6, 1/1400, 2 oct) + lift + hills
   (HillAmplitude 32 * hillMask * hillScale) + valley rough (±2.5) + MountainHeight(x, z, highland)`
   (`reliefForest`), then the hashed peaks: `forestHeight = WithLonePeak(WithMassif(reliefForest))`, where
   `highland = TerrainRelief.HighlandWeight(x, z)`, `lift = HighlandBaseLift * highland` and
   `hillScale = (1 - OpennessHillReduction 0.5 * openness) * (1 - DryHillReduction 0.6 * aridWeight)
   * (1 + HighlandHillGain * highland)`: the steppe, the savanna and the tundra are plains (the
   three-out `BiomeWeights` runs before the hill sum for this), and an arid highland is a lifted
   plateau. The lift sits right after the swell and the gain is the last factor of `hillScale`, so at
   a highland weight of 0 they add an exact `0f` and multiply by an exact `1f` and the float sums keep
   their association.
2. Desert: lerp toward `ForestBaseHeight + swell + lift + DuneNoise * DuneAmplitude(8)` by
   `desertWeight` (the lift too, so a highland desert does not sit in a basin; the hill gain and the
   ranges are forest-profile only and lerp out with the hills). Dynamic: after the erg's dunes the
   dead sand adds `DesertZones.RidgeDelta`, transverse ridges (`DesertConfig.Ridge*`). They are exactly
   0 below `RidgeDesertStart`, at full life, inside a sand sea, on Legacy and in the spawn clearing. Both
   the erg's dunes and these ridges rise on the eased `DesertZones.DuneProfile` to a sharp brink.
2b. Lifted land (Dynamic, `Uplands/LiftedLand.Apply`, `UplandsConfig.LiftedLand*`, salt `LIFT`): after the desert
   lerp, a hashed block (one candidate per 120-block cell, chance 0.7, radius 9-38 skewed small, a `Shapes/LobedOutline`
   jittered per column) adds its lift (4-15, tilted up to 4 rim to rim, or in half the blocks tilted steeply on a 0.35-0.75 grade capped at 11 center to rim, the low side still walled; a wide one sometimes has an inner tier 3-7
   higher) times `(1 - desert)(1 - wetland)(1 - range)(1 - smoothstep(0, 0.2, ocean))`. The verdict reads only the
   climate (center and rim on dry grass land), so every height reader sees it without recursion. It is added to
   `heightF`, never to `forestHeight`, so a river measures its lowland on the unlifted profile and cuts a gorge through
   a block. A wall leans out below the rim: past the smooth outline the lift falls off as `(1 - t)^1.4` over a run of
   0-4 blocks (`LiftedLand.Batter`) read from a two-octave value noise of the outline point (`LiftedLand.WallRun`), so
   stretches stand sheer and others spread wide, smoothly along the wall; the inner tier's wall leans the same way.
   `Compute` thins a rim column's soil to `LiftedLandWallSoil` and bares the sloped face (`LiftedLand.WallSoil`), so
   the wall is rock the cliff strata band (the arid strata leave the face to the plain rock of the wall above it,
   `LiftedLand.OnFace`). The exact identity off every block.
1c. Frozen wasteland (Dynamic, `Frost/FrostTerrain.Apply`, `FrostTerrainConfig`): after the knolls and before the river
   valley, the Frozen share of `forestHeight` takes its own shape, scaled by the frost weight (`BiomeClassifier.FrostOf`,
   out of the nine-out `WeightsForOcean`, faded under a Charred province): rough plains (swells and heave ridges, ±~5),
   spiky ranges (squared ridged octaves to `SpikePower`, up to `SpikeHeight 96` under an envelope) and blocky massifs
   (`BlockyStep 8` terraces with sheer risers on a lump up to `BlockyHeight 46`, Voronoi blocks 0-2 steps up), as zones
   of one noise that always meet through plains; then `DynamicSoftCeiling`. Its plains share (`crackShare`) keys the
   cracks `Compute` cuts with the ravines (`FrostCracks.CutDepth`, 1-3 blocks wide, 4-24 deep, never within
   `CrackWaterClearance 4` of water). The exact identity where the weight is 0. See "Frozen wasteland shape" in
   `docs/agents/biomes.md`.
3. Ocean: lerp toward `OceanShoreHeight 3 → OceanFloorHeight -44` by `ocean^1.35`, minus trenches
   (`TrenchDepth 34`), lerped in by `ocean`.
4. Shore clamp: land held ≥ `SeaLevel+1` (SeaLevel = 0), clamp eased out across `[OceanShoreWeight 0.35, 0.5]`
   of ocean weight so the coast slopes.
5. Lakes/rivers/ravines/oases/hot springs/sea stacks cut after this (`Compute`); the earth pillars
   (`EarthPillars.Raise`, Dynamic, after the ravine cut) raise their columns last. The karst islets
   (`Karst/KarstIsletColumns.Apply`, Dynamic, the full pass only, never the probe columns) fold in after the
   anomalies as sealed funky bands, clear of every mega arch and spire: they read only
   `ColumnData`'s water and bed, never change `LandHeight`, and their verdict (`KarstIslets`) reads `LandHeight`
   (sea depth) and the lake sample, which never include them.

Dynamic only, inside step 1 right after the cordillera: the **double hills** term
(`DoubleHills.HeightDelta`, `UplandsConfig.DoubleHill*`, noise offsets 337-340), stacked hills: a broad
base swell, a back hill on its crest, a hump on the back hill's crest, weighted by a
regional mask and `(1 - ocean)(1 - desert)(1 - jungle)(1 - highland)(1 - wetland shape share)`; an exact
`0f` outside that weight, and never negative. Each tier has a flat crest and the next one stands centered on it,
past a bench. See "Double hills" and
"Earth pillars" in `docs/agents/biomes.md`.
**Relief (`WorldGen/TerrainRelief.cs`, phase A).** `HighlandWeight` is
`smooth(HighlandMaskStart 0.1, HighlandMaskEnd 0.35, ReliefNoise) * SpawnClear`, orthogonal to the
climate (it never moves a biome border; altitude reaches the biome only through rock and snow,
below). `SpawnClear` is 0 within `ReliefSpawnClearStart 1536` blocks of the origin and 1 past
`ReliefSpawnClearEnd 2560`: the spawn region (and almost every visual-examples ground) is the land
without the relief layer, and highlands begin on the horizon the far LOD shows from the spawn. On
the default seed about 29 % of land has a weight of at least 0.5; mean land height is about 13 in
the lowlands and 36 in full highland.
Mountains: `MountainHeight(x, z, highland)` is 0 wherever the highland weight is 0 (it returns
before any mountain noise is read), else `RangeShape(warped x, z) * mask * MountainAmplitude 60`,
where `mask = smooth(MountainMaskStart -0.3, MountainMaskEnd 0.1, MountainMask) * highland`, so a
range rises **only inside a highland** (the rarity mask mostly saturates there and only breaks a
range here and there; the narrow spine is what keeps ranges apart). `RangeShape` makes ranges
**linear**: the plane is cut into `MountainRangeCellBlocks 1536` cells, each with a hashed direction
(`RangeDirection`, `SplitMix64` of the cell and the seed); a cell's shape (`CellShape`) rotates the
point into that direction, divides the along-range coordinate by `MountainRangeStretch 6` and reads
`spine^MountainSpineSharpness * (MountainSpineFloor + (1 - floor) * ridge^MountainSharpness)`, the
ridge the 3-octave `MountainNoise` and the spine the lower-frequency `MountainSpineNoise`, so a range
is a chain hundreds of blocks long rather than a blob. Neighboring cells crossfade only inside
`MountainRangeBlend 0.15` of a cell border (`RangeBlend`), so the field is continuous and most
points evaluate one cell; the cell lookup alone (`RangeLattice`) is jittered by
`MountainRangeCellWarp` (up to roughly 350 blocks) so no straight north-south or east-west seam
shows, while `CellShape` reads the unjittered point. About 13 % of highland carries a range taller
than 15 blocks; the tallest land on the default seed is about 127, under the cloud slab (160).
Rivers dry into washes in a highland, because the lift raises the forest-profile height past
`RiverLowEnd`. A column of a snowless grass biome (`BiomeTraits.ShowsBareRock`:
Forest, Steppe, Savanna) at height ≥ `MountainRockHeight 56` is bare stone (soil 0);
`MountainSnowFullHeight 96` is full snow whatever the climate (this is how a warm biome gets snowy
peaks, via `SnowGenerator.ColdWeightAt = max(cold, altitude01)`).

**Massifs and lone peaks (`WorldGen/TerrainPeaks.cs`, phase B).** Both are hashed sites on the
shared helper `WorldGen/TerrainSites.cs`, which generalizes the lake candidate code:
`TryRoll` (one candidate per cell: `SplitMix64.Hash(cell, Seed ^ salt)`, the chance against unit 0,
the center at unit 1 and 2 inside the cell, the size `unit3^skew`; later rolls of a site read units 4
and up), `CellRange` (the cells whose candidates can reach a point), `Wobble` (the lake's
`nominal * (1 + amp * n)`) and `InwardWobble` (`nominal * (1 - amp * (0.5 + 0.5 n))`, never past the
nominal, so a term is already 0 at its nominal cull radius), `RimPoint`/`RimRange` (the center and 8
rim samples through a static `Func`) and `YieldsToNeighbor` (lowest-hash spacing among the raw
candidates that passed their chance). `WaterBodies.LakeSample`/`TryLakeSite` now run on it and are
bit-identical to before (794482 samples compared, 8752 inside a lake, none differed).
A **massif** (`MassifHeight`, salt "MASS", cell `MassifCellBlocks 1536`) rolls an **absolute summit**
in `MassifMinSummit 96..MassifMaxSummit 128`, and its height is the rise from the relief land at its
center (`ReliefLandHeight`, the land without hashed peaks) to that summit. A candidate is accepted
(`BuildMassifSite`) only when its center is outside the spawn clearing, it wins the
`MassifMinSpacing 720` spacing, its center and all 8 nominal-rim points carry zero ocean and zero
desert weight (whose lerps would dilute it), the rise is at least `MassifMinRise 48`, and the highest
relief land on its rim stays at least that far below the summit. Its body is
`smoothstep(1 - d/r)^MassifSharpness` inside the inward-wobbled radius (pointed, not a cone with a
flat cap), plus spurs on the flanks: `MassifSpurShare * 4 body (1 - body) * (1 - |MassifSpurNoise|)^MountainSharpness`.
A **lone peak** (`LonePeakHeight`, salt "PEAK", cell `PeakCellBlocks 448`) adds a rolled
`PeakMinHeight 28..PeakMaxHeight 56` as `smoothstep(1 - d/r)^PeakSharpness`; it is accepted
(`BuildPeakSite`) only off the spawn clearing, past `PeakMinSpacing 144`, off every massif (the massif
term at its center is 0), on forest-profile climate at its center and rim, where the land **without
lone peaks** (`PreFeatureLandHeight`: relief plus massifs) over its center and 8 rim points spreads at
most `PeakSiteFlatness 6` and stays above the sea, and where that center land plus its height stays at
or under the ceiling knee. Neither acceptance ever reads `LandHeight`, so nothing recurses; lakes read
`LandHeight` and so see the peaks (a pond is rejected beside one), never the reverse. Each site is
added under `SoftCeiling` (the identity up to `ReliefCeilingHeight 148 - ReliefCeilingKnee 20 = 128`,
then an exponential approach to 148 that never reaches it, C1 at the knee), which is only a
backstop: the summit range ends at the knee, so it rounds a spur or odd off-center land, never a
crown. `WithMassif`/`WithLonePeak` return `max(forest, SoftCeiling(forest + add))` and the input
float unchanged (sign of zero included) when the term is 0, and both terms are exactly 0 within the
spawn clearing (checked before any read) and outside every accepted disc. Each cell's verdict is a
`GenerationalCache` entry (`MassifSiteAt`, `PeakSiteAt`), so the 9-sample site tests run once per
cell, not per column; the per-column cost is two `CellRange` scans with one roll per reaching cell,
each culled by distance before the cache is probed. On the default seed, within ±16000: 21 massifs
(rises 55.7..109.9, radii 161..359, the tallest crown land 132.2) and 418 lone peaks (heights
28.0..56.0). Like the ranges, both dry rivers into washes (they raise the forest-profile height past
`RiverLowEnd`) and reach the rock and snow caps through the altitude path.

**Islands and archipelagos (`WorldGen/TerrainIslands.cs`, phase C).** An island is nothing but a
lower ocean weight (the fold of §4), so its height comes from the same lerps: where the folded weight
falls the ocean ramp lerps out toward the land profile, and the shore clamp holds land below folded weight 0.35
at `SeaLevel + 1` or above, eased out across 0.35..0.5. That 0.35..0.5 rim classifies Ocean and wears
the shelf's sand (`ColumnCache.GenerateColumn`'s Ocean branch, `IsBeachHeight` heights), so a small
island is a sand-rimmed knoll and a large one carries hills, its climate biome's surface, trees, a
lake or a river (the existing rules, no island gating). Massifs and lone peaks may stand on an island,
but only wholly: a site is accepted all-or-nothing on the **pre-island** weight (a continental site,
center `PreIslandOceanWeight == 0`, needs it 0 at every rim point, so its verdict is exactly the
pre-phase-C one; an off-continent site needs saturated island land, folded weight 0 and no desert,
at its center and rim), and an island site (`TerrainSite.OnIsland`) is multiplied by
`TerrainIslands.LandWeight` at the column, which is exactly 0 wherever `pre <= OceanShoreWeight`, so
an island peak never raises the coast or the continent and fades out where its island does. On the
default seed within ±16000: about 5.5 % of deep ocean (pre >= 0.8) is island land outside
archipelagos and 19 % inside their footprints, 0.5 % of the coast band (0.35 < pre < 0.7), 96
archipelago cells, the highest island land 92.9 and 55 % of island columns at or above
`ForestBaseHeight`; there are 3 island lone peaks within ±20000 and no island massif (those figures
predate the Dynamic island relief below).

**Dynamic island relief (`TerrainIslands.IslandProfile`, the near-shore tower fix).** In Legacy the
island core takes the forest/dune profile, highland lift and ranges included. In Dynamic that profile
runs on under the sea with highlands, cordilleras and the 186 ceiling, so an island lerped toward it
stood 100..180 blocks tall and, since each unit of island weight swung the column by the whole
profile-to-floor span (about 250 blocks), a partial weight stood flat-sided towers within a few blocks
of open water, near-vertical and strata-banded in arid climates. Now `LandHeightCore` (Dynamic, island
weight above 0, before the ocean lerp so a saturated core with folded weight 0 is covered) replaces the
land profile `L` by `((1 - pre) * L + pre * island * I) / ((1 - pre) + pre * island)`: the mainland share
keeps `L`, the island share takes `I = SeaLevel + rise * (1 - exp(-(L - SeaLevel) / rise))` (land at or
below the sea kept), so low hills keep most of their height and a range tops out at the budget. The
**rise budget** is `max(IslandLargeRise * smooth(IslandLargeStart, 1, IslandNoise),
lerp(IslandSmallRise, ArchipelagoSmallRise, a) * smooth(IslandSmallStart - drop, 1, IslandSmallNoise))
* deep * clear * lerp(IslandShoreRiseShare, 1, offshore)`: it ramps up to the noise top instead of
saturating at the land threshold, so a flank climbs with the island. With the threshold lift of §4 the
water just off a coast holds fewer islands and only low ones. Default seed and three others within
±5000 (4-block stride, with the coast warp): steep sea walls (a column 10+ above a neighbor 4 blocks off
at or under +3) 3342..5288 → 431..746, the largest such drop 75..84 → 31..44; within 0.06 of continent
noise past the full-ocean line 6.9..9.3 % of the sea was land up to 158..184 high, now 2.2..3.9 % up to
22..30; farther out 6..10 % up to 118..181 before, 3.7..7.3 % up to 32..51 now, so the highest open-sea
island stands about 51 above the sea
(`DynamicIslandReliefTests`). Cost: a smoothstep, two ramps and a lerp per ocean column past the shore band
and one `exp` per island column, against one continent read now shared by the weight and the fade;
`WorldgenCostProbe.ComputeCostPerColumnCategory` shows no change beyond this machine's noise (best of three
warm medians, master then branch: ocean 0.38 / 0.43, land 0.43 / 0.33 ms per column).

**The archipelago shelf (`WorldGen/Ocean/ArchipelagoShelf.cs`, Dynamic only).** After the shore clamp
(before it, a lifted floor on an island's 0.35..0.5 sand rim was clamped up into a beach), `LandHeightCore` passes a Dynamic height with ocean weight above 0 through
`ArchipelagoShelf.Lift`: `h < top ? min(lerp(h, top, w), top) : h`, with `top = SeaLevel -
lerp(ArchipelagoShelfMaxDepth 6, ArchipelagoShelfMinDepth 3, smooth(-0.4, 0.1, IslandSmallNoise))` (shallowest
where the small channel climbs toward an islet) and `w` the shelf weight: the max over the reaching
archipelago cells of `1 - smooth(-ArchipelagoShelfRimInset 64, ArchipelagoShelfRimOutset 160, PastRim)`,
times `SpawnClear`. `PastRim` is `max((e - 1) e / sqrt((u/a)^2 + (v/b)^2), d - a)`: the first-order distance
past the rim (about one per block all around a narrow chain, so the flanks slope like the ends), floored
by the distance past the half length so the cull at `a + outset` is exact. A height already at or above
`SeaLevel - ArchipelagoShelfMinDepth` returns before any hash. Island land (above the top) and every
column of weight 0 keep their bits; the shelf grows no land, and `SeaStackGenerator.TopAt` skips a
Dynamic stack site whose center carries shelf weight (the shelf lays the whole chain in their shallow band;
226 of the 2522 stack sites of a ±9600 sweep). On the default seed the open water inside the chain cores is
3..6 deep, wearing sand, seagrass and, in warm water, coral reef. Walking out across a chain it holds to
about the inset, then slopes down to the ordinary ramp at up to 1.25 blocks per block over the deepest floor.

**Great lakes (`WorldGen/GreatLakes.cs`, phase D).** A second lake tier beside the ponds, on
the same hashed-site helper (salt "GLAK", cell `GreatLakeCellBlocks 1280`, `GreatLakeChance 0.3`,
size skew `GreatLakeRadiusSkew 1.4`). A candidate is a union of one to three **lobe** discs
(`GreatLakeLobe`): the main one of radius `GreatLakeMinRadius 120..MaxRadius 400` at the rolled
center, plus each of two extras with `GreatLakeExtraLobeChance 0.6`, set `GreatLakeLobeOffset*`
main radii out with `GreatLakeLobeRadius*` of its radius; each outline is pulled inward by
`TerrainSites.InwardWobbleOf` over `GreatLakeShapeNoise` (161) so the shore has bays. The verdict
(`BuildSite`, cached per cell by `SiteAt` in a `GenerationalCache` of 4 generations, reset by
`WorldSeed.Apply`) checks, cheap rejections first: the roll and the lowest-hash spacing (twice the
largest reach plus the guard, so two footprints never meet); the spawn clearing (no lobe grown by the
guard within `GreatLakeSpawnClearRadius` = `ReliefSpawnClearStart`); the relief landmarks (no accepted
massif or lone-peak disc meets a lobe grown by the guard; read from their caches one way, so nothing
recurses); a dense **rim walk** of `LandHeight` at `GreatLakeRimSpacing 16` over each lobe's shore
annulus (the band, `GreatLakeRimBandShare` of the widest shore ramp in from the wobbled outline out to
the nominal edge, where the bowl weight stays under `WaterBodyThreshold`, i.e. the banks), refused on
any ocean weight, a desert gate under 1, a biome that holds no water or a spread over
`GreatLakeSiteFlatness 20`; and a coarse **interior pass** at `GreatLakeInteriorSpacing 32` with the
same biome checks, refused where interior ground rises more than `GreatLakeInteriorRiseMax 12` over the
highest rim point (the carve would plane it). The surface is the lowest rim point minus
`GreatLakeBankDepth 3`, the floor a rolled `GreatLakeMinDepth 15..MaxDepth 30` below it, and the shore
ramp share widens from `GreatLakeShoreShareMin 0.2` to `Max 0.4` with the rim spread. A **cutting
river** (river weight above 0 on lowland that has not dried into a wash) anywhere in a lobe's shore
annulus makes the lake **river-fed**; a river-fed lake whose rim-chosen surface lies below `SeaLevel`
is refused. What happens next is phase E's **river ramp** (below): a lake over the sea that can carry
one keeps its own surface, and a river-fed lake that cannot falls back to the phase D rule, resting at
`SeaLevel`, the river's own waterline, refused when its rim-chosen surface lies more than
`GreatLakeRiverFedMaxDrop 12` above it. An **island** (`GreatLakeIslandChance 0.5`, radius
`GreatLakeIslandMinRadius 18..MaxRadius 60`) rolled into the main lobe's dry-of-shore core is kept
only where its whole disc is lake-holding land at least a bank above the surface and no river cutting
toward the lake's river level (its surface when ramped, else `SeaLevel`) crosses it; a dropped island
leaves the lake accepted.

**River ramps and outflows (phase E).** A lake standing above `SeaLevel` is offered a ramp of
`RampLength = (Surface - SeaLevel) * GreatLakeRiverRunBlocks 6` blocks. Past its lobes the **river
level** is one function, `GreatLakes.RiverLevelAt(site, beyond)`: the surface where `beyond`
(`GreatLakes.Beyond`, the distance past the nearest lobe's nominal edge, 1-Lipschitz) is at most 0,
else `max(SeaLevel, Surface - floor(beyond / Run))`, so it steps down one block every `Run` blocks,
never rises away from the lake, differs by at most a block between 4-neighbors and is exactly
`SeaLevel` past the ramp. `GreatLakes.Sample` hands it out as `riverLevel` (`SeaLevel` everywhere
else) and `WaterBodies.SampleSurfaceWater` passes it on, so the three readers agree by construction:
`Compute`'s river carve targets `riverLevel - RiverBedDepth`, with the lowland fade
(`WaterBodies.RiverLowland(forestHeight, riverLevel)`) measured above the river's own level, so a
river dries into a wash relative to the step it runs on; `WaterLevelFor` stores that level as the
column's `WaterLevel`; and `WaterLevelAt` reports the same. The ramp is
kept only when it **fits** (`RampFits`: at most `GreatLakeRampMaxLength 192`, the site's reach plus
`GreatLakes.RiverReach` (= max ramp + 1 + the guard, 217) within `MaxReach + Guard` so two footprints
still never meet under the lowest-hash spacing, and out of the spawn clearing) and every
noise-river sample on it stands in lake-holding, ocean-free, full-gate ground at least
`GreatLakeRiverBankRise 2` above its own level, at the point and 2 blocks to either side
(`RiversHoldOnRamp`). A ramped lake may also get an **outflow** (`TryOutflow`): over every lobe's
Radius + 1 ring the candidates outside every other lobe whose direction moves away from every other
lobe center (`OutflowRingCount`, `OutflowRingPoint`, `IsOutflowCandidate`), it takes the one on the
lowest `LandHeight` (the first on a tie) and runs a straight channel radially out from it,
`GreatLakeOutflowHalfWidth 6` wide, starting back in the lake (where `RiverShare` is 0) and running
down the same ramp. Its length is capped at `RampLength - HalfWidth - 1` so it lies wholly in the bank
zone, and is cut short at the first corridor sample whose cross section fails the bank-rise checks or
whose axis does not carve (`RiverLowland > 0` at its level); under `GreatLakeOutflowMinLength 24`
there is none. `GreatLakes.OutflowWeight` is a parabola across the channel tapering shut over its last
`GreatLakeOutflowTaperBlocks 16`, folded into the river weight before `RiverShare`. A river-fed lake
keeps its ramp (and its surface) whether or not it got an outflow; a rim-fed lake keeps a ramp only to
carry an outflow. The verdict reads `LandHeight`, `RiverWeight` (pure noise) and the relief caches one
way, never `Sample`, a pond or `ColumnCache`, so nothing recurses.

A step contour of the ramp would otherwise leave a dry column one block under its wet neighbor (a
shallow channel edge at the lower level beside water at the upper one), i.e. an exposed one-block
water wall. `Sample` also returns `riverBank`, `RiverLevelAt(site, beyond - 1)` inside the bank zone
(`beyond < RampLength + 1`) and `NoWater` elsewhere: the highest level any neighbor can hold. `Compute`
raises a column left dry after the carve (int height at or above its stored level) and lower than
`riverBank` to it, but only when `GreatLakes.RampRiverBeside` finds ramp river or outflow weight in a
4-neighbor (a lazy re-scan of the candidates, paid only on that rare path). The rule only raises dry
ground, so it opens no leak, and it also covers banks the build-time sampling missed. The ramp's
ravine guard stays at 1 out to `RampLength + 1` and eases out across the guard band past it, so a
raised bank is never cut again.
The per-column `GreatLakes.Sample` rolls only the cells that can reach the column and culls them by
distance before probing the cache; inside a footprint it reads the shape noise once and returns the
bowl weight (the max over lobes of `smooth(0, shoreShare, 1 - d/R)`, dipped to 0 over the island by
`GreatLakeIslandShoreShare`), the site's surface and floor, and a **ravine guard** (1 inside a lobe
outline, easing to 0 `GreatLakeRavineGuardBlocks 24` past it); for a ramped site, culled by its reach
plus `RiverReach`, it also returns the river level, the river bank and the outflow weight above, and
the ramp's guard. `WaterBodies.SampleSurfaceWater` is the one place the tiers compose: it folds the
outflow into the river weight, and where the great-lake weight is above 0 it replaces the pond fields and
the river weight is multiplied by `GreatLakes.RiverShare` (`1 - smooth(0, WaterBodyThreshold, w)`,
exactly 0 wherever lake water stands, continuous, so a channel ends without a step); `WaterLevelAt`,
`SurfaceWaterWeight` and `Compute` all read it, so the stored `WaterLevel`, the flood fill, the
shore sand and the carve agree by construction (`ColumnCache` is untouched). A pond yields at site level: `TryLakeSite` first refuses a pond
`GreatLakes.NearAnyFootprint` finds within its radius plus `GreatLakePondClearance 16` of a lobe grown
by the guard, or by `RiverReach` for a ramped lake (its whole footprint, ramp included), so no column
belongs to both tiers and no surface splits. `Compute` feeds `guard * WaterBodyThreshold` into
`RavineCutFade`, so a ravine has no cut at the outline and tapers in across the guard band instead of
cutting a bank or an island below the surface. On the default seed within the cells covering ±17000:
7 accepted of 234 rolled, all standing above `SeaLevel` (surfaces 2..8) and all ramped (ramps 12..48
blocks), 5 of them river-fed and 3 with an outflow (29..41 blocks; cells (-8, -8) and (13, -7) are
rim-fed lakes kept ramped for theirs, (4, 3) is river-fed with one), so no lake in that box falls
back to `SeaLevel`; four of the seven are cold (Taiga or Frozen) and freeze into the pack ice like any
water, ramp rivers included. Over ±23000 there are 14 accepted sites, 13 of them ramped.

Dynamic desert mesas blend the local dune height toward a fixed site summit, with an elliptical
flat cap, a narrow cliff band and a broad sandy apron. The apron and local desert fade go to zero
at the edges. Each hashed site passes a spawn, spacing, deep-desert, sand-sea and oasis-footprint
check before it can contribute. The site cache depends only on position, seed and profile.
Ravines and canyons still cut the final column height.

**Tablelands (`WorldGen/Features/TerrainShelves.cs`, `TablelandMask` and `WithTablelands`).** A rare
Dynamic lowland region whose land climbs inward in broad flat treads joined by short `smoothstep`
risers; in the desert it reads as badlands. The mask is `smooth(TablelandMaskStart 0.66,
TablelandMaskEnd 0.73, TablelandNoise)` (1/1100, one octave, seed offset 230) times a coast fade
`1 - smooth(0, OceanShoreWeight, ocean)`, the Dynamic spawn clearing (`DynamicSpawnClear`, 384..896),
`1 - highland` and `1 - CordilleraSupport`: it is exactly 0 on Legacy, at or past the shore weight
(no column that can sit under the sea is touched), at a full highland (the highland shelves above own
stepped highland relief) and wherever the region noise is below its start (no other noise is read).
The rise is `TablelandRise 44 * InverseLerp(MaskStart, TablelandRiseEnd 0.95, noise)`, so the land
climbs tier on tier toward the region's heart. `WithTablelands(height, mask, rise)` returns the input
float itself where the mask is 0; else it terraces `height + rise` with the shared stair
`MathUtils.Terrace` (`TablelandStepHeight 8`, risers over the last `TablelandRiserShare 0.18` of each
step), takes the max with the incoming height (never lowers land) and lerps it in by the mask (exact
at mask 1). Past the mask end the rise already exceeds a step, so in the heart every column sits on
an absolute tread level except across a riser. It runs as its own stage on the forest profile (after
`FlattenValley`, before `DynamicSoftCeiling`, so massifs, peaks, knolls and the river valley stand on
it and `forestHeight` carries it: a river on a raised tread dries into a wash like a highland river)
and on the dune profile (after the erg, faded by `1 - ergWeight` so a sand sea keeps its dunes, before
the mesa); the treads share absolute levels, so both profiles step together. A riser column at a mask
of at least `TablelandRockMask 0.5` is bare rock (`LandHeightCore`'s `bareRock`, with the mesa walls;
`Compute` strips its soil above its water level), so a ledge reads as a rock band, and an arid one
wears the strata bands (`TerrainStrata`; `BiomeStone` leaves every bare Dynamic arid column to the
strata, so desert walls, mesa walls included, show the bands instead of the desert echo's sandstone).
On the default seed within ±16000 at stride 64: 11.0 % of land (ocean weight under the shore weight)
has a mask above 0 and 2.8 % a full mask, in every land biome (Charred and Forest the most, then
Desert, Taiga, Frozen, Steppe, Jungle, Savanna); the nearest full tableland lies about 1770 blocks
from the origin. Lakes and great lakes read `LandHeight` and so see the treads.

**Extreme ranges (`WorldGen/Ranges/ExtremeRanges.cs`, `ExtremeRangeConfig`, Dynamic only).** Rare winding chains of
sheer stepped summits: a region noise times the relief spawn clearing and a pre-island coast fade, the warped zero line
of a spine noise as the crest line, a steep wall then a dome across it, ridged crest and crag fields for horns and
saddles. `Apply` runs on the forest profile after `DynamicSoftCeiling` and on the dune profile after the mesa; it
climbs from the land toward an absolute summit (wet ranges near the ceiling, arid ones lower), terraces the faces,
never lowers land or passes the summit, and is the exact identity where the profile is 0. Bare rock from
`BareProfile`, scree at the foot, no funky terrain on the body. Full description: `docs/agents/biomes.md`
"Extreme ranges".

**Rock towers (`WorldGen/Ranges/RockTowers.cs`, `RockTowerConfig`, Dynamic only).** Dolomite massifs (tiered squarish
lobes, crenellated crown, scree apron) and karst clusters (round domed towers, green ledge and top), one hashed candidate
per 192-block cell inside a region-noise field, refused off firm lowland (spawn clearing, highland, cordillera, range,
ocean, desert, wetland, Charred). Each tier climbs across a wall a couple of blocks thick, so the sides are near-vertical.
`Apply` runs on the forest profile after the tablelands and before `DynamicSoftCeiling`, the exact identity off every
tower; steep columns, Dolomite crowns and the inner apron are bare, faces band in limestone, trees thin round the foot.
Full description: `docs/agents/biomes.md` "Rock towers".

**Wild massifs (`WorldGen/Ranges/WildMassifs.cs`, `WildMassifConfig`, Dynamic only).** Rare landmark massifs of one to
three concave horn peaks (`H (1 - r)^p`, lobed and warped footprints), a notched saddle that often holds a moraine-dammed
tarn at its spill height, terraced foothills and bare steep faces, in any land biome. One hashed candidate per 640-block
cell; the verdict refuses the spawn, neighbors, sea, wetland, Charred land, ranges and rock towers and measures its base
with `TerrainGenerator.WildFreeLandHeight` (no massif, no lifted land). `LandHeightCore` lifts the forest profile after the
river valley and the dune profile after its range toward one absolute surface, the exact identity off every massif; the
tarn's water is set in `Compute`. Other landforms and lakes keep off through `WildMassifs.IsNear`. Full description:
`docs/agents/biomes.md` "Wild massifs".

**Craggy ranges and foot shelves (`WorldGen/Ranges/CraggyRanges.cs`, `WorldGen/Uplands/FootShelves.cs`, Dynamic only).** The
common mountains of non-desert land and the flat grass shelves at their feet. In `LandHeightCore` the range term follows the
wild massifs and the shelf term follows the lifted land; `CraggyHollows` opens the hollows in `Compute`. Full description:
`docs/agents/biomes.md` "Craggy ranges" and "Foot shelves".

**Trailed ranges (`WorldGen/Ranges/TrailRanges.cs`, Dynamic only).** The great ranges (ceiling Y 286) and the mid ranges with
their walkable trails share the craggy ranges' place in the height term (`RangeSites.Sample`); `TrailPaving` dresses the
floors in the chunk fill. Full description: `docs/agents/biomes.md` "Trailed ranges".

#### Surface/soil blocks (`ColumnCache.GenerateColumn`)
| Biome | Top | Soil | Notes |
|---|---|---|---|
| Forest, Taiga, Steppe, Savanna (default case) | grass (dirt if wet column) | dirt `DirtDepth` | sand/gravel on beach height **only** where `SurfaceWaterWeight > 0` (`BiomeTraits.RimsWaterWithSand`) |
| Desert | sand | sandstone, `SandstoneDepth 4` | soil 0 if ravine-stripped |
| Ocean | sand ≥ -4, gravel ≥ -16, else stone | same | soil depth 2; a Dynamic shore column (`ColumnData.Shore`) above -4 wears its shore kind instead (`CoastShores.Materials`: sand, gravel, rock, low cliff, grass, mud, icy; its land biome's cover more than `ShoreDryReach` above the sea) |
| Frozen | permafrost | permafrost, depth 2, then stone | soil 0 (bare stone) if ravine-stripped; the snow pass covers it; frozen lake beds wear permafrost too |

Taiga uses the **default** (grass) branch: its "snowiness" comes entirely from `SnowGenerator`, not the
biome. Steppe and Savanna differ from Forest only in tint, trees and flora. `permafrost` is a JSON
block (`assets/data/blocks/soil/permafrost.json`, `hit_rock`, hand-diggable, drops itself) whose tile is committed art.

#### Water (`WaterBodies`)
* Ocean: level = `SeaLevel`. Lakes/rivers: every land biome but the desert (`CanHoldSurfaceWater`:
  Forest, Taiga, Frozen, Steppe, Savanna). Desert dry.
* `SurfaceWaterGate(desertWeight)` fades lakes/rivers out over `desertWeight 0.3..0.5`, so ponds close on
  steppe or savanna ground before the desert line (an exact line on both humid and temperate borders).
* Lakes: hashed 192-block cells, `LakeChance 0.35`, radius 11..46, depth 3..13. Rivers: warped ridge,
  `RiverBedDepth 3` under their own level, dry out as forest-profile height rises above that level
  (`RiverLowStart 14 .. RiverLowEnd 30`).
* Island land (phase C) is land of its climate biome, so it holds lakes and rivers under the same
  rules; nothing gates them on islands (§11).
* Big water (Dynamic, `BigWaterConfig`): `BigRivers.Grade` (mask `BigRiverMaskStart 0.3 .. End 0.6`, times
  `Lerp(BigRiverDryShare 0.45, 1, wetness)`) widens the channel to x`BigRiverWidthScale 3`, the valley to
  x`BigRiverValleyScale 1.6`, and deepens the bed toward `BigRiverBedDepth 9`; grade 0 is exactly the ordinary river.
  Every Dynamic river is irregular along its course (`RiverShape`): its width x`0.6..1.7`, its bed depth x`0.8..2.1`
  (pools), a second meander warp eased between 0.15 and full strength, and braid islands (bed up to 2 over the level)
  where the channel is at least 2x the ordinary width. Winding lakes (`WindingLakes`): one candidate per 1536-block cell
  (chance 0.9) past 1100 blocks from the origin, half length 280..700, half width 26..62 (x0.45..1.5 along, bays
  x(1 +- 0.35)), depth 14..30, up to two arms, laid 12 ways for the highest flanks; water at `SeaLevel`, a flank of
  `0.6 + 0.011 d` per block out to 110 blocks. See `docs/agents/biomes.md` "Big water".
  River mouths (`RiverMouth`): over ocean weight 0.2..0.35 the river's mask noise is raised by up to 0.3 and its carve
  strength x3; its width grows to x1.6 by 0.42; the carve runs on in ocean columns and fades out over 0.5..0.62. A raised
  river's reference eases to the sea level over 0.1..0.32.
  Pond islands: ponds of size >= 0.35, chance 0.7, radius 0.18..0.3 of the pond's, cresting 2..5 over it. Waterfalls:
  one 64-block cell, 3 candidate points, reach 30, drop 8..48, width 2..3 (narrowed to fit), slot <= 14 + overshoot 2,
  no cold (> 0.3), desert, Charred or province >= `WaterfallMaxProvince 0.4`; about 16 per 7680^2 blocks at the default seed, most off coastal bluffs and river
  banks (§11).
* Great lakes (phase D): hashed 1280-block cells, `GreatLakeChance 0.3`, one to three lobes with a
  main radius 120..400, depth 15..30, the rim-chosen surface; composed with ponds and rivers in
  `WaterBodies.SampleSurfaceWater` (above).
* Rivers stand at `SeaLevel`, except on an elevated great lake's ramp (phase E), where their level
  steps down from the lake's surface (`GreatLakes.RiverLevelAt`); an outflow channel runs down the
  same ramp. A river-fed lake whose ramp cannot be kept rests at `SeaLevel`.

#### Snow/ice (`SnowGenerator`, reads `ColdWeightAt`; water freezing also reads the stored biome)
* `SnowColdThreshold 0.55`: snow layer placed above this cold weight (depth grows with cold, noise drift,
  max 8 layers).
* **Which water freezes** (`SnowGenerator.SurfaceFreezes(x, z, height, biome, out snowed)`, the one verdict the near
  stamp and the river cascades read): only the top water cell becomes ice, the water under the lid stays liquid. The
  sea (stored biome Ocean, never dithered) freezes by the pack-ice rule below on its `ColdWeightAt` and wears snow only
  where `SnowsOnSeaIce` says: never at or below `SeaIceSnowColdStart` (= `FreezeColdThreshold`, so snow lies only on
  the solid sheet, inside the ice edge), always from `SeaIceSnowFullCold 0.86`, and between them a cut of
  `PackIceNoise` read `SeaIceSnowNoiseScale 2.5` times finer (offset -8192/+8192) against a smoothstep of the cold, so
  the frozen sea's fringe is bare ice with a ragged snow edge. Lakes and rivers never wear snow: Taiga water never
  freezes, Frozen water freezes on `ColdWeightAt`, every other biome's only on the altitude ramp (a mountain tarn).
* **Pack ice.** The freeze band is one pure function of
  (x, z, seed), `SnowGenerator.IsFrozenWater(x, z, cold)`, fed the sea's `ColdWeightAt` (or a lake's cold above):
  open water at or below `PackIceColdStart 0.6`; a solid sheet past `FreezeColdThreshold 0.72`; in
  between, a column freezes where the coherent floe field `0.5 + 0.5 * PackIceNoise` lies under
  `smoothstep(PackIceColdStart, FreezeColdThreshold, cold)`, so the edge is floes and open leads whose
  ice share rises with the cold until they close into the sheet (a dither of the freeze line, as
  `DitherBiome` raggeds the desert line). For a fixed column the result is monotone in the cold. Hot
  springs never freeze: `HotSpringGenerator.IsSite` is tested **last**, only for a column that would
  otherwise freeze, so it is never paid per cell. Snow follows the ice: `Stamp` skips
  an open column's snow cell, and every snowed sea-ice cell lies above the snow line because
  `SeaIceSnowColdStart >= PackIceColdStart >= SnowColdThreshold`.
* Because Taiga/Frozen need `cold >= 0.70`, snow starts (0.55) slightly **before** the biome line,
  floes appear in the band from 0.6, also before it, and the sheet is solid only past 0.72, just
  **after** it: the cold edge of a steppe wears snow before the tundra starts; its lakes stay open (only the
  tundra's and high tarns freeze), while the sea's floes start at 0.6.
* Cold trees get a snow dusting (`SnowCanopyTests`).

#### Vegetation and mobs
* Trees (JSON `worldgen.biomes`): oak = forest; spruce = taiga; cactus = desert; dead_tree = desert,
  frozen, steppe (cactus wins the desert: `TreeGenerator.SpeciesByBiome` takes the first non-oasis
  species per biome in ordinal name order); stone_pine = savanna (sparse; its umbrella crown stands in
  for an acacia), with the rare Dynamic baobab among the pines (a landmark: `landmarkSpacing`, weight 0.35, flat
  ground); palm = desert oases only.
* Flowers: open Forest or Steppe (`FlowerGenerator.IsOpenMeadow`, `ForestOpenness >= MeadowMinOpenness`).
* Grass tufts: Forest, Steppe, Savanna (`FoliageGenerator.TryGetGrassTuft`), density by wetness.
* Dead shrubs: sparse patches on desert sand and on Frozen permafrost (`FoliageGenerator.TryGetDeadShrub`;
  `Stamp` pairs each ground with its biome, sand only in a Desert column and permafrost only in a Frozen
  one). A tundra shrub replaces the snow cell the snow pass laid over permafrost (see §11).
* Cotton: Savanna centers with `desertWeight < CottonMaxDesertWeight` (= 0.5 - `BiomeBorderDither`, clear
  of the savanna/sand dither).
* Boulders: Forest, Taiga, Steppe, Savanna floor.
* Hill outcrops (Dynamic): Forest, Taiga, Steppe slopes (`HillOutcrops`, biome read at the site center).
* Big boulders (Dynamic): every land biome by a share (`BigBoulders.BiomeShare`, read at the cluster center: forest and taiga
  most, the desert least, none on the ocean, mangrove or erg), material by the same biome (`BoulderShape`), and the lake and
  river shallows; see biomes.md "Big boulders".
* Mobs: every land biome, including Charred, subject to ordinary ground rules (`MobSpawner.SpawnsMobs`).
* Charred rivers and heat: the river network runs on through Charred land (only a volcano cone fades it,
  `WaterBodies.VolcanoRiverGate`); past the undithered Charred line (`WaterBodies.IsLavaRiver`) a river floods with
  lava (`ColumnData.LavaPool`, obsidian bed and banks), a water column beside lava is quenched to an obsidian plug
  (`LavaPoolCrust.IsQuenched`), and no snow or ice lies on Charred land at any height
  (`SnowGenerator.CharredHeat` scales `ColdWeightAt`). Lava columns read as submerged, so spawns, trees and plants skip
  them as they skip water.

---------------------------------------------------------------------------------------------------

### 7. Tuning constants (current values)

`Config/WorldGenerationConfig.cs` unless noted.

```
SeaLevel 0                    BeachAboveSeaLevel 2          BeachBelowSeaLevel 3
ContinentFrequency 1/2800     ContinentOceanStart -0.30     ContinentOceanEnd -0.04
CoastWarpEnabled true         CoastWarpFrequency 1/200      CoastWarpOctaves 2 (progressive)
CoastWarpAmplitude 170 (a SetDomainWarpAmp value; peak shift ~63 blocks)   CoastWarpMaxShiftBlocks 72
OceanShoreWeight 0.35         OceanShoreHeight 3            OceanFloorHeight -44      OceanDepthExponent 1.35
OceanSandDepth 4              OceanGravelDepth 16
TemperatureFrequency 1/5500   TemperatureColdStart -0.35    TemperatureColdEnd -0.05
TemperatureWarmStart 0.05     TemperatureWarmEnd 0.35       ColdBiomeMinCold 0.70
HumidityFrequency 1/1700      HumidityDryStart -0.35        HumidityDryEnd -0.05
HumiditySemiDryStart -0.05    HumiditySemiDryEnd 0.03       DryHillReduction 0.6
ClimateWarpFrequency 1/1400   ClimateWarpAmplitude 360 (a SetDomainWarpAmp value, not blocks)
DuneFrequency 1/170           DuneAmplitude 8               SandstoneDepth 4
BiomeBorderDither 0.16        BiomeDitherFrequency 1/28
WaterDesertFadeStart 0.3      WaterDesertFadeEnd 0.5        WaterBodyThreshold 0.05
SnowColdThreshold 0.55        FreezeColdThreshold 0.72      SnowMaxDepth 8   SnowFrequency 1/140
PackIceColdStart 0.6          PackIceFrequency 1/36         (rule: SnowColdThreshold <= PackIceColdStart < FreezeColdThreshold)
SeaIceSnowColdStart 0.72      SeaIceSnowFullCold 0.86       SeaIceSnowNoiseScale 2.5 (rule: SeaIceSnowColdStart >= FreezeColdThreshold)
OpennessFrequency 1/900       OpennessStart 0.0             OpennessEnd 0.45  OpennessHillReduction 0.5
MountainRockHeight 56         MountainSnowFullHeight 96
ForestBaseHeight 12           HillAmplitude 32              MountainAmplitude 60      MountainSharpness 3
ReliefFrequency 1/5000        HighlandMaskStart 0.1         HighlandMaskEnd 0.35      HighlandsEnabled true
HighlandBaseLift 16           HighlandHillGain 1.0          ReliefSpawnClearStart 1536  ReliefSpawnClearEnd 2560
MountainMaskStart -0.3        MountainMaskEnd 0.1           (rarity mask, times the highland weight)
TablelandsEnabled true        TablelandFrequency 1/1100     TablelandMaskStart 0.66   TablelandMaskEnd 0.73
TablelandRiseEnd 0.95         TablelandRise 44              TablelandStepHeight 8     TablelandRiserShare 0.18
TablelandRockMask 0.5         (Dynamic only; the stair is MathUtils.Terrace, shared with the shelves, canyon walls, terraced seamounts)
MountainRangeCellBlocks 1536  MountainRangeBlend 0.15       MountainRangeStretch 6
MountainSpineFrequency 1/1400 MountainSpineSharpness 2.5    MountainSpineFloor 0.3
MountainRangeCellWarpFrequency 1/3000   MountainRangeCellWarpAmplitude 1600 (a SetDomainWarpAmp value; about 350 blocks)
MassifsEnabled true           MassifCellBlocks 1536         MassifChance 0.35         MassifSizeSkew 1.5
MassifMinRadius 160           MassifMaxRadius 360           MassifMinSummit 96        MassifMaxSummit 128
MassifMinRise 48              MassifSharpness 1.4           MassifMinSpacing 720
MassifShapeFrequency 1/220    MassifShapeAmplitude 0.25     MassifSpurFrequency 1/110  MassifSpurShare 0.25
LonePeaksEnabled true         PeakCellBlocks 448            PeakChance 0.45           PeakSizeSkew 1.3
PeakMinRadius 32              PeakMaxRadius 72              PeakMinHeight 28          PeakMaxHeight 56
PeakSharpness 1.6             PeakSiteFlatness 6            PeakMinSpacing 144
PeakShapeFrequency 1/40       PeakShapeAmplitude 0.25
ReliefCeilingHeight 148       ReliefCeilingKnee 20          (SkyConfig.CloudHeight is 160)
MassifSiteCacheCapacity 1024  MassifSiteCacheGenerations 4  PeakSiteCacheCapacity 4096  PeakSiteCacheGenerations 4
IslandsEnabled true           IslandLargeFrequency 1/1200   IslandLargeStart 0.45     IslandLargeEnd 0.90
IslandLargeGain 1.25          IslandSmallFrequency 1/420    IslandSmallStart 0.55     IslandSmallEnd 0.85
IslandSmallGain 0.8           ArchipelagosEnabled true      ArchipelagoCellBlocks 1792  ArchipelagoChance 0.3
ArchipelagoSizeSkew 1         ArchipelagoMinHalfLength 480  ArchipelagoMaxHalfLength 860
ArchipelagoMinAspect 0.2      ArchipelagoMaxAspect 0.45     (half width over half length)
ArchipelagoCoreShare 0.5      ArchipelagoThresholdDrop 0.45 ArchipelagoSmallGain 1.25
IslandLargeRise 60            IslandSmallRise 6             ArchipelagoSmallRise 14   (Dynamic island relief)
IslandOffshoreSpan 0.12       IslandShoreRiseShare 0.3      IslandShoreThresholdLift 0.08
ArchipelagoShelfEnabled true  ArchipelagoShelfMinDepth 3    ArchipelagoShelfMaxDepth 6
ArchipelagoShelfDepthNoiseStart -0.4  ArchipelagoShelfDepthNoiseEnd 0.1
ArchipelagoShelfRimInset 64   ArchipelagoShelfRimOutset 160 (inset under the narrowest half width, 96)
GreatLakesEnabled true        GreatLakeCellBlocks 1280      GreatLakeChance 0.3       GreatLakeRadiusSkew 1.4
GreatLakeMinRadius 120        GreatLakeMaxRadius 400        GreatLakeMinDepth 15      GreatLakeMaxDepth 30
GreatLakeBankDepth 3          GreatLakeSiteFlatness 20      GreatLakeInteriorRiseMax 12
GreatLakeShoreShareMin 0.2    GreatLakeShoreShareMax 0.4    GreatLakeRimBandShare 0.2
GreatLakeRimSpacing 16        GreatLakeInteriorSpacing 32   GreatLakeShapeFrequency 1/120  GreatLakeShapeAmplitude 0.18
GreatLakeExtraLobeChance 0.6  GreatLakeLobeOffsetMin 0.5    GreatLakeLobeOffsetMax 0.9
GreatLakeLobeRadiusMin 0.4    GreatLakeLobeRadiusMax 0.7    (extra lobes, in main radii)
GreatLakeRavineGuardBlocks 24 GreatLakePondClearance 16     GreatLakeRiverFedMaxDrop 12 (the sea-level fallback)
GreatLakeRiverRunBlocks 6     GreatLakeRiverBankRise 2      GreatLakeRampMaxLength 192 (RiverReach = 192 + 1 + 24)
GreatLakeOutflowHalfWidth 6   GreatLakeOutflowTaperBlocks 16  GreatLakeOutflowMinLength 24
GreatLakeIslandChance 0.5     GreatLakeIslandMinRadius 18   GreatLakeIslandMaxRadius 60  GreatLakeIslandShoreShare 0.5
GreatLakeSpawnClearRadius = ReliefSpawnClearStart           GreatLakeSiteCacheCapacity 512  GreatLakeSiteCacheGenerations 4
Noise seed offsets: ReliefNoise 153, MountainSpineNoise 154, MountainRangeCellWarp 155,
  MassifShapeNoise 156, MassifSpurNoise 157 (2 octaves), PeakShapeNoise 158,
  IslandNoise 159, IslandSmallNoise 160 (2 octaves each), GreatLakeShapeNoise 161 (2 octaves),
  BarrierGenerator.PatchNoise 162 (3D, the barrier band's ramps),
  HellGenerator.CavernNoise 163 (3D, 2 octaves, the hell caverns)
  HellBiomes.BiomeNoise 164 (3D, 2 octaves, the hell biomes), HellBiomes.PoolNoise 165 (3D, the hell pools),
  CloudPatchGenerator.PatchNoise 166 (2 octaves) and DetailNoise 167 (the solid cloud patches),
  SkyIslands.ZoneNoise 168, OutlineNoise 169, TopNoise 170, StalactiteNoise 171 (the sky islands),
  CloudSeaGenerator cover 172 (2 octaves) and detail 173 (the cloud sea),
  SkyBiomes.BiomeNoise 174 (2 octaves, the sky biomes; L-13)
  SkyLandmasses warp 175 and 176, hills 177 (3 octaves), keel 178 (the sky landmasses),
  CaveBiomes echo drift 179, deep drift 180, selector 181 (2 octaves; 3D, the cave biomes),
  NoiseCaves.ShapeScale 182 (3D, the cave sub-biomes' shape scale, NoiseCaves' ninth channel),
  CaveOres amethyst 183, jade 184, cinnabar 185 (3D, the cave biome exclusive ores; CB-2),
  VulcaniteGenerator.VeinNoise 186 (3D, the vulcanite veins in basalt);
  NoiseCaves intermediate pockets 187 (3D, 2 octaves), JungleMud.PatchNoise 188 (2D, the jungle mud patches), RockSaltGenerator 189,
  the wetlands 411 to 413 (Wetland province 411, hummock profile 412 with 2 octaves, swamp mud patches 413),
  the ocean floor 211 to 220 (OceanFormations 211-216, OceanFlora 217-218, OceanSediments 219-220),
  SkyPlates warp 221 and 222 (2 octaves, the borders of a sky landmass's plates), SkyIslandShapes lobes 223
  (an island's outline lobes), HellHalls.HallNoise 224 (3D, the hell halls); 190 to 210 belong to
  TerrainNoise's Dynamic profile noises (its SeedOffset constants), TerrainNoise.TablelandNoise 230 (the
  tablelands), FunkyTerrain 250-254, MeadowGrass 261, ExtremeRanges 271-276 (region, spine, spine warp, crest,
  crag, summit; ExtremeRangeConfig), RockTowers 541-544 (region, wobble, crown, apron gravel; RockTowerConfig),
  WildMassifs 621-622 (footprint warp, crag roughness; WildMassifConfig, salt "WMAS"),
  CraggyRanges 631-634 (outline warp, form, ribs, ledges; CraggyRangeConfig, salt "CRAG"; the foot shelves have only
  hash salts, "SHLF" and "SHL1".."SHL3"), TrailShape 635 (the rock and floor patches of a trail; TrailRangeConfig,
  salts 0x47525FCA great and "MRNG" mid),
  `SulfurDeposits`' scorchland patches take 225, the sand pockets 226, the organic
  sky islands 227-229 and 238 (SkyIslandBuilder: bend, roughness, both 3D, relief, knolls), the Dynamic landmass plates 234-237 (SkyPlateLand:
  hills, knolls, hull lumps, patches), the sky's ground 241-245 (SkyWoods: woods, windcedars; SkyBiomeField: balancing stones;
  SkyCover: plain grass; SkyGravel: neglect), `BiomeOres` nickel 246 and graphite 247, and the next free noise offset is 248
Hash salts (no noise, SplitMix64.Hash(cell, Seed ^ salt), so a new one re-lays nothing else):
  ruins 0x5E7A-0x5E7D (RuinPlacement, one per kind), waystone satellites 0x5E7E (WaystonePlacement),
  battle towers 0x5E7F (TowerPlacement, cell 1536; BT-2), tower ruin 0x5E80 (TowerRuin, BT-8),
  cave biome accents 0x43415645 (CaveBiomes.BlockFor, through HellBiomes.Hash),
  sky storeys (Dynamic only): organic islands 0x534B5632 "SKV2" + tier (SkyIslandSites; the great tier is still "SKV3"), their pockets 0x504F434B "POCK", high landmasses 0x534B5948 "SKYH" (SkyLandmasses), their plates PlateSalt + 1 ("SKYQ"),
  sky trees and citadels of storey s their salt + 0x100 x s; the high landmasses sample the landmass hill and keel
  noises (177, 178) 7919 blocks off in x (SkyLandmasses.HighNoiseOffset), no new noise offset; the cloud batches
  0x534B5943 "SKYC" + slot (SkyCloudBatches, Dynamic only)
WorldFeatureConfig: CottonMaxDesertWeight = 0.5 - BiomeBorderDither
PostProcessConfig: BiomeGradeStrength 0.04, ColdStart 0.45, ColdFull 0.85, EaseRate 0.5
SurfaceShadingConfig: Grass/Foliage Color corners (ColdDry/WarmDry, ColdMid/WarmMid, ColdWet/WarmWet),
  BiomeTintTextureGray 98/255
SimulationConfig: MaxLeafDecayBacklogCells 1<<18 (holds the stone pine's and the palm's felled box)
```

`HumiditySemiDry*` was tuned against the origin (raw humidity exactly 0, see §3): with the midpoint at
-0.01 the origin is Forest. After the phase-2 warp, a probe over ±3072 at stride 16 (default seed)
found about Ocean 38 %, Forest 15 %, Taiga 14 %, Steppe 14 %, Desert 9 %, Frozen 7 % and Savanna 3 %
of the samples; savanna stays the rarest land biome, since its semi-dry band is narrow.

`ClimateWarp*` tuning rules: the warp must stretch the plane by at most 2
(`BiomeClimateTests.TheWarpStretchesTheClimateBoundedly`), and the temperate band it squeezes must
still keep the desert/snow load-radius separation (§9, invariant 4), which is the tighter of the two.
At these values the warp moves a climate sample by up to roughly 80 blocks and stretches it by about a
third at most. Raising the amplitude bends the borders further but narrows the band: if the separation
test fails, lower the warp (or lower `TemperatureFrequency`, which widens the band and re-lays the
climate), never the rule. `TemperatureFrequency` went from 1/4500 to 1/5500 for exactly that room.

Relief tuning rules: keep the tallest land below `SkyConfig.CloudHeight`
(`TerrainReliefTests.TheTerrainStaysBelowTheCloudLayer`). `MountainRangeStretch` must stay well above 1,
or ranges stop being linear (`RangesRunAlongTheirCellsDirection` fails, correctly); a
`MountainRangeBlend` past about 0.18 needs the core offsets of that test shrunk. Raising
`HighlandMaskEnd` so no column in ±16000 saturates breaks the positive controls of
`TerrainReliefTests`. Shrinking `ReliefSpawnClear*` re-lays
the ground under many scenarios (with 48..120, 180 of about 421 vantages moved).

Hashed-peak tuning rules: keep `MassifSpurShare` at or below 0.25, so the center stays the highest
point of the massif term (the flank bump `4 b (1 - b)` peaks at 1 where the body is 0.5); keep
`MassifMaxSummit` at or below `ReliefCeilingHeight - ReliefCeilingKnee`, so the soft ceiling never
shapes a crown (a summit pushed into it reads as a flat cap, which
`TerrainPeaksTests.AMassifsCrownIsAPeakNotAPlateau` catches); keep `ReliefCeilingHeight` below
`SkyConfig.CloudHeight`, so no site pierces the cloud slab. `PeakSiteFlatness` trades count for
flatness: raising it places more lone peaks on rolling ground, lowering it keeps them to true plains
(at 6, 418 within ±16000). If a massif rule test fails, tune `MassifMinRise`, `MassifSharpness`,
`MassifSpurShare`, the summit range or `MassifChance`, never the assertion. 

Island tuning rules: the island values were tuned from the plan's starting knobs (large 0.30..0.60,
small 0.50..0.75, drop 0.35), which put 17.5 % of deep ocean under islands and 3.1 % of the coast band;
widening a channel's `Start..End` gives gentler flanks and fewer islands. Keep the coast band clear
(island land well under the deep-ocean share there). `IslandLargeGain` above 1 is what lets a deep core
saturate to whole land, which the island sites need. The Dynamic relief knobs: `IslandLargeRise` sets the
tallest island far out; the small rises keep islets knolls; `IslandShoreThresholdLift` thins near-shore
islands (scaling the weight instead stops a near-shore core from ever saturating, which loses its erg,
mesa and island sites); `IslandShoreRiseShare` keeps what rises there low.

Great-lake tuning rules: keep `SmoothStep(GreatLakeRimBandShare) >= WaterBodyThreshold`, the relation
the rim walk and the river scan rely on (the annulus they sample must cover the whole sub-threshold
shore band; `GreatLakeSiteTests.TheRimWalkCoversTheDryShoreBand`), and keep `GreatLakeBankDepth` above
the bank lowering the sub-threshold carve causes (about `WaterBodyThreshold * (bank + MaxDepth)`). The
knobs shipped untuned: `GreatLakeChance`, `GreatLakeSiteFlatness` and `GreatLakeInteriorRiseMax` trade
count for flatness, and the tests need enough accepted sites in ±16000 (at least one river-fed, one
ramped, one with an outflow and one with an island); if a bank-leak fact fails, tighten `GreatLakeRimSpacing` or raise the bank depth,
never loosen the test. A rejected verdict costs about 0.005 ms and an accepted one about 2.1 ms with
its ramp checks (phase D's 1.3 plus about 0.8), paid once per cell (`PERF.md`); raise
`GreatLakeInteriorSpacing` first if it ever grows.

River-ramp tuning rules (phase E): `GreatLakeRiverRunBlocks` must stay at or above 1, since the
one-block-between-neighbors step rule rests on `Beyond` being 1-Lipschitz and the run being at least
a block; `GreatLakeOutflowMinLength` must stay at or above `GreatLakeOutflowTaperBlocks`, or a
minimal outflow would be all taper; and a ramp is kept only while the site's reach plus
`RiverReach` stays within `MaxReach + Guard`, which is what keeps footprints apart under the
unchanged lowest-hash spacing and the `CellRange` unchanged, so `GreatLakeRampMaxLength` is also the
lever on the river cull's cost (it sizes `RiverReach`). With `SeaLevel` 0 the max ramp at a run of 6
serves surfaces 1..32, and a lake reaching more than about 447 blocks keeps the sea-level fallback.
If the default seed's ±16000 scan ever lacks a river-fed lake with a ramp or a lake with an outflow
(the tests' non-vacuity guards), tune in this order: lower the run (not below 3), then the bank rise
(not below 1), then the outflow's minimum length (not below the taper); widen the tests' scan box
rather than weaken a rule, and never loosen a test. The shipped values needed no tuning.

Frozen wasteland (`Config/FrostTerrainConfig.cs`): frost weight `ColdFull 0.95`, `DryFull 0.85`; zones
`ZoneFrequency 0.0015`, `ZoneStart 0.16`..`ZoneEnd 0.42`; plains `PlainAmplitude 4.5` at 0.018, `HeaveAmplitude 1.8` at
0.035; spiky `SpikeHeight 96`, `SpikePower 1.5`, `SpikeFrequency 0.0062`, warp 9 blocks at 0.012, `EnvelopeMin 0.45`,
bare past `SpikeBareShare 0.32`; blocky `BlockyHeight 46`, `BlockyStep 8`, riser from 0.8, blocks of 30 up to 2 steps;
cracks in cells of 38 (branches 15), warp 3.2 blocks at 0.06, mask over -0.05 (branches 0.3), width 1.5..3.4 (branches
1.3) ±0.3, depth 4..24 skewed by 1.6 (branches 0.55 of it), from plains share 0.45 to full at 0.85, clearance 4.

---------------------------------------------------------------------------------------------------

### 8. Everything that branches on biome (the blast radius of adding/changing one)

**S5a Dynamic Charred append audit.** `Biome.Charred = 8` is appended after Jungle;
`ColumnFileCodec` persists the biome byte (no version or layout bump); `ChunkNetCodec` sends
heights, water level, warmth and wetness only. Name-registered `charred_stone` uses the existing block/item mapping.
`BiomeClassifier` adds independent seed-offset-199 province noise after the ocean and old
Desert verdict, including dither; `SampleClimate` and its tint values are untouched.
`TerrainGenerator` composes the accepted cone at Q2/Q3 from Q0 relief. Existing desert and
ocean lerps dilute a flank continuously. Blended dune and ocean heights inside its disc may
change, while the old Desert/Ocean decisions and erg sand ownership stay unchanged.
`VolcanoSites` caches a pure static-factory verdict and resets with `WorldSeed.Apply`.
Center plus eight rim points establish context only. Every integer column inside the
crater+guard disc is checked for zero ocean/desert weights, province threshold and
dithered Charred before an owned lake is admitted. The cold acceptance scan is at most
118² = 13,924 bounding-square integer visits per fractional-center candidate, plus its nested
biome/relief/massif work. This is the ownership proof for between-sample columns; the
outer cone may cross another non-ocean, non-desert climate and retains that material.

`ColumnCache` gives Charred exposed stone or ash over shallow cinder and ordinary deep
stone; it is excluded from generic grass and beach fallback. `charred_tree` has a
Dynamic-only Charred worldgen row, with its existing leafless hell ownership intact.
`FeatureExclusion` preserves the erg check and adds the caldera-guard footprint predicate
at its 24 existing surface-writer consumers. Peaks/knolls, great lakes/ponds, oasis and
hot springs reject the accepted cone footprint one way; underground ruins and waystones
reject owned vertical boxes. Water and ravine/canyon cuts yield in the guard; snow uses
the current fluid-top rule. Charred uses the existing non-Ocean mob gate; no new wildlife,
sandworm, cave echo or tint row is added. Existing trait lists exclude Charred from
bare-rock caps and sandy water rims.

`VolcanoStamp` runs after strata and before underground structures on both normal and
`generateLakes:false` fills. The final crater floor, not nominal summit, owns each lava,
side and bed lining cell; state bytes are reset. `Stage.Volcano` records that work.
The far LOD shows the cone and lava as real blocks at cell resolution. Ash/stone patches use the named
48× sampling multiplier, separate from province classification.
Existing imported-edge mismatch remains. S5b deep conduit/chamber must
extend the bounded classifier and exclusion, not rely on a full-volume S5a fill.

**S5b source candidate (all controls unrun).** An accepted S5a site carries optional
`VolcanoDeep` integer-axis data, added after its existing admission. The shaft has a
radius-4 source core and radius-2 rock ring; the core alone pierces the old bed. A
radius-48, half-height-24 chamber at Y=-208 has an integer ellipsoid interior, source
through Y=-214, air above and a 3-block shell. A 45×45×13 inscribed lava box contains
26,325 source cells, exceeding the ordinary cave lake's 1000×16 maximum. Shell slice
radii come from the maximum interior radius within three vertical blocks plus three
horizontal blocks, enclosing all 6-neighbor air and 5-wake-neighbor lava directions.
`VolcanoStamp` runs in the existing normal/probe stage, writes Air as well as lining/lava,
and clears state on every owned write. Underground room and waystone box rejection has
an independent chamber/shaft branch beyond the S5a surface guard. `CaveLavaLakes` clears
its seed-keyed profile-dependent plans on `Apply` and quiesced final `EndWorld`.
The final-height lower-bound and whole-flood rejection argument is in `docs/agents/biomes.md`.
The frozen S5a fill fact now expects the core's two bed levels to be pierced while retaining
its off-core bed, lake, shore, state and normal/probe assertions. Pure closure and scale
controls are separate from future real flood/column tests. S5a visuals and receipt sources
remain historical and are not rerun by this preparation.

**Volcano dungeon (2026-11-21).** The S5a lava lake and the S5b radius-4 conduit are gone: the
crater floor is solid with a magma rim, and `VolcanoShaft` cuts an open shaft with a helical
ramp, magma lip studs and treasure alcoves down into the chamber, whose pool now rings a solid
arena disc. The frozen S5a caldera-fill diagnostic (which pinned the lake) was deleted; the
deep pipeline and normal-plan diagnostics now anchor the void, the arena and a lava-free
floor. Owning doc: `docs/agents/biomes.md`.

**Volcano funnel and slab ramp (2026-11-21).** The crater floor is a funnel (`VolcanoShape.CraterFloorAt`) falling
`VolcanoFunnelDepth` to a throat as wide as the old lip ring, with no magma rings; the ramp drops `VolcanoShaftPitch`
(24) per turn in half-block steps (`charred_stone_slab`) behind a `charred_stone_wall` railing on its void edge.
Owning doc: `docs/agents/biomes.md`.

**Volcano dungeon rework (2026-12-23).** The long spiral and its cave mini-dungeons are gone (`VolcanoDungeons`
deleted): the shaft is 95 to 128 blocks deep (was 324 to 351) with three authored halls round it (`VolcanoLayout`,
`VolcanoHalls`, `VolcanoRooms`, `VolcanoStairwell`), garrisons instead of ring spawns, and an antechamber with a second
waystone before the boss gate. The arena is a hanging deck over a round lava lake with breakable pieces
(`VolcanoArena`), and every round edge is a `PixelCircle`. The chamber sits at a constant height above the caves' lava.
A chunk a player changed in an old save keeps the old layout. Owning doc: `docs/agents/biomes.md`.

Grep `Biome\.` to confirm; at time of writing:

* **Classifier:** `WorldGen/BiomeClassifier.cs` (`Classify`, `DitherBiome`, Dynamic
  `VolcanicProvince`), `WorldGen/BiomeTraits.cs` (`ShowsBareRock` and `RimsWaterWithSand`
  exclude Charred).
* **Fill:** `Chunks/ColumnCache.cs` `GenerateColumn` switch (Desert/Ocean/Frozen/Charred/default
  grass biomes); `TerrainGenerator.Compute` rock cap (`ShowsBareRock`);
  `WorldGen/ChunkTerrainFill.cs` (oasis columns use Forest fill, accepted calderas get an
  owned stamp after strata on both normal and lake-probe paths).
* **Water:** `WorldGen/WaterBodies.cs` (`CanHoldSurfaceWater`: not Ocean, not Desert; Ocean level);
  `WorldGen/GreatLakes.cs` refuses a site whose rim or interior holds a biome failing the same test.
* **Trees:** each `assets/data/trees/<species>.json` `worldgen.biomes` (data-driven; adding a biome to a
  species is JSON). Current: cactus=desert; dead_tree=desert+frozen+steppe; oak=forest; palm=desert
  (oasis only); spruce=taiga; stone_pine=savanna; `charred_tree`=Dynamic Charred;
  baobab=Dynamic savanna (rare landmark). The `Biome` enum names are
  parsed lowercase. Per-species `openness` scales `ForestOpenness` thinning (stone_pine 0). A new
  worldgen species must not raise the tree reach without checking `TreeGenerator.ReachChunkRadius`,
  `ProxyReach` and `SimulationConfig.MaxLeafDecayBacklogCells`.
* **Features (per-biome):** `Boulder` (Forest/Taiga/Steppe/Savanna), `Cotton` (Savanna),
  `Flower` (Forest/Steppe), `Foliage` tufts (Forest/Steppe/Savanna; dead shrubs on desert sand and
  frozen permafrost, `TryGetDeadShrub` gated on Desert or Frozen),
  `DesertWell`, `FallenLog` (the hollow log of the biome's species from its `worldgen.fallenLog`:
  Forest oak, Taiga spruce, Savanna stone pine; none where the species declares none),
  `IceSpike` (frozen), `Oasis` (desert, deep; a mini-biome that also reshapes its columns, marks grass, damps cave
  entrances and wets the tint, and stamps `OasisFlora` at stage `Oasis`; see "Oases" in `docs/agents/biomes.md`), `SeaStack` (ocean), `HotSpring`
  (cold, hashed), `Reed`/`LilyPad`/`Pebble`/`Cairn`/`RuinedPillar`, underground generators.
* **Mobs:** `Simulation/MobSpawner.cs` `SpawnsMobs` admits every non-Ocean biome, including Charred,
  subject to ordinary ground rules. A supplied column reads `Biomes[i]`, a generated one the
  undithered `BiomeAt`.
* **LOD:** none needed: the far LOD shows the world's real blocks (`plans/LOD.md`), so a biome change reaches distance through the blocks it writes.
* **Net/save:** imported `ColumnFileCodec` stores a biome byte per column; `ChunkNetCodec` columns
  send heights, water level, warmth and wetness only. Adding an enum value changes a persisted byte's meaning space;
  append, don't reorder (`Biome` ordinals: Forest 0, Desert 1, Ocean 2, Taiga 3, Frozen 4, Steppe 5,
  Savanna 6, Jungle 7, Charred 8, Swamp 9, Mangrove 10, Beach 11; `TreeGenerator.SpeciesByBiome` sizes itself from the enum).
* **Climate-only (not biome):** tint, grade, aurora, snow, ice, grass tuft density. Cold-related visuals
  follow `ColdWeight`.
* **Cave biomes:** `WorldGen/Caves/CaveBiomes.Classify` reads the column's stored, dithered surface biome:
  a Frozen column's caves echo as FrozenEcho, a Desert one's as DesertEcho (§12). Changing how Frozen or
  Desert classify, or the dither, re-lays the echo caves.

---------------------------------------------------------------------------------------------------

### 9. Invariants that must survive any change

1. **Pure function of (x, z, seed)**; thread-safe, no shared mutable state. Noises are built once in
   `Reseed` (from `WorldSeed.Apply`, never while a world is live).
2. **Smooth weights, discrete classification last.** Heights lerp by weights; a border is a slope.
3. **Desert line is exactly weight 0.5** on both the humid and the temperate border; the dune blend,
   `SurfaceWaterGate`, and `DitherBiome` are all keyed to it. Move the line and all three move.
4. **Warm and cold ramps exclusive**, with a temperate gap; **dry and semi-dry ramps exclusive**;
   desert never adjacent to snow within the load radius, and the dry corridor is steppe or tundra
   (`DesertAndSnowAreNeverNearAndTheDryCorridorIsSteppeOrTundra`).
5. `Climate()` stays evaluated at the column's min corner with exact int-to-float args (bit-identity with
   `BiomeTint` direct path; `BiomeTintTests.TheStoredCornerClimateReproducesTheDirectLatticeEvaluation`),
   and it reads the same `SampleClimate` the biome does.
6. Caches (`ColumnCache`, ten `GenerationalCache` sites, the massif, lone-peak, great-lake
   and pond verdicts included) only hold pure functions of the key; a biome
   change is picked up via `WorldSeed.Apply` resets, but existing **saved** chunks keep their old terrain
   (only modified chunks are saved; unmodified regenerate, so a biome change causes visible seams at the
   edge of edited areas in old saves).
7. Content rule: block behavior stays data-driven; prefer a JSON flag over a new `switch` on the biome
   where the question is "what does this block do". Biome-keyed placement is already code + tree JSON;
   a biome rule asked in more than one place belongs in `BiomeTraits`.
8. **Every climate read goes through `SampleClimate`**, the one reader of `TemperatureNoise`,
   `HumidityNoise` and `ClimateWarp`, so the biome, the cold and warm weights, snow, the tint, the
   grade and the aurora all see one warped sample (`BiomeClimateTests.EveryClimateReaderSeesTheOneSample`).
   Never warp anywhere else and never add a second sampler.
9. **The climate warp is bounded:** a unit step in the world moves the warped sample by at most 2
   (a Lipschitz bound on `ClimateWarp.DomainWarp`, `BiomeClimateTests.TheWarpStretchesTheClimateBoundedly`),
   so it can at most halve a band, and its displacement at the origin is exactly zero. Invariant 4 is
   the tighter limit in practice: the squeezed temperate band must still hold the load radius.
10. **Ice is `SnowGenerator.SurfaceFreezes`** (over `IsFrozenWater`) on the near stamp and the river cascades
   alike, never a second freeze test; `PackIceColdStart >= SnowColdThreshold` and `PackIceColdStart <
   FreezeColdThreshold` (so the band exists), both asserted by `PackIceTests.IceThickensMonotonicallyWithCold`;
   sea snow implies sea ice and comes strictly later in the cold (`FrozenWaterTests.SeaSnowLiesInsideTheIceEdge`);
   lake and river ice never wears snow and Taiga water never freezes. The hot-spring test stays last inside it.
11. **Every relief term is neutral at highland weight 0:** `HighlandLift(0)` is exactly `0f`,
   `HillGain(0)` exactly `1f` and `MountainHeight(x, z, 0)` exactly 0, so land with zero weight keeps
   its old bits (`TerrainReliefTests.EveryReliefTermIsNeutralWhereTheHighlandWeightIsZero`). Insert
   any new relief term so that it, too, adds an exact `0f` or multiplies by an exact `1f` there,
   without re-parenthesizing the existing sums. The hashed peaks go one step further:
   `TerrainPeaks.WithMassif` and `WithLonePeak` return their input float itself wherever their term
   is 0, so land outside every site is bit-identical to the land without them
   (`TerrainPeaksTests.LandIsByteIdenticalOutsideEveryMassif`, `LandIsByteIdenticalOutsideEveryLonePeak`).
12. **Ranges rise only inside highlands** (`TerrainReliefTests.MountainRangesRiseOnlyInsideHighlands`),
   run along their cell's direction (`RangesRunAlongTheirCellsDirection`) and never switch cells
   abruptly (`TheRangeFieldNeverSwitchesCellsAbruptly`); the relief is a pure function of position and
   seed (`TerrainReliefSeedTests.TheReliefIsAPureFunctionOfPositionAndSeed`).
13. **The relief fades out within `ReliefSpawnClear*`:** the highland weight is exactly 0 wherever
   `SpawnClear` is (`TerrainReliefTests.TheHighlandWeightIsAUnitWeightThatVanishesAtTheSpawn`), and
   through it every range, massif and lone peak (each term is exactly 0 wherever `SpawnClear` is,
   checked before any other read, and no site's center lies inside it); a future large feature uses
   the same clear.
14. **A site's acceptance never reads `LandHeight`.** A massif reads only `ReliefLandHeight` and the
   climate, a lone peak only `PreFeatureLandHeight`, the massif term and the climate, so neither
   cache factory can recurse into its own kind (passing lone peaks on in the profile a peak factory
   reads would). Lake acceptance reads `LandHeight` and may therefore depend on the peaks, never the
   reverse. The verdict caches are cleared by `WorldSeed.Apply` (`TerrainPeaks.ResetCaches`,
   `TerrainReliefSeedTests.TheSiteCachesFollowTheSeed`).
15. **Islands never touch the continent or the coast band.** Wherever the pre-island ocean weight
   (`BiomeClassifier.PreIslandOceanWeight`) is at or below `OceanShoreWeight`, `BiomeWeights` (every
   out), the massif and lone-peak terms and therefore `LandHeight` are bit-identical to the terrain
   without islands, **by construction**: `TerrainIslands.LandWeight` is exactly 0 there (checked before
   any read), the fold multiplies only when it is above 0, a site is accepted all-or-nothing on the
   pre-island weight (so a continental verdict is the old verdict) and an island site is scaled by that
   same exact-0 weight (`TerrainIslandsTests.NoColumnAtOrInsideTheShoreBandChanges`,
   `TerrainPeaksTests.ASiteNeverStraddlesTheIslandFold`,
   `TerrainPeaksTests.AnIslandSiteNeverRaisesTheShoreBandOrTheContinent`; against the tree before phase
   C, 0 of the 1170724 points of a ±20000 grid at stride 37 changed where the baseline ocean weight was
   at or below `OceanShoreWeight`, and no continental site verdict changed). The term is 0 within
   `ReliefSpawnClear*` (`TheIslandTermVanishesInTheSpawnClearing`), reads no height (so no site
   factory recurses through it), and never touches `ContinentNoise` or `SampleClimate`. The archipelago
   verdict is a stateless hash, so it added no cache site. **Not** claimed
   identical: chunk blocks and lake water near islands, since a tree batch grows every tree of its
   64x64 cell together and a continental lake's rim may reach island land (§11).
   **The archipelago shelf only lifts sub-shelf water.** `ArchipelagoShelf.Lift` returns its input float
   itself wherever the shelf weight is 0 (outside every ellipse plus `ArchipelagoShelfRimOutset`, in the
   spawn clearing, on a Legacy world) and at or above the local top, and never lifts past the top, which
   is always under water (`OutsideEveryFootprintTheFloorKeepsItsBits`,
   `TheShelfLiftsOnlyBelowItsTopAndNeverPastIt`, `TheShelfTopIsWadeableWater`), so island land and the
   floor outside the footprints keep their bits and the shelf grows no land.
16. **Great lakes touch only their footprint.** Every great-lake output (`GreatLakes.Sample`'s
   weight, guard and outflow, `NearAnyFootprint`) is exactly 0, its river level `SeaLevel` and its
   river bank `NoWater`, outside the accepted lobe discs grown by `GreatLakeRavineGuardBlocks` (by
   `GreatLakes.RiverReach` for a ramped lake) and within `GreatLakeSpawnClearRadius`, and
   `SampleSurfaceWater` returns the plain pond and river values there (the float expressions of the
   river carve reduce to the old ones at `SeaLevel`), so land elsewhere is bit-identical to the
   terrain without the tier, except for ponds that yield within pond reach of a footprint
   (`GreatLakeSiteTests.TheSampleIsZeroOutsideEveryFootprintAndNearTheSpawn`; against the tree before
   phase D, 0 of the 1168181 points of a ±20000 grid at stride 37 beyond that footprint changed, and
   against the tree before phase E, 0 of the 1164135 points beyond the ramped footprints plus the
   pond-yield ring, and 0 of 992 chunk columns wholly beyond them, changed).
   **Every bank stands at or above its surface** (`GreatLakeTests.GreatLakeBanksStandAtOrAboveTheWater`,
   `GreatLakeSiteTests.ASitesWaterSitsUnderItsRimAndOverItsFloor`), no river carves where lake water
   stands (`RiverShare`, `GreatLakeTests.NoRiverCarvesInsideAGreatLake`), and **no lake overlaps a
   massif or lone peak** (`GreatLakeSiteTests.NoMassifOrLonePeakStandsInAGreatLake`). The verdict reads
   the relief caches one way and is cleared by `WorldSeed.Apply` (`GreatLakes.ResetCaches`).
17. **A river ramp has one level and never leaks.** The river level is one function,
   `GreatLakes.RiverLevelAt`, read by the carve, `WaterLevelFor` and `WaterLevelAt` alike (so the
   stored `WaterLevel` and the flood agree); it equals the lake's surface at the
   shore, never rises away from the lake, reaches `SeaLevel` at the ramp's end and differs by at most a
   block between 4-neighbors (`GreatLakeRiverTests.TheRiverLevelStepsDownFromTheSurfaceToTheSea`,
   `NeighboringColumnsInARampDifferByAtMostOneBlock`, `AnOutflowNeverStepsUpAwayFromItsLake`,
   `GreatLakeTests.NoRampWaterStandsMoreThanABlockOverItsWetNeighbor`). A river reaching an elevated
   lake meets it at the lake's own surface (`GreatLakeRiverTests.AnElevatedLakeARiverReachesKeepsItsOwnSurface`,
   `GreatLakeTests.ARiverMeetsItsLakeAtTheLakesOwnLevel`). Dry ground beside ramp water is raised to the
   highest level a neighbor can hold (the bank-raise rule), so every ramp and outflow bank stands at or
   above the water (`GreatLakeTests.GreatLakeBanksStandAtOrAboveTheWater`, which covers ramp rivers);
   every sampled river and outflow point stands `GreatLakeRiverBankRise` over its level
   (`AnOutflowsGroundStandsOverItsLevel`), the outflow leaves through the low side of its lake
   (`AnOutflowLeavesThroughTheLowSideOfItsLake`, `AnOutflowCarriesWaterAwayFromItsLake`), ramps are
   ravine-guarded out to `RampLength + 1`, and the ramp and outflow checks read `LandHeight`,
   `RiverWeight` and the relief caches one way, so nothing recurses.
18. **Tablelands touch only their mask.** `TerrainShelves.WithTablelands` returns its input float itself
   wherever `TablelandMask` is 0, and the mask is exactly 0 on Legacy, within the Dynamic spawn clearing,
   at or past `OceanShoreWeight` (so the ocean floor is never raised) and at a full highland; the stair
   never lowers land, and the shore clamp after it holds masked land above the sea
   (`TablelandTests.TheTerraceNeverLowersLandAndIsTheInputItselfAtAZeroMask`,
   `TheMaskIsZeroInTheSpawnClearingOverTheCoastInHighlandsAndOnLegacy`,
   `TheMaskFadesInSmoothlyAndTheLandStaysAboveTheSea`). Hashed sites whose acceptance samples masked
   land are re-judged on the terraced land (§10's identity numbers).
19. **The coast warp moves only the continent sample.** `BiomeClassifier.CoastWarped` is called only by
   `PreIslandOceanWeight`; it shifts the sample by at most `CoastWarpMaxShiftBlocks`, exactly not at all
   inside `DynamicReliefSpawnClearStart` and in a Legacy world (`TerrainNoise.CoastWarp` is null there),
   and climate never reads it (`BiomeCoastWarpTests`). Every other channel, the island noises included,
   reads the unwarped (x, z), and invariants 13-17 hold on the warped weight as they did on the plain one,
   since each reads the ocean weight only through `PreIslandOceanWeight`.
20. **Uplands touch only their own land.** `DoubleHills.HeightDelta` is an exact `0f` outside its mask
   and on sea, desert, jungle, highland and wetland land; `EarthPillars.TopAt` is `int.MinValue` (and `Raise` the
   identity) off every pillar and in a Legacy world, and a pillar verdict reads `LandHeight`, never a
   pillar (`DoubleHillTests`, `EarthPillarTests`). A hill outcrop (`HillOutcrops.SiteAt`) is `OutcropSite.None` and
   `IsNear` false in a Legacy world, and its verdict reads the column heights, never a tree, boulder or log, so the
   trunk/boulder/log gates that ask it cannot recurse (`HillOutcropTests`). A big boulder cluster (`BigBoulders.SiteAt`)
   is `BoulderSite.None` and `IsNear` false in a Legacy world, and its verdict reads the column heights, the biome, the water
   and the structure, outcrop and pit footprints, never a tree, log or small boulder (`BigBoulderTests`).
21. **Winding lakes touch only their footprint and lower land outside their water.** `WindingLakes.Carve` returns its
   input float itself in a Legacy world, inside `WindingLakeSpawnClear` and past every accepted footprint (a reach's widest
   water plus `WindingLakeFlankReach`), and `Sample` returns weight and guard 0 there; on the flank the carve never raises
   land and never cuts it under `min(land, SeaLevel + 1)`, and the flank clears the terrain ceiling within its reach, so the
   cut never ends in a step (`WindingLakeTests`). The water stands at `SeaLevel` behind banks at or above it. The verdict
   reads only the climate, `ReliefLandHeight` and the massif, lone-peak and volcano verdicts, none of which sees the carve
   (it runs only in the profiles with lone peaks and knolls), so it cannot recurse; ponds and great lakes ask
   `NearFootprint` one way. `RiverShape` is the identity in a Legacy world.
22. **Rock-sided land stays in its place.** `LiftedLand.Apply` returns its input bit for bit off every block, in a
   Legacy world and wherever the desert, ocean, wetland or range fade is 0, and its verdict reads only the climate
   and the rock tower verdicts, which read only the climate (`RockTowers.IsNear`), so it stays off every tower
   (`LiftedLandTests`). A karst islet band is written only on a column whose water stands at the islet's level over its
   bed and that no other form has banded; its top is dry and its biome the coast's grass land, which
   `TerrainGenerator.FloraBiomeAt` also returns there; a Legacy world has none (`KarstIsletTests`).
23. **The frost shape stays on frozen land and its cracks stay dry.** `FrostTerrain.Apply` returns its input itself
   wherever the frost weight is 0, which holds off the frozen side of the Frozen line, under a Charred province and in a
   Legacy world, so only Frozen land (and its ocean fade) changes; a crack opens only on a column with no water level
   whose `CrackWaterClearance` square holds no water level and meets no hot spring (`FrostTerrainTests`).

24. **Wild massifs stay landmarks and hold their water.** `WildColumn.Apply` returns its input bit for bit off every
   massif and in a Legacy world, and never lowers land except into a tarn's bowl. The verdict reads only the climate,
   the range profile, the rock tower verdicts and `WildFreeLandHeight` (which leaves out this term and the lifted land),
   so it never recurses; every feature that must keep off a massif asks `IsNear`, one way. No massif column has ocean
   weight; every tarn water column is below its surface and each dry 4-neighbor stands at or above it (`WildMassifsTests`).
25. **A river at the coast line reaches the sea.** `RiverMouth`'s width, mask and strength are the exact identity at an
   ocean weight up to `MouthStart` and in a Legacy world (its climb at an ocean weight of 0), and grow seaward up to
   `MouthSeaStart`, so a channel that is wet where the ocean
   biome begins stays wet through the beach; past the line the carve only lowers ground and no lake is sampled. Anything
   new that raises an ocean column near land must refuse `WaterBodies.InRiverMouth` (`RiverMouthTests`).
26. **Craggy ranges are walkable and hold together.** The range and shelf terms return their input bit for bit off every
   site and in a Legacy world. A range's verdict reads only climate, the other ranges' and towers' verdicts, the river
   clearance, the lakes' climate prospects and `WildFreeLandHeight`; a shelf's reads `ShelfFreeLandHeight`. A ledge's grade
   and a shelf's skirt stay under one block per block. The hollow pass only removes rock below a solid roof and never
   changes a height (`CraggyRangesTests`, `FootShelfTests`).
27. **A trail is walkable and the clouds stay out of the rock.** Every trailed range has a trail from its foot to near its
   summit by single steps with room over it, whatever else worldgen lays there. Only a great range stands over the relief
   ceiling, and it stays under the sky's cloud sea; a craggy range without one in its place is bit for bit the same. The
   verdicts ask in one direction: craggy spots, great, craggy, mid (`TrailRangesTests`).
28. **A passage is walked straight through and its roof holds.** From foot to foot the floor changes by single steps with room
   over it, whatever chunk it crosses, and every roofed column keeps `PassageConfig.MinRoof` rows of whole rock. Off a passage's
   columns and in a Legacy world nothing changes. The verdict reads the finished land, the water and the other features'
   verdicts, none of which reads a passage: only what is placed later (structures, dens, outposts, trees, boulders,
   outcrops, ent sites) may ask `MountainPassages` (`MountainPassagesTests`).

---------------------------------------------------------------------------------------------------

### 10. Tests and verification

`OpenGLTest.Tests/WorldGen/Frost/FrostTerrainTests.cs`: the frost shape only on Frozen (or its ocean fade) land and
never in Legacy, the spiky ranges and blocky massifs with more than twice the plains' local relief (the ranges the
most), the massifs flatter-stepped than the ranges and sheerer than the plains, every open crack in the generated
heightmap with no water within its clearance (and the network held shut beside water), and determinism by seed. Shots
in `visual-examples/frost-terrain.json`.

`DesertMesaTests` follows a natural seed 1337 mesa across a chunk seam, checks that the
generated cap is bare rock of any kind on both sides with nothing solid on it, and checks that Legacy, the outer apron boundary and a same-seed reset
follow their contracts. The natural views are in `visual-examples/dynamic-desert-mesas.json`.

`OpenGLTest.Tests/WorldGen/Features/TablelandTests.cs` holds the tableland rules: a full mask puts every
height on a tread except across its riser, never lowers land and never inverts the stair; a zero mask
returns the input float itself; the mask is exactly 0 in the spawn clearing, at the shore weight, at a
full highland and on Legacy, fades in over at least about fifteen blocks, and masked land stays above
the sea; real tableland land (a forest and a desert heart on the default seed) sits on treads for at
least `1 - 2 * TablelandRiserShare` of its full-mask samples (83 % and 80 % measured); a bare desert
riser wears the strata bands. The shots are in `visual-examples/terrain-tablelands.json`. Identity
against the tree before the change (a ±20000 grid at stride 37, 1170724 points): 80755 have a mask
above 0; of the rest 259 changed, all within two grid steps (74 blocks) of a masked point, every one a
lone peak, knoll or massif whose acceptance sampled terraced land at its rim (their relief height is
unchanged); 23 of 300 random chunk columns changed.

* `OpenGLTest.Tests/WorldGen/BiomeTests.cs` holds the rules, all relational:
  `TemperatureRampsAreExclusiveWithATemperateBandBetween` (between the ramps a column classifies
  Forest when `SemiDryOf < 0.5`, Steppe otherwise), `HumidityRampsAreExclusive`, `TheDryAxisNeverClassifiesForest`,
  `DesertAndSnowAreNeverNearAndTheDryCorridorIsSteppeOrTundra`, `SteppeAndSavannaBothExistNearOrigin`,
  `AridWeightIsSmooth`, `BiomeBorderDitherFlipsCoherentPatchesNotSingleColumns` (with the binding-ramp
  label rule), `EveryTreeGrowsInItsSpeciesBiome` (every land biome a non-oasis species names must grow
  a tree in the window), `SurfaceWaterFadeHasClosedOnEveryDesertColumn`, and the origin rule
  (`OriginColumnIsForest`).
* `OpenGLTest.Tests/WorldGen/BiomeCoastWarpTests.cs` holds the coast-warp rules (Dynamic, three seeds):
  `TheWarpedContinentIsTheUnwarpedOneSampledWithinTheShift` (every shift within
  `CoastWarpMaxShiftBlocks`, the warped weight equal to the unwarped one at the shifted point, and the
  peak a real share of the bound), `TheWarpVanishesInTheSpawnClearingAndInLegacyWorlds` (exactly no shift
  inside `DynamicReliefSpawnClearStart` or anywhere in a Legacy world; the spawn column is dry, non-ocean
  land), `ClimateAndTheClimateWeightsIgnoreTheWarp` (the climate sample and the climate half of the
  weights are identical with the warp nulled) and `TheWarpedCoastlineIsMoreRaggedThanTheSmoothContour`
  (more shore crossings along one-block transects than the unwarped contour: 751 against 642).
  The shots are `visual-examples/coast-warp.json` (four temperate default-seed coasts).
* `OpenGLTest.Tests/WorldGen/BiomeClimateTests.cs` holds the climate-sample rules:
  `EveryClimateReaderSeesTheOneSample` (`ColdWeight`, `WarmWeight`, `Climate`'s warmth and wetness,
  `BiomeWeights` and `BiomeAt` all agree with one `SampleClimate` call, relationally) and
  `TheWarpStretchesTheClimateBoundedly` (the finite-difference Jacobian of `ClimateWarp.DomainWarp` and
  unit steps along both axes and both diagonals stay within a stretch of 2, the warp really stretches
  and shrinks somewhere, and it is exactly zero at the origin).
  Related: `BiomeTintTests` (`ClimateAgreesWithTheBiomeClassification`, `TheGrassDriesMonotonically`),
  `BiomeGradeTests`, `LakeTests`, `SnowCanopyTests`, `SceneryTests`, `CottonTests` (savanna only),
  `FoliageTests`, `DeadTreeTests` (`ItNeverSharesABiomeWithALeafyWorldgenSpecies`),
  `ClientWorldgenIsolationTests`.
* The tundra (phase 3): `SnowIceTests.FrozenGroundIsPermafrostOverStone` (relational: a stripped
  column's surface is never permafrost, nothing deeper than the 2-cell soil band is permafrost, an
  undisturbed soiled column never tops out in dirt or grass, with non-vacuity counts) and
  `SnowSettlesOnColdDryGround` (skips shrub columns); `FoliageTests.TundraShrubsStandOnPermafrost` and
  the per-cell ground rules of `FoliageStampsOnlyOnItsOwnGround` (snow over permafrost may become a
  shrub, snow over any other ground never does).
* Which water freezes: `OpenGLTest.Tests/WorldGen/Features/FrozenWaterTests.cs` (Dynamic):
  `LakeAndRiverIceNeverWearsSnowAndTaigaWaterNeverFreezes`, `SeaSnowLiesInsideTheIceEdge` (snow implies ice, snow
  strictly later in every column, a mixed cold bucket), `PermafrostLakesFreezeOneLayerOverLiquidWithoutSnow` (ice at
  the level, water under it, no snow over it, in generated chunks), `TaigaLakesAndRiversStayLiquid`,
  `TheFrozenSeaWearsSnowOnlyWhereTheRuleSays`; `visual-examples/frozen-water.json` (`VOXEL_TIME=294`).
* The pack ice (phase 4): `OpenGLTest.Tests/WorldGen/Features/PackIceTests.cs`:
  `IceThickensMonotonicallyWithCold` (no ice at or below the band, solid past it, a column never thaws
  as the cold rises, the knob ordering of invariant 10), `HotSpringsNeverFreeze`,
  `TheNearSeaCellAgreesWithTheRule` (generated sea cells are ice exactly where the rule says),
  `TheIceEdgeIsRaggedPatchesNotAContour` (one cold holds both ice and open
  water, neighbors agree well above independent coins, the ice share rises across the band); plus
  `SnowIceTests.ColdOceanFreezesAndWarmOceanStaysLiquid` in band form. `WaterRavineTests` and
  `LakeTests` check their fills only on columns at or below `PackIceColdStart`, where water is
  always open.
* The relief layer (phase A): `OpenGLTest.Tests/WorldGen/TerrainReliefTests.cs`
  (`TheHighlandWeightIsAUnitWeightThatVanishesAtTheSpawn`, `EveryReliefTermIsNeutralWhereTheHighlandWeightIsZero`,
  `MountainRangesRiseOnlyInsideHighlands`, `HighlandsStandAboveTheLowlands`,
  `TheTerrainStaysBelowTheCloudLayer`, `RangesRunAlongTheirCellsDirection`,
  `TheRangeFieldNeverSwitchesCellsAbruptly`), `TerrainReliefSeedTests.TheReliefIsAPureFunctionOfPositionAndSeed`
  (in the `Worldgen seed` collection).
  `WaterRavineTests.ARavineUnderAWaterBodyStaysWetAndFills` scans ±4096 now, since the highlands dry
  the rivers of its old window.
* The hashed peaks (phase B): `OpenGLTest.Tests/WorldGen/TerrainSitesTests.cs`
  (`CellRangeCoversEveryCellThatCanReachAPoint`, `ARolledCandidateLiesInsideItsCell`,
  `InwardWobbleNeverExceedsItsNominal`, `RimRangeBracketsEverySample`);
  `OpenGLTest.Tests/WorldGen/TerrainPeaksTests.cs` (`LandIsByteIdenticalOutsideEveryMassif`,
  `LandIsByteIdenticalOutsideEveryLonePeak`, `ASiteNeverLowersLand`,
  `TheSoftCeilingIsIdentityBelowItsKneeMonotoneAndBelowTheCeiling`, `AMassifsSummitStandsAboveItsRim`,
  `AMassifsCrownIsAPeakNotAPlateau`, `MassifTermsComeOnlyFromAcceptedSites`,
  `MassifSitesNeverCrowdEachOther`, `MassifSummitsStayUnderTheCloudLayer` (lone-peak cores too),
  `ALonePeakNeverStandsOnGroundThatFailsTheFlatnessTest` (with a positive control: a rolled
  candidate on rough ground really is rejected), `NoLonePeakStandsOnAMassif`,
  `LonePeakSitesNeverCrowdEachOther`); `TerrainReliefSeedTests.TheSiteCachesFollowTheSeed` (after
  every `WorldSeed.Apply` the cached verdicts equal the uncached builders, and the sites move with the
  seed; it is the only guard on the cache reset, since the relief fact passes without it); .
  `TerrainReliefTests.TheTerrainStaysBelowTheCloudLayer` now accepts the highest land in a highland,
  a massif or a lone peak.
* The islands (phase C): `OpenGLTest.Tests/WorldGen/TerrainIslandsTests.cs`
  (`TheFoldOnlyEverLowersTheOceanWeightThroughTheIslandTerm`, `NoColumnAtOrInsideTheShoreBandChanges`,
  `IslandsRiseOnlyWhereThePreIslandOceanWasPastTheShore`, `TheIslandTermVanishesInTheSpawnClearing`,
  `DeeperOceanNeverHoldsLessIsland`, `AnArchipelagoNeverLowersIslandLand`,
  `AnArchipelagoHoldsMoreSmallIslandColumnsThanTheSameWindowWithoutIt`,
  `AnArchipelagoRunsAlongItsDirection`, `IslandLandIsDryLandOfItsClimate`);
  `TerrainPeaksTests.ASiteNeverStraddlesTheIslandFold` and
  `AnIslandSiteNeverRaisesTheShoreBandOrTheContinent`;
  `TerrainReliefSeedTests.TheIslandTermIsAPureFunctionOfPositionAndSeed`; the Dynamic island relief in
  `OpenGLTest.Tests/WorldGen/DynamicIslandReliefTests.cs` (`TheIslandShareNeverLiftsTheLandAndStaysUnderItsBudget`,
  `AnOpenSeaIslandStandsNoHigherThanItsBudget`, `AFartherOffshoreColumnNeverHoldsLessIslandOrALowerBudget`,
  `TheWaterOffACoastHoldsFewerAndLowerIslandsThanTheOpenSea`), filmed before and after by
  `visual-examples/island-spikes.json` (`spikes_offshore`, `spikes_coast`, `spikes_vista`, `spikes_second`,
  `island_tall`).
* The archipelago shelf: `OpenGLTest.Tests/WorldGen/Ocean/ArchipelagoShelfTests.cs`
  (`OutsideEveryFootprintTheFloorKeepsItsBits`, `TheShelfLiftsOnlyBelowItsTopAndNeverPastIt`,
  `TheShelfTopIsWadeableWater`, `TheFootprintCullNeverDropsWeight`,
  `PastRimIsZeroOnTheRimAndGrowsAboutABlockPerBlockAcrossIt`, `InsideAChainTheDynamicFloorIsShallow`,
  `TheShelfSlopesBackToTheOpenOceanWithoutAWall`, `NoSeaStackStandsOnTheShelf`);
  `visual-examples/archipelago-shelf.json` (`VOXEL_TIME=200`) films the chain of cell (0, -4).
* The great lakes (phase D): `OpenGLTest.Tests/WorldGen/GreatLakeSiteTests.cs`, over the accepted
  sites of a ±16000 cell scan (`ASitesWaterSitsUnderItsRimAndOverItsFloor`,
  `NoSiteReachesTheSpawnClearing`, `AcceptedSitesNeverOverlap`, `ALakeStandsWhollyOnLakeGround`,
  `NoMassifOrLonePeakStandsInAGreatLake`, `AnIslandStandsAboveItsLake`,
  `TheRimWalkCoversTheDryShoreBand`, `TheSampleIsZeroOutsideEveryFootprintAndNearTheSpawn`);
  `OpenGLTest.Tests/WorldGen/GreatLakeTests.cs`, over the chunk columns of up to three real lakes (a
  river-fed ramped one and one with an outflow first, windows grown by each ramp) through
  `ColumnCache` (`TheStoredLevelIsTheLevelWaterLevelAtReports`, which pins the near water to the
  stored level, `GreatLakeBanksStandAtOrAboveTheWater` with `LakeTests`' leak rule over the lake
  and its ramp rivers, `NoRampWaterStandsMoreThanABlockOverItsWetNeighbor`,
  `NoRiverCarvesInsideAGreatLake`, `TheBowlIsDugDownToItsFloor`, `NoPondShareAGreatLakesGround` (the
  ramp and outflow count as lake ground), `ARiverMeetsItsLakeAtTheLakesOwnLevel` (renamed from
  `ARiverMeetsARiverFedLakeAtItsOwnLevel`), `AnOutflowCarriesWaterAwayFromItsLake`; oasis and
  hot-spring columns are skipped, as the checked column and as a neighbor, since they override the
  stored level by design); `OpenGLTest.Tests/WorldGen/GreatLakeRiverTests.cs`, over the accepted sites
  (`AnElevatedLakeARiverReachesKeepsItsOwnSurface`, `TheRiverLevelStepsDownFromTheSurfaceToTheSea`,
  `NeighboringColumnsInARampDifferByAtMostOneBlock`, `AnOutflowLeavesThroughTheLowSideOfItsLake`,
  `AnOutflowNeverStepsUpAwayFromItsLake`, `AnOutflowsGroundStandsOverItsLevel`);
  and the great-lake cells in `TerrainReliefSeedTests` (`TheReliefIsAPureFunctionOfPositionAndSeed`,
  and `TheSiteCachesFollowTheSeed`, which now also checks `GreatLakes.SiteAt` against `BuildSite`,
  ramp length and outflow length included).
  `TerrainGenerator.Compute` identity is not a test: it was a manual diff against a copy of the tree
  before phase D, and again before phase E (`PERF.md`).
* Visual: `visual-examples/terrain-shape.json` (`VOXEL_TIME=1090`, shortly after a sunrise, since the
  run lasts about eight minutes and outlasts the afternoon from 147; the origin valley, a
  forest highland, a range along and across its direction, an arid plateau, a highland border, a
  river wash, a range across a cell border from above, a far-LOD vista; then phase B's
  `massif_far`, `massif_flank`, `massif_summit`, `lone_peak` and `massif_lod_vista`, around the
  massif of cell (0, -4) centered near (1131, -4900) and the lone peak near (-2721, 3061); then phase
  C's `island_far`, `island_beach`, `island_knoll`, `archipelago_chain` and `island_lod_vista`, around
  the island near (4617, 4), the knoll near (5572, 20) and the archipelago of cell (2, 1) centered near
  (3776, 2601); then phase D's `great_lake_river` (since phase E the NE river stepping up from 0 to
  the frozen, river-fed lake of cell (4, 3) at its surface 7), phase E's `great_lake_elevated` (that
  lake from height, with stepped ramp channels on both sides), `great_lake_outflow` (down its outflow
  from the rim crossing near (5932, 4453), the levels descending 7 to 3) and `great_lake_inflow` (up
  the stepped west arm to the lake), `great_lake_lod_vista` (across the river-fed lake of cell
  (-6, -5), now at its own surface 2 with a 12-block ramp), and `great_lake_shore`,
  `great_lake_island`, `great_lake_bay` and `great_lake_height` around the rim-fed two-lobe lake of
  cell (-8, -8) near (-9341, -9791)). Phase E's shots all film (4, 3), the only nearby lake that is
  river-fed, ramped and has an outflow; it is frozen, so its steps read as snow-capped terraces (the
  unfrozen outflow of (-8, -8) runs under a closed oak canopy and did not read). It starts at
  `VOXEL_TIME=1090` (was 1160); to fit the phase D and E shots into daylight the waits were shortened
  rather than the start moved, so the last shot (about 1609) still lands before sunset. The island
  and great-lake vantages and the audit of the other scenarios (every teleport outside
  terrain-shape.json lies at least 4118 blocks outside a great-lake footprint, ramps included) are in
  its header:
  `biomes.json`'s `pack_ice`/`pack_ice_low` now have an island near (-1100, -2510)
  in or beside the frame; it was re-run, still reads, and carries a header note.
* Run: `dotnet test OpenGLTest.Tests/VoxelEngine.Tests.csproj -c Release` (needs .NET 10 SDK).
  Follow the repo test policy: assert
  rules/relations, never constants or content literals.
* Visual: `OpenGLTest/visual-examples/biomes.json` (forest, steppe, the steppe/desert and savanna/desert
  edges, savanna from above and under the stone pines, desert, the steppe/tundra transition, a
  high shot along the warped desert/savanna line, the tundra's shrubs and snags from low height and
  a cut where the permafrost band shows between the snow and the stone, and the pack-ice edge of a
  cold sea from height (`pack_ice`) and grazing over an open lead (`pack_ice_low`); a flying camera, its vantages from a headless probe
  that must be redone whenever the climate re-lays), plus `grass-tint.json`, `biome-grade.json`, `aurora.json`,
  `snow-sparkle.json`, `water.json`, all with `VOXEL_TIME=147` (`VOXEL_SCRIPT=<json>`); use
  `VOXEL_SPAWN=x,y,z` to jump to a biome. Nothing in-game prints the current biome; a quick headless
  probe is a test calling `TerrainGenerator.BiomeAt/BiomeWeights/Climate` over a grid (do not commit it
  as a throwaway; add a rule test).
* Docs: update the "Biomes" section of `docs/agents/biomes.md` and its Layout entries when you change behavior.

---------------------------------------------------------------------------------------------------

### 11. Known quirks / limits (things the next model may want to change)

* **River country re-lays about half of every Dynamic jungle (2026-12)**: `JungleRivers` (noise offsets 641 province, 642
  arms, 643 ground, 644 plants; salts `RCLN`, `RCFL`) sinks the relief there and opens rivers across it; land where its weight is 0
  is bit-identical, as is Legacy. A Dynamic save regenerates its unmodified chunks with it, so an edited chunk in such a jungle can
  show a seam. A swamp may reach into land whose highlands it took. See "River country" in `docs/agents/biomes.md`.
* **Wide beaches re-lay some Dynamic coasts (2026-12)**: `WideBeaches` (noise offsets 801 stretch, 802 edge, 803 dune,
  804 grove) flattens stretches of warm, low sea coast into `Biome.Beach` and shoals the water before them; every other
  coast is bit-identical, as is Legacy. A Dynamic save regenerates its unmodified chunks with the beaches, so an edited chunk
  on such a stretch can show a seam. Shipwrecks (salt `0x5E8B`) come with them. See "Wide beaches" in
  `docs/agents/biomes.md`.
* **Hot springs re-laid as sulfur bowls (2026-12)**: a spring is a lobed bowl (or two) of radius 2 to 9.5 at the level
  of its lowest rim, with a bank that steps up from the water, a sulfur floor and no snow on its bank; a steep site
  shrinks or is refused, and one touching any surface water is refused (`HotSpringGenerator`, `HotSpringSite`). The
  hashed cells, chance and cold gate are unchanged, so the same cells hold springs, but every footprint changed shape:
  a save regenerates its unmodified chunks with the new springs, and an edited chunk at an old spring can show a seam.
  The same change adds the scorchlands' sulfur crusts (surface noise offset 225), hell's sulfur pockets and the dry
  caves' saltpeter and deep magnetite (Dynamic only), which a save shows on regenerated chunks only. Rule tests
  `HotSpringTests`, `SulfurDepositsTests`, `CaveMineralsTests`.
* **Nothing dry stands under the sea level beside the sea (Dynamic)**: an oasis or a meteor crater whose footprint,
  grown by one column, holds a sea column is refused (`WorldGen/Ocean/SeaReach`; on seed 304621033 59 of 759 oases and
  330 of 1,598 craters in a 30,000-block square met the sea, 13 of those oases with their pond under the sea level), and
  the ravine, canyon and crack cut fades out across `RavineShoreFade` of ocean weight before the ocean line instead of
  across the shore band past it, with `TerrainGenerator.ShoreCut` stopping a dry column's cut at the sea level beside a
  sea column. A Dynamic save regenerates its unmodified chunks with those coastal oases and craters gone and the
  ravines' coastal ends shallower; an edited chunk there can show a seam. Legacy is unchanged. Rule test
  `SeaEdgeTests`.
* **The oasis mini-biome re-lays every oasis site, in both profiles** (`OasisGenerator`, `OasisFlora`): the old disc
  (a round 2-block pond in a 6-block grass ring) became a lobed pond in a ~34-block footprint with its own column shape,
  grass mark, cave-entrance damping, tint wetness and flora stamp, and an earlier site within two footprints now
  rejects a later one. A save made before it regenerates its unmodified chunks near an oasis with the new site (and the
  odd site gone); an edited chunk can show a seam. Legacy changes only at oasis sites (`LegacyGenerationMatchesFrozenEaMaster`
  already failed on this branch's base before the change, at chunk 28,51, so it says nothing about the oasis). The
  palm's longer frond reach raised `LeafDecayManager.ScheduleReach` to 6. The desert flora (`DesertFloraGenerator`)
  skips every `OasisGenerator.IsOasis` column, so the green ring carries only the oasis's own flora.

* **Water freezing is keyed on the stored biome** (`SurfaceFreezes`): taiga and temperate lakes and rivers thawed, tundra
  lake ice and the frozen sea's fringe lost their snow, so an old save regenerates its unmodified chunks that way and an
  edited chunk can show a seam. Where the frozen/taiga ecotone dither splits a lake, the ice ends along the dither's
  coherent patches; a step between a frozen and an open reach keeps the cascade rule (ice fall where the lower reach
  freezes, a spill under the lid where only the upper one does).

* **The desert life zones re-lay every Dynamic desert** (`Desert/DesertZones`, `DesertSkeletons`): the eased dune
  profile reshapes every sand sea's dunes, the dead-sand ridges raise the open desert, the red ground recolors the
  lively stretches, the flora and saguaros moved into the zones, and skeletons are new. A Dynamic save made before them
  regenerates its unmodified desert chunks in the new shape, and an edited chunk can show a seam. Legacy is untouched.
* **Irregular rivers and winding lakes re-lay every Dynamic river and many valleys** (`RiverShape`, `WindingLakes`): the
  second meander warp moves every river's course and the new big-river mask range grades more of them big, so a Dynamic
  save made before them regenerates its unmodified chunks with the rivers in new channels, and the winding lakes cut new
  gorges; an edited chunk can show a seam. Legacy is untouched. A winding lake's flank is steepened by its bays (the
  water's edge moves with the bay noise, so the distance past it can change faster than a block per block); mountain
  walls that the range terrain makes bare rock stay bare, so a gorge through an extreme range has striped rock walls
  rather than forest.

* **River mouths re-lay the coasts where a river arrives** (`RiverMouth`): a Dynamic save made before them regenerates its
  unmodified chunks with the channel cut through the beach, while a chunk saved with an edit keeps its old strip of beach
  and can still dam the mouth or show a seam. About 7 % of the dry beach columns became channel in a numeric model of the coasts.
  Legacy is untouched, so its rivers still stop at the beach.
* **Charred lava rivers re-lay the volcanic province** (`WaterBodies.IsLavaRiver`): rivers used to dry out before the
  Charred line (the retired `CharredRiverGate`), so a Dynamic save made before them regenerates its unmodified
  Charred and fringe chunks with the river channels, valleys and lava, and its snow line thins out across the
  province's fringe (`CharredSnowFadeStart 0.2` to `CharredSnowFadeEnd` = line - ecotone band); an edited chunk there
  can show a seam. Volcano sites are unchanged (their verdict reads valley-free heights). Legacy is untouched.

* **Dynamic shores and offshore features re-lay every Dynamic coast** (`WorldGen/Coast`, see "Shores" in
  `docs/agents/biomes.md`): a Dynamic save made before them regenerates its unmodified coastal chunks with the new
  shore materials, cliffs and features, so an edited chunk by the sea can show a seam. Legacy is untouched.
* Only **three** climate inputs (continentalness, temperature, humidity) decide the biome; relief
  (`ReliefNoise`, §6) is a fourth, orthogonal input that shapes the height only and never the biome.
  No latitude-style gradient, no hills or mountains biome or swamp; badlands are relief (the desert
  tablelands, §6), not a biome. The steppe,
  the savanna and the tundra are plains through the arid weight, lifted plateaus inside a highland;
  there is no separate grassland height profile.
* **Extreme ranges re-lay their footprints.** Existing Dynamic seeds regenerate unmodified chunks inside a range
  (about 6 % of land) with the range, so a saved world shows a cliff at the edge of its edited chunks there. Any change
  to an `ExtremeRangeConfig` frequency, threshold or offset re-lays every range again.
* **Wild massifs re-lay their footprints.** Existing Dynamic seeds regenerate unmodified chunks inside a massif's reach
  with the massif, and the features it excludes (lifted land, lone peaks, knolls, massifs, ponds, lakes, arches, spires,
  volcanoes) vanish from around it, so a saved world shows seams at the edge of its edited chunks there. Any change to a
  `WildMassifConfig` cell size, chance, salt, offset or shape number re-lays every massif. A cold tarn freezes like any
  water; the steep faces show the cliff strata bands, and a cold massif's faces are mostly stone with snow on each step
  rather than solid snow (the snow layer sits on top of every column).
* **Craggy ranges re-lay their footprints.** Existing Dynamic seeds regenerate unmodified chunks on and round a range
  (about 4 % of land) and under a foot shelf, and the features that keep off a range vanish from there; the lifted land's
  chance rose from 0.7 to 0.85 with them, which adds blocks elsewhere. A saved world shows seams at the edge of its saved
  chunks there. Any change to a `CraggyRangeConfig` or `FootShelfConfig` cell, salt, offset or shape number re-lays them.
* **Trailed ranges re-lay their footprints.** The great and mid ranges, the craggy ranges a great one replaces and the
  features that keep off them change existing Dynamic seeds there, with the same seams. The great salt was picked so the
  default seed keeps its best known craggy ranges. Any change to a `TrailRangeConfig` cell, salt, try count or trail number
  re-lays them.
* **Rock towers re-lay their footprints.** Existing Dynamic seeds regenerate unmodified chunks under a tower (about 2 %
  of land) with the tower, so a saved world shows a cliff at the edge of its edited chunks there; the tree thinning round
  a tower changes the trees there too. Any change to a `RockTowerConfig` frequency, threshold, cell size, salt or offset
  re-lays every tower. A lake bowl or river valley may still cut into a tower's foot (both read the raised land).
* **Big water re-lays Dynamic water.** Existing Dynamic seeds regenerate their unmodified chunks with wider, deeper big
  rivers, pond islands and waterfalls (a new noise, offset 311), so seams appear at the edge of edited chunks there.
  Falls are mostly coastal and riverside: a pond sits on a flat rim by construction, so a cliff over a pond is rare. A
  slot's floor under the water may wear a grass top (the surface fill reads the point water test). Ponds on a steep
  slope fill only part of their bowl, so a small one can hug its island closely.
* **Funky terrain re-lays its patches.** Existing Dynamic seeds regenerate their unmodified chunks with the
  3D-density patches (`FunkyTerrain`), so seams appear at the edge of edited chunks inside a patch. Skylight under an
  overhang comes only from the side (seeded from the raised height, like a cave mouth); the cleanup fills every hollow
  deeper than `MaxAlcoveDepth`, so none is pitch black.
* **Funky spires re-lay their clusters.** Existing Dynamic seeds regenerate their unmodified chunks with the spire
  clusters (`SpireSites`, hashed sites, no new noise), so seams appear at the edge of edited chunks inside a cluster, and
  a cliff fall whose box meets a cluster's is dropped. A dense forest can hide a cluster's lower half.
* **Mega arches re-lay their sites.** Existing Dynamic seeds regenerate their unmodified chunks with the mega arches
  (`MegaArchSites`, hashed sites with salt 0x4D415243, no new noise), so seams appear at the edge of edited chunks under
  an arch; trees, ruins, towers, cliff falls and offshore features near an arch move out of its box. Every column an
  arch touches is sealed from the carvers, so a cave that used to run under it ends at its box. The vault centers of the
  largest arches keep skylight 8, and the vault top under the crown can dip toward 4, since the light comes only from
  the open sides. The 2026-12-20 variety pass re-rolled every arch's heading, legs, deck and top (same centers, a few
  sites now fail their gates), so an existing Dynamic world shows seams at edited chunks under an arch again. The
  arch vines grow down like any hanging vine (random ticks) and can reach the water after a while; a flat top reads as
  a level wall from the side.
* **The frozen wasteland re-lays the Frozen land (2026-12-20).** Existing Dynamic seeds regenerate their unmodified
  Frozen chunks with the new shape (noise offsets 881-893, salts `FROB`, `FRCR`, `FRBR`, `FRJT`), so seams appear at the
  edge of edited chunks there; hashed sites whose rims read frozen land (massifs, lakes) can move within a few blocks
  of it. No snow bridges span the cracks (a bridge would stand above the column's height, which the heightmap rule
  forbids outside the funky bands). The crack guard samples the water fields over a 9x9 square per crack column (a
  chunk shares them), about +9% on a frozen chunk's `Compute`.
* **The shattered scorchlands re-lay the Charred interior.** Existing Dynamic seeds regenerate their unmodified chunks
  past `ScorchConfig.StrengthStartProvince` with the wreck (noise offsets 401-410, hashed craters, sinkholes and forms),
  so seams appear at the edge of edited chunks there. Every generated lava cell is now walled in (`LavaPoolCrust.HoldsLava`),
  so an older lava lake or river cell over a cave opening regenerates as obsidian.
* **Worldgen anomalies re-lay their sites.** Existing Dynamic seeds regenerate their unmodified chunks with the anomalies
  (`AnomalySites`, hashed sites with salt 0x414E4F4D, no new noise): islands, ledges, pillars, needles, sinkholes, slot
  canyons, mushroom rocks and hollow hills appear in old land, so seams appear at the edge of edited chunks there, and
  ruins and towers whose box meets a site move away.
* **The sky's islands have a new shape (2026-12-27).** Existing Dynamic seeds regenerate every unmodified sky chunk (320..1120)
  with the organic islands and the rounded landmass plates (`WorldGen/Sky/Islands/`, `SkyPlateLand`); fewer cells roll a
  landmass. Sky ruins, waystones, citadels and some gardens move with them, so a player-built chunk up there shows seams at its
  edge. Legacy worlds are untouched (`LegacySkyIdentityTests`). The giant tier, the bigger sizes, the keels and the pockets that
  followed re-lay the same chunks once more: the great, middle and small islands keep their rolled places, but not their size, and
  those a giant or a bigger neighbor crowds move or go.
* **Rock monoliths re-lay their sites (2026-12-23).** Existing Dynamic seeds regenerate their unmodified chunks with the
  monolith groups (`MonolithSites`, hashed sites with salt 0x4D4F4E4F, no new noise), so seams appear at the edge of
  edited chunks there; an anomaly within its `LandmarkGap` of a group moves to another spot or cell, and ruins and towers
  whose box meets a group move away. Spires, arches and waterfalls do not move (the groups keep clear of them).
* **Desert rock formations re-lay their sites (2026-12-20).** Existing Dynamic seeds regenerate their unmodified desert
  chunks with the formations (`DesertRockSites`, hashed sites with salt 0x44524F4B, no new noise; the paint reads
  `ValueLattice` fields only): buttes, arches, wave rock and cave rocks appear in old desert, so seams appear at the edge of
  edited chunks there, and ruins and towers whose box meets a site move away. The formations keep clear of the anomalies
  (never the reverse), the oases and the desert sinkholes.
* **The funky features were made common (2026-12-13).** Lower funky-terrain thresholds (same mask frequency, so old
  patches only spread), smaller spire and arch cells with higher chances, wider stacked-hill tiers and denser outcrop
  fields re-lay those features in existing Dynamic seeds: new spires, arches and outcrops appear in old land (and some old
  ones move, their cells resized), patches grow, and an anomaly that now meets a spire's or an arch's gap, or a grown patch,
  moves to another spot or cell, so seams appear at the edge of edited chunks there.
* **Uplands re-lay their regions.** Existing Dynamic seeds regenerate their unmodified chunks with
  double hills inside the mask (and with whatever site whose rim samples land there) and with earth
  pillars in their fields (trees thinned there), so seams appear at the edge of edited chunks. The 2026-12-12
  stacked-hills rework (tiers, offsets 339 and 340, a wider mask) re-laid most temperate land again. The hill outcrops
  (branch boulders) do the same in their fields: their rock, and the trees, boulders and fallen logs they clear.
* **Rock-sided land re-lays its places.** Existing Dynamic seeds regenerate their unmodified chunks with the lifted
  blocks on grass land (and everything a lifted rim's height moves: lake and peak verdicts whose rim samples land on
  one) and with the karst islets in the shallow sea and the lakes, so seams appear at the edge of edited chunks there.
  Lakes are small in this world, so lake islets are few (eleven lake islets against about 470 sea islets within 4.2 km of the default seed's origin).
* **Sea cliffs re-lay their coasts.** Existing Dynamic seeds regenerate their unmodified chunks with the cliff
  coasts (`WorldGen/Coast/`, seed offsets 310-316, site salt 0x5C1F), so seams appear at the edge of edited chunks
  there; an arch headland also moves the ocean biome line (it folds into the ocean weight like an island). A worm or
  noise cave that meets a grotto's water is sealed at its wall at load; the dungeons and outposts do not ask
  `SeaCliffSites.Meets` (ruins and battle towers do).
* **Tablelands re-lay their regions.** Existing Dynamic seeds regenerate their unmodified chunks with
  treads inside the tableland mask (and with the lone peaks, knolls and massifs whose rim samples land
  there re-judged), so seams appear at the edge of edited chunks there. Desert walls now wear the strata
  instead of the desert echo's sandstone in their top `BiomeStone.ShallowDepth` blocks.
* **The coast warp re-laid every Dynamic coast.** Dynamic saves made before it regenerate their
  unmodified chunks on the new shoreline (up to ~63 blocks off the old one), so an edited chunk near
  the sea can show a seam; the spawn clearing and Legacy worlds are untouched. Tuning any
  `CoastWarp*` value or its seed offset re-lays the coasts again. The warp can fold a sliver of ocean
  weight inland or of land weight offshore, which reads as a lagoon or a sea stack near a coast.
* **Mesa save boundaries.** Legacy seeds keep the old terrain. Existing Dynamic worlds may
  show edges where previously saved or modified chunks border newly generated mesa columns.
* **Steep highland coasts.** The highland lift goes into the forest and dune profiles but not the
  ocean profile, so where a highland meets the sea the shore band lerps from lifted land down to the
  unlifted ocean ramp and the coast is steeper than a lowland one.
* **The relief re-laid out-of-highland mountains.** Ranges rise only inside highlands now, so every
  old mountain outside one is gone; land with zero highland weight is otherwise bit-identical (a
  ±20000 grid at stride 37: 544070 of 544070 eligible points). Existing saves regenerate their
  unmodified chunks there and inside the highlands, so seams appear at the edge of edited chunks.
  Scenarios that stood on a removed mountain were moved (the shared build patch to (157, 283),
  `grass-tint.json`'s mountain shots onto a range near (1050, 3635), `biomes.json`'s
  `tundra_permafrost` onto a ravine near (-1110, 806)).
* The range cells are an axis-aligned lattice under a jittered lookup: ranges in neighboring cells
  do not connect, they crossfade inside the blend band.
* **Hashed peaks (phase B):**
  * A massif or lone peak rejects every candidate whose center or nominal rim touches any ocean or
    desert weight, so none stand at a coast or at the desert border (and there are no sand
    mountains). The desert mesa variant is not implemented; it is listed under Open.
  * Massif summits are absolute (96..128), lower than the design's "120-200 above the local base":
    the trade for staying under the cloud slab without flat caps. Taller massifs need the cloud layer
    raised first.
  * `SoftCeiling` can still round a spur, or a massif's flank where it rides a high range, near 128..148;
    crowns stay below its knee by construction.
  * Accepted sites are at least their spacing apart, but the spacing is lowest-hash among raw
    candidates, so a rejected low-hash neighbor can suppress a site.
  * Rivers dry into washes on a massif or a lone peak (the forest-profile height crosses
    `RiverLowEnd`), and lakes reject rims that a peak raised, so lake counts drop near peaks.
  * Existing saves regenerate their unmodified chunks inside massif and lone-peak discs, so seams
    appear at the edge of edited chunks there; land outside every disc is bit-identical.
  * No scenario vantage moved: every `visual-examples` teleport farther than 1536 blocks from the
    origin lies more than 64 blocks from any massif or lone-peak term.
  * Cost: two `CellRange` scans per `LandHeight` call, about +7 % of `TerrainGenerator.Compute` on
    ordinary ground (`PERF.md`).
* **Islands and archipelagos (phase C):**
  * Ravines, rivers and lakes cut island land under the ordinary rules, so a river can take a small
    island down to `SeaLevel - RiverBedDepth`, and an island in a highland region takes the lift.
  * Tree batches grow every tree of a 64x64 cell together, so an island tree can change the
    continental trees of the same or a neighboring cell; and a continental lake whose rim reaches island
    land can be accepted or refused differently. Neither moves `LandHeight` on the continent: 0 of 529
    all-continental columns of a 1000-column sample changed in `TerrainGenerator.Compute` (`PERF.md`).
  * Many island-land components join a continental coast as peninsulas rather than standing alone:
    about 275 of the 556 components within ±8000 hold no continental dry land within 100 blocks.
  * The archipelago shelf (Dynamic) lifts the floor under every archipelago ellipse plus 160 blocks, so
    existing Dynamic saves regenerate those unmodified ocean chunks with a shallow floor, and seams appear
    at the edge of edited ocean chunks there. Its sea-stack gate removes the stacks that stood on it.
    Legacy worlds are unchanged.
  * Existing saves regenerate their unmodified ocean chunks wherever an island now rises, so seams
    appear at the edge of edited ocean chunks.
  * The Dynamic island relief re-lays every Dynamic island (lower, gentler, fewer near a coast): existing
    Dynamic saves show seams at the edge of edited chunks on and around islands. Legacy is unchanged.
    `S3aTerrainTests`' oasis-beside-a-core fixture moved to cell (-52, -42) when its old core (on an
    island just past the full-ocean line) shrank.
* **Great lakes (phase D):**
  * Existing saves regenerate their unmodified chunks inside every great-lake footprint (and where a
    pond near one now yields), so seams appear at the edge of edited chunks there; land elsewhere is
    bit-identical (invariant 16).
  * An elevated great lake (surface above `SeaLevel`) reflects against the single sea-level mirror
    plane (`RenderManager.WaterPlaneY`), the same approximation an elevated pond has.
  * Its shore gets beach sand only near `SeaLevel` (`IsBeachHeight`), like an elevated pond's.
  * A river-fed lake whose ramp cannot be kept (too long, crowding the spacing, or banks too low)
    still rests at `SeaLevel` (refused past `GreatLakeRiverFedMaxDrop`); none in the default seed's
    ±16000 box does.
  * A hot spring placed on a great-lake shore or inside a ramp overrides the stored level there
    (`Compute` applies oases and hot springs after the lake carve and the bank raise), and the column
    tests skip it; oases are desert-only and never meet a lake.
  * Discrete sampling (16-block rim, 32-block interior) cannot prove every bank dry; the bank-leak
    fact found none over the three tested lakes.
  * Cold great lakes freeze into the pack ice like any water, so a Taiga or Frozen one reads in game as
    a flat snow plain (four of the seven default-seed sites in ±16000).
  * Elevated lakes raise `MaxWaterLevel` in their chunks, so more chunks pay the fluid-wake border scan.
  * Cost: every column pays a `CellRange` scan and a roll per reaching great-lake cell (and every pond
    candidate the same again in `NearAnyFootprint`), about +5 % of `Compute` on ordinary land and
    +22..24 % inside a footprint (`PERF.md`).
* **Great-lake river ramps and outflows (phase E):**
  * Generated water stays all-source and static, so a ramp step between two wet columns is a
    one-block water ledge the fluid wake does not wake (the upper water's side cell is above the
    lower column's terrain top); it spills only once a player edit wakes it.
  * The noise river has no direction, so every arm of a river near a ramped lake steps down away from
    it; an upstream arm usually dries into a wash, since its lowland fade is measured above its own
    level. A river passing near a lake inside its ramp gets a stepped hump.
  * An outflow descends only while the ramp lasts and ends in a closed taper inside it (its length is
    capped at `RampLength - HalfWidth - 1`): it does not reach lower ground or the sea.
  * The bank-raise rule can lift a dry bank column a few blocks where the verdict's sampling missed
    low ground, leaving a small raised lip; it never leaks.
  * Lily pads and pack ice follow the stepped river levels (near and far agree, since both read the
    stored level), so a cold ramp reads as snow-capped terraces.
  * Ramp rivers above `SeaLevel` get no beach sand, like an elevated lake's shore (`IsBeachHeight`).
  * Formerly river-fed lakes re-laid with their own surface, floor and island, and ponds yield inside
    the wider footprints, so existing saves show seams at the edge of edited chunks inside ramp
    footprints; land beyond them is bit-identical (invariant 16).
  * Cost (`PERF.md`): `Compute` on ordinary land +0.9 % (within noise), +2.6 % inside a lake,
    +1.4 % on a ramp and +7.5 % in an outflow channel (about 0.02 ms per chunk column); an accepted
    ramped verdict about 2.1 ms warm, about 0.8 ms over phase D, once per cell.
* **Undithered borders:** only the desert line dithers. Forest/Steppe/Savanna borders share one grass
  fill and change only in tint, trees and flora, and the Taiga/Frozen line lies under snow, so neither is
  dithered: the tree line and the tint step follow a smooth contour.
* The semi-dry ramp is narrow (0.08 of humidity noise, about a quarter of the dry ramp's width), so the
  forest-to-steppe tint change is quick across a border. Widening it moves the origin (§3).
* The binding-ramp dither label is exact only inland; on a coast a mislabeled column is grass either way.
* Cold biomes have no height identity (same profile as forest). Desert and Ocean are the only ones with
  their own; height regimes come from the relief layer instead (highlands of any climate, §6), and
  from the hashed massifs and lone peaks (§6), which stand only on forest-profile climate.
* Temperature noise is 1 octave at 1/5500: climates are enormous (borders are far apart). Humidity is
  1/1700, so humidity varies ~3x faster than temperature; most border crossings are humid flips. The
  climate warp bends every climate border over a wavelength of about 1400 blocks; it is low frequency
  on purpose (the stretch bound and the desert/snow separation limit how much it may squeeze), so a
  border wanders rather than frays. Only the desert line is also dithered at the block scale.
* **The warp re-laid every seed.** Phase 2 (the warp, and `TemperatureFrequency` going from 1/4500 to
  1/5500) moved every climate border except at the origin; existing saves regenerate their unmodified
  chunks under the new climate, so old worlds show seams of biome, height and tint at the edge of their
  edited chunks.
* The origin is Forest only because its raw climate is exactly 0 (§3); spawn is additionally forced to a
  forest valley (relief clear `ReliefSpawnClear*`, which also keeps massifs, lone peaks and islands away, +
  lake spawn-clear radius 72).
* Ocean is mob-free by the biome gate; other biomes use ordinary ground rules (`MobSpawner.SpawnsMobs`).
* The snow line (0.55), the pack-ice band (0.6..0.72) and the Taiga line (0.70) overlap; see §6.
* The pack-ice band re-laid cold water: existing saves regenerate their unmodified chunks under the
  band rule, so cold seas and lakes can show seams of ice against open water at the edge of edited
  chunks.
* Existing saves regenerate unmodified chunks under the new rules, so seams appear beside edited areas.
* Tree biome lists are lowercase enum names; an unknown name fails at content load.
* **The shrub-over-snow exception.** Every surface stamp writes into air only, except one: a tundra
  dead shrub replaces the snow cell `SnowGenerator` (which stamps before the foliage) laid over
  permafrost. It is confined to permafrost ground; snow over stone, sand or grass is never replaced.
  The snow cell's state byte is 0, so nothing else needs clearing.
* Side effects of permafrost replacing the Frozen stone top: the rare pebble that could land on a
  Frozen stone top where the snow cell was skipped at a chunk border (a surface at local y 15) no longer
  appears, since permafrost has no `pebbleWeight`; and ore veins (malachite, coal), which replace only
  stone hosts, no longer reach the top 2 soil cells of a Frozen column.
* Existing saves: unmodified Frozen chunks regenerate with permafrost, edited ones keep their old rock
  tops, so seams appear at the edge of edited tundra.

---------------------------------------------------------------------------------------------------

### 12. Cave biomes

The overworld's carved caves are dressed by a 3D cave biome field that sits under the surface
biomes rather than beside them: the upper caves echo the frozen or desert land above them, and the
deep caves drift into three sub-biomes of their own. The as-built detail, the knobs and the measured
costs are in `docs/agents/biomes.md` ("Cave biomes") and `PERF.md` (Reference, "Cave biomes"); the mobs are in `docs/agents/realm-mobs.md` ("Cave mobs")
and the chests in `docs/agents/player-systems.md`.

* **Model.** `CaveBiome` is its own enum, never `Biome` (whose ordinals ride the column codecs). One
  rule, `CaveBiomes.Classify`, reads three 3D noises blended on a stride-8 lattice (seed offsets
  179-181, §7), the cell's y, its depth under the column top and the column's **stored, dithered
  surface biome**. That last read is the one link to the surface biomes: changing how Frozen or Desert
  classify, or the desert dither, re-lays the echo caves.
* **Bands.** Echo: a Frozen column's caves are FrozenEcho and a Desert column's DesertEcho, from a
  jittered cover under the column top down to the wavy `CaveEchoBottomY` line (-200 plus a drift);
  every other column's are plain. Under the echo, the selector picks Crystal, plain or Fungal, and
  MagmaDeep takes over under the wavy `CaveDeepTopY` line (-264 plus a drift). Nothing at or below
  `BarrierTopY`, so the barrier and hell are untouched; `LayerBandTests` holds the order.
* **One map.** `CaveBiomes.Fill` writes `CaveBiomeMap` once per chunk, right after the column fill;
  every consumer (cave shape, ore richness, exclusive ores, palette pass, underground ruin chests)
  reads it, and the point query `CaveBiomes.At` equals it bit for bit across every seam.
* **Palettes.** The palette pass rewrites only cells that are exactly `stone`, so ores, pockets, pools
  and plants survive. Every palette block is reused (no new content id) and is solid, opaque and
  occluding; ice, sand, gravel and basalt are excluded on purpose.
* **Shape.** `CaveShape` gives crystal bigger cheese rooms, fungal wider spaghetti tunnels and the
  magma deep both, each boost scaled per region by NoiseCaves' ninth channel (seed offset 182), plus a
  worm radius factor at the node center. Plain and frozen echo use regular carving; DesertEcho uses elongated tunnels and separated large rooms (issue #10).
* **Ores.** `CaveRichness` shifts the Y-band ores' thresholds per cave biome (negative richer), keeping
  the stamp equal to the point query; `CaveOres` adds amethyst (crystal), jade (fungal) and cinnabar
  (magma deep), seed offsets 183-185, in plain stone of their own biome only.
* **Atmosphere.** `CaveClimate` and `CaveAtmosphere` ease in each biome's fog, ambient tint and drifting
  motes from the eye's cave biome, which an authoritative world computes (`EyeCaveBiomeProbe`) and the
  server sends in `PlayerStatus` (protocol 28), since a client has no seed.
* **Mobs and loot.** One mob per sub-biome (shardling, sporeling, magmaborn; protocol 29), a cave spawn
  search filtered by cave biome, and underground ruin chests that roll a table of their own cave biome;
  see `docs/agents/realm-mobs.md`.
* **Cost.** Cumulative against the pre-cave-biome build, on the deep band (the chunks between the echo
  line and the barrier, the most affected class): +27% warm with optimized code after CB-5's row fast
  path in `CaveBiomes.Fill` (+41% before it), +54% on the default probe, whose few calls run mostly
  tier-0 code; echo caves +5%, other underground chunks within noise. The tables are in
  `PERF.md` (Reference, "Cave biomes").
* **Tests.** `CaveBiomeTests`, `CaveShapeTests`, `CaveOreRichnessTests`, `CaveOreTests`,
  `CaveBiomeSpotTests` (prints a spot per biome for `visual-examples/cave-biomes.json`), `LayerBandTests`
  and `StampGateTests`.
* **Known gaps.** Hard vertical edges in rock where the stored column biome flips between Frozen or
  Desert and anything else; frozen and desert cliffs deeper than the cover wear the echo stone; cave size and ore richness step hard at biome borders, like the palette;
  the exclusive ores have no use yet; existing saves regenerate their unmodified cave chunks, so seams
  show at the edge of edited chunks.

---------------------------------------------------------------------------------------------------

Issue #10 expands frozen echo materials with bounded 3D ellipsoid sites (`CaveEchoVolumes`, hash salt 0x5E80; no new noise). This deliberately changes newly generated underground material; modified chunk snapshots and the world format are unchanged.

Issue #10 sandstone now shares the frozen 3D echo volumes and seed-aware site cache; no new surface biome, content id, noise or save version.

Issue #10 desert pockets use hash salt 0x5E81; elongated tunnels reuse seeds 111/112 on separate world-aligned sample channels.

Issue #10 sparse cave fluid groups use hash salt 0x5E82 (one or two candidates per 64-cube); offset 94 is retired with the old water patch mask.

PR13 comment345 natural cave lava plans retain hash salt 0x5E83. Bounded floods fill connected depressions in completed terrain at a flat source level, rejecting spills/unknown bounds without constructing support; deeper sites admit larger pools. Desert sites retain salt 0x5E81 with broader size/aspect/depth variation and coherent bounded inward/outward wall detail. These changes intentionally re-lay newly generated cave fluids and desert geometry for existing seeds; modified saved snapshots and save/wire formats are unchanged. See `docs/agents/architecture-and-worldgen.md` and `biomes.md` for planning bounds and geometry rules. No new noise offset is consumed.

Cave chambers (branch cave-shapes, 2026-12-24, Dynamic only): hashed sites use salts 0x6C01 (candidate), 0x6C02 (pair
link roll) and 0x6C03 (layout); the field's value lattices use salts 0x6C10-0x6C14 (warp x/y/z, wall detail, floor roll).
No noise offset is consumed. Dynamic worlds also lose the noise caverns and fade every noise cave out over the 56 blocks
above the barrier (`CaveBarrierFade*`). This re-lays the underground of every Dynamic seed (untouched chunks change,
edited chunks keep their saved shape); Legacy is unchanged.
