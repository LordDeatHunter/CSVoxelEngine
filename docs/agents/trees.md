# Trees

The tree species schema and the tree growth engine, rasterizer, worldgen, leaf decay, felling and reactive growth.

### Tree species schema (`assets/data/trees/<species>.json`)

One file per species; the file name is the species name (`TreeSpeciesRegistry.ByName`, which
`DEV_STUDIO_SELECT` and the `grow` op match). `ContentRegistry.Load` reads the folder **after
the blocks** (`TreeSpeciesLoader.LoadTreeSpecies`; a missing folder is an empty registry), compiles each file through
the pure `TreeSpeciesCompiler.Compile` (DTO `TreeSpeciesDefinition.cs`) into an immutable
`TreeSpecies`, and every error starts `Tree species '<path>'`. Block references take an optional
`block/` prefix and never resolve to an item. Thirteen species ship: `oak` (the forest; its Dynamic-only variant `violet_oak` owns its wood `violet_oak_log` (oak bark, so `ForBlock` resolves felling, growth and decay to it) and carries untinted violet `violet_oak_leaves`, weight 0.05 against the oak's 1), `spruce` (the
taiga; the `tiered` logic: a tall narrow cone of closely stacked, uneven one-leaf-thick tiers of short level arms drooping low down, a leaf spire on the leader and root flares), the leafless `cactus` (the desert), the leafless `dead_tree` (the desert, the frozen
plains and the steppe, which borrows the oak's wood — `TreeSpeciesRegistry.ForBlock` resolves a
shared wood to the leafy owner, so the growth item never turns an oak into a snag) and the sparse
`stone_pine` (the savanna, its umbrella crown an acacia stand-in) generate in the world, and in Dynamic
worlds the `baobab` stands among the stone pines as a rare landmark (weight 0.35 against the pine's 1,
`worldgen.landmarkSpacing` keeping two baobabs apart, `maxSlope` 1 for flat ground: a massive five-block
bottle trunk under a small flat crown of stubby limbs, `visual-examples/baobab-savanna.json`); the `palm`
generates only on an oasis's green ring (`worldgen.oasis`, thinning out with `OasisGenerator.PalmShare`), a slim leaning trunk under a `frond` crown; and the hell's `fungal_tree`
and leafless `charred_tree` have no `worldgen` block either: `HellTrees` plants them from the hell
biome palettes (see "Hell flora"); nor do the sky's broad `sky_oak` and glowing `crystal_tree`, which
`SkyTrees` plants from the sky biome palettes (see "Sky biomes"). The jungle has three: `jungle_tree`
grows only under Legacy (its frozen output), while Dynamic grows the `mahogany` canopy tree (umbrella
growth, a ~20-block bare trunk on buttress fins, about 32 tall) and the emergent `jungle_giant` (oak
growth, about 45 tall), both hanging `jungle_vine` under their crowns; each owns its wood, leaves and
stump. The Dynamic wetlands have two: the `swamp_oak` (a dark, low oak hung with `hanging_moss`) and the wading
`mangrove` (a short trunk standing in up to `wadeDepth` water on arching `prop_roots`, a low dense crown, leaves dropping
the `mangrove_propagule` that plants it), each with its own wood, leaves and stump. The `magic_stalk`, grown only from a magic bean and fed with ash, climbs to an absolute ceiling under the sky
islands (see "The magic stalk" below). Seventeen species ship in all. See
`### Trees` for what the fields drive.

| field | default | meaning |
|---|---|---|
| `wood` | required | the wood block; must use `renderer: "tree_wood"` and must not be a fluid. Two species may share one wood only if they agree on `thickness.rim` |
| `leaves` | none | the leaf block (not the wood, not a fluid). Omitted means a leafless species (cactus), and then `leafCluster` must be omitted too; present means `leafCluster` is required. A leaves block is what `TreeGenerator.IsLeaf` answers for, and so the block whose state byte is a `LeafState` |
| `growth.logic` | required | the registered `IGrowthLogic` direction chooser (`GrowthLogicRegistry`): `oak`, `conifer`, `cactus` (a saguaro pitchfork: each arm leaves the stem level for `CactusGrowthLogic.ArmRun` cells — a pure hash of position, height and side, no RNG draw — then climbs straight up as a prong parallel to the stem and below its top, on distinct sides at least `ArmSpacing` apart), `umbrella` (stone pine: inside `UmbrellaGrowthLogic.BareReach` of the trunk column a limb never forks and climbs as a bare staircase, at most `LimbsPerTrunkNode` limbs a trunk node on distinct sides, so the `pad` leaves sit only at the outer limb ends), `baobab` (`BaobabGrowthLogic`: an unbranched trunk up to its own `TrunkTop`, a share of the tree's rolled energy and never under `lowestBranchHeight`, so a stronger tree stands taller, forking only on its top cell; the limbs then spread outward, never back toward the trunk column, at most `LimbReach` from it (its `MaxSpread`) and climb at most `CrownRise` over the trunk top, so the crown is flat and far wider than deep), `stalk` (the magic stalk, see "The magic stalk"), `palm` (`PalmGrowthLogic`: one unbranched trunk that leans by up to `MaxLeanSteps` single sideways steps, the first at `lowestBranchHeight` or up to two cells above, the next three then four cells further up, alternating between two neighboring sides so a lean can run diagonally, and none within `StraightTop` of the top, so the crown sits on a straight leader; the step count, side and start are a pure hash of the root cell (a quarter of palms stand straight), a blocked step grows straight up instead, and an existing child is always followed, so `FromWorld` regrows the same trunk) or `tiered` (the spruce, `TieredGrowthLogic`: a straight trunk that branches only at tier heights, each tier a hashed set of short level arms on distinct sides, longest at the lowest tier (scaled with the tree's height through `spread`, capped by `maxArm`, so a tall tree is a broad cone and a short one a small one) and shrinking linearly to one block at the top (or under a bare `spike`), with small gaps between tiers where the trunk shows; a long arm's last cell droops one block, the one downward step any logic takes (`IGrowthLogic.MayDescend`, honored by `TreeGrower.MaskBlocked`), and only over `TreeGraph.FeatureLevels`, so `FromWorld` never reads a drooped tip as a feature and `ReachOf`'s down bound holds; every choice is a pure hash of the root cell and the tree's energy (`TreeTiers`), never an RNG draw, so worldgen, reactive growth and a tree rebuilt by `FromWorld` agree; an arm closes once its run is done or its next cell is blocked, so a mature tree is complete and ash grows it no further) |
| `growth.signalEnergy` | required, >= 1 | the energy a growth signal starts with: one per step out from the root, so it bounds the tree's reach. Each tree also rolls its own energy, clamped to 1..this (`IGrowthLogic.TreeEnergy`) |
| `growth.upProbability` | required, >= 0 | weight of growing straight up against the four sideways choices (weight 1 each) |
| `growth.tiers` | required for `tiered`, refused otherwise | `TreeTiers`: `gap` `[min, max]` (min >= 1) rows from one tier to the next; `arms` `[min, max]` (1..4) arms a tier; `spike` `[min, max]` (>= 0, default none) bare rows at the top of the trunk, hashed per tree; `maxArm` (>= 1) and `spread` (0 < s <= 1) give an arm at height `h` a length of `round(min(maxArm, E * spread) * (top - h) / (top - lowestBranchHeight))` less a hashed 0 or 1, at least 1, where `top` is `E` less the spike (no arm at or over `top`); `droop` (>= 0, default 0 = none) the shortest arm whose last cell hangs one block lower; `twigChance` (0..1) that an arm cell sprouts a one-cell twig sideways; `heightVariation` (0..1) lowers the tree's energy by up to that share of `signalEnergy`, from short bushy trees to tall slender ones |
| `growth.lowestBranchHeight` | required, >= 0 | height above the root below which nothing forks; a `buttress` species needs >= 1 |
| `growth.maturitySteps` | required | `[min, max]`, `1 <= min <= max`: the pulse count a tree grows to maturity, rolled per tree |
| `growth.maxY` | none | an absolute world-y ceiling: the grower masks every direction into a cell above `TreeSpecies.CeilingFor(rootY)` (`TreeGrower.MaskBlocked`), so a tree rooted high grows less, never a height over its root |
| `growth.minHeight` | 0 | >= 0: rows over its root a tree may always reach, so a root at or over `maxY` still grows a stub (`CeilingFor` = max(`maxY`, root + `minHeight`)) |
| `growth.feedPulses` | `AshGrowthPulses` | >= 1: the pulses one ash use feeds the tree (`WorldItemUse.Grow`) |
| `growth.overgrows` | none | a tag (`data/tags`, checked at load) of blocks reactive growth grows through, replacing them (`TreeSpecies.Overgrows`, read by `WorldTreeSpace` and the writer's `IsOwnGrowable`): the stalk's `magic_stalk_overgrows` holds `cloud_block`, so it breaks through the solid clouds and the cloud sea |
| `growth.overgrowsWater` | false | the species grows through the sea fluid: worldgen stamps its wood into water and reactive growth replaces water (`TreeSpecies.Overgrows`); needed by `worldgen.wadeDepth` |
| `growth.overgrowsFoliage` | false | reactive growth also replaces other trees' non-persistent leaves and placement-replaceable cover (grass, flowers, snow layers); never another tree's wood, so no crown is orphaned |
| `thickness.tipPx` | required, 1..16 | diameter of a branch tip in pixels |
| `thickness.pipeExponent` | required, finite > 0 | exponent of the pipe model that sums child diameters into the parent's |
| `thickness.maxPx` | required, `tipPx`..128 | largest diameter in pixels; past 16 a node is a full cube, and from 48 a trunk node grows shells (wide trunk) |
| `thickness.girthProfile` | `[[0, 1]]` | `[[height01, multiplier], ...]` along the tree's height: heights start at exactly 0, strictly increase within 0..1, multipliers > 0 (`TreeGrower.Girth`) |
| `thickness.trunkShape` | `circle` | `circle` or `square` (`TrunkShape`): a wide trunk's block footprint |
| `thickness.rim` | `block` | `block` or `pixel` (`TrunkRim`): `pixel` bevels the outer shells of a wide trunk with pixel-stepped quarter-rounds |
| `thickness.solidLimbs` | false | a growth node off the trunk chain inside a wide core's footprint (a limb leaving the trunk at a core's height, swallowed as the trunk widened) rasterizes as a full cube and carries the shells beyond it (`TreeRasterizer.Engulfed`), so the trunk shows no notch; off keeps every other species bit-identical |
| `leafCluster.spire` | 0 | 0..`hydration - 1`: a leader tip (a live tip grown straight up, `LeafCluster.IsLeader`; the world reads its stored parent offset) also carries a one-wide column of this many leaves above it (`LeafCluster.InSpire`), the spruce's leaf spire. One rule for the rasterizer, reactive growth (`TreeGrowthWriter`) and decay (`TipHydration` builds its offset table for a leader and drops the spire for any other tip); `TreeSpecies.LeafReach` (the larger of radius and spire) bounds the scans, `ReachOf`'s up bound and the decay schedule reach |
| `leafCluster.shape` | `blob` | `blob`, `cone`, `pad`, `fan`, `spray` or `frond` (`LeafClusterShape`; a frond is a palm crown: a plus-shaped cap a level over the tip, eight one-cell-thick arms along the axes and the diagonals (a diagonal arm reaches two thirds as far) that arch up a level, run out level and then droop a level a block, the far end hanging two cells deep, out to radius `r` (`LeafCluster.FrondProfile`, fixed per run so the shape is nested in its radius); its hydration falls by horizontal Chebyshev distance (`LeafCluster.Distance`) instead of Manhattan, so a radius-5 frond with hydration 6 still feeds its drooping tips; a spray is a diamond of radius `r` at the tip's level and of `r - 1` one level above, nothing below, so a spruce tier stays one leaf thick; a pad is a flat cap on the tip: a disc of radius `max(1, r - 1)` at the tip's level and one of radius `r` above it, nothing below, so the limb under it stays bare) |
| `leafCluster.radius` | required, 1..8 | the full cluster radius in blocks around each live tip, reached once the trunk is thick enough (see `minRadius`) |
| `leafCluster.minRadius` | `radius` | 1..`radius`: the cluster radius of a tree whose root is 1 px. The tree's one radius (`LeafCluster.ClusterRadius`) runs from this up to `radius` with the root cell's diameter, so a young tree wears a small crown; the default means no scaling |
| `leafCluster.fullRadiusPx` | 16 | 1..`min(maxPx, 16)`: the root diameter in pixels at which the cluster reaches `radius`. Capped at one block because that is the most the wood state byte stores, so a wide-trunk species whose girth passes a block at its first pulse (the baobab) sets no `minRadius` and never scales |
| `leafCluster.hydration` | required, 1..7 | hydration a leaf right at a tip gets (`LeafState.MaxHydration` is 7); it falls by one per Manhattan step, and a leaf needs at least 1 to exist |
| `leafCluster.tipMaxPx` | required, 1..`maxPx` | the thickest childless wood (in pixels) that still counts as a live tip and grows a cluster |
| `fruitLeaves` | none | `{ "block", "share" }`: a second leaf block scattered through the crown (needs `leaves`; not the wood, the leaves or a fluid), the apple tree's fruiting `apple_leaves` among its plain `apple_tree_leaves`. Each leaf cell is the fruit block with a chance of `share` (0..1) weighted 1.5x toward the crown's outside (low hydration) and 0.5x toward its heart, and a further 1.5x on a leaf with no leaf or wood under it (`LeafCluster.LeafBlockAt`), a position hash with no seed, so worldgen, a sapling and the growth engine pick the same block for a cell. It is the species' leaf as much as `leaves` is (`TreeSpecies.IsOwnLeaf`): the decay, the felling, the growth writer's overwrite rule, `TreeSpeciesRegistry.ForBlock` and `TreeGenerator.IsLeaf` read both |
| `vines` | none | `{ "block", "chance", "maxLength", "treeChance", "nearTrunk", "underFruit" }`: hanging vines under the crown (needs `leaves`). `block` must hang (`needsSupport` with `support: "above"`); on a tree whose one roll comes up (`treeChance`, 0..1, default 1: a hash of the root cell, `TreeRasterizer.HangsVines`), under each leaf with free air below, that is a `fruitLeaves` leaf when `underFruit` (default false) and lies at most `nearTrunk` blocks sideways (Chebyshev; default anywhere) from the highest growth node, a position hash hangs one with `chance` (0..1) and a length of 1..`maxLength` (1..16), stopping at any obstacle and above the root's level (`TreeRasterizer.HangVines`). The apple tree hangs its `hanging_apple`s under its fruit leaves only; about one palm in three hangs `hanging_dates` right under its crown (`nearTrunk` 1) |
| `helix` | none | `{ "block", "turnHeight" }`: a climbing spiral round the trunk (see "The magic stalk"). `block` is its own block (not the wood, the leaves or a fluid); `turnHeight` (>= 8, default 16) is the heights one turn climbs |
| `features[].type` | none | a registered post-growth `ITreeFeature` (`TreeFeatureRegistry`): `roots` (feature nodes walked down through free cells), `buttress` (full-cube fins along the four axes at the root's level) or `prop_roots` (`PropRootsFeature`: per cardinal side with `TreePropRootChance`, a root leaves the trunk 1..`TreePropRootMaxStart` over the root, arches out 1..`TreePropRootMaxReach` blocks and drops to the ground, kept only when it lands within its depth, never as thin as a tip) or `root_flares` (`RootFlaresFeature`: per cardinal side with `TreeRootFlareChance`, a flare as thick as the root, 1..depth blocks high, stands on the ground beside it, only on a root at least `TreeRootFlareMinRootPx` thick (so a young tree has none) standing on ground; the rolls are drawn whatever the obstacles, so a blocked side does not shift the others); each at most once per species |
| `features[].depth` | 0 | >= 0; `roots` needs >= 1 (its depth in blocks), `buttress` takes exactly 0, `root_flares` needs >= 1 (its tallest flare) and `growth.lowestBranchHeight` >= it, `prop_roots` needs >= 1 (its most drops) and `growth.lowestBranchHeight` above `TreePropRootMaxStart`, since reactive growth reads nodes off the root column below `TreeGraph.FeatureLevels` back as features |
| `worldgen.biomes` | required | non-empty, duplicate-free list of `Biome` names (`forest`, `desert`, `ocean`, `taiga`, `frozen`, ..., `swamp`, `mangrove`) the species is planted in |
| `worldgen.wadeDepth` | 0 | >= 0: the deepest water the species roots in (`TreeGenerator.TryGetSite`): its base stands one over the surface, it grows over the water's floor (`TreeBatches.SpaceFor`) and the footing checks the floor; needs `growth.overgrowsWater` and a `roots` feature deeper than it |
| `worldgen.density` | required, 0..1 | chance per candidate column |
| `worldgen.profiles` | both | optional nonempty `Legacy`/`Dynamic` eligibility; omitted existing files retain both profiles |
| `worldgen.dynamicDensity` | `density` | Dynamic-only chance per candidate column, 0..1; Legacy still reads `density` |
| `worldgen.dynamicWeight` | absent | an explicit finite positive share opts a species into its biome's Dynamic weighted row; if no member opts in, Dynamic keeps the first eligible name. The picked species then passes its own density and ground gates, so effective presence depends on both share and density |
| `worldgen.spacing` | required, >= 0 | minimum gap to another trunk in blocks (the lowest placement hash wins) |
| `worldgen.landmarkSpacing` | 0 | >= 0: minimum Chebyshev gap to another tree of the same species (a landmark, the baobab); a column yields to any column in range that rolls the species too with a lower hash and wins `spacing` (`TreeGenerator.YieldsToLandmark`, hashes only, so a yielded-to column may still fail a later gate) |
| `worldgen.maxSlope` | required, >= 0 | largest ground height step across the footprint |
| `worldgen.minSoil` | 0 | soil depth the column needs, >= 0 (oak and spruce 2, so they never root on bare rock) |
| `worldgen.ground` | none | blocks a sapling roots on (cactus: `block/sand`, `block/red_sand`); any other ground refuses the planting. Omitted keeps the soil rule (grass/dirt when `minSoil` > 0). Worldgen keeps a species off bare rock through `minSoil` (cactus 1, so no cactus stands on a desert mesa's stone cap) |
| `worldgen.minGround` / `maxGround` | required | the ground height band the species grows in, `minGround <= maxGround` |
| `worldgen.openness` | 1 | 0..1, the share of the forest-openness thinning (`TerrainGenerator.ForestOpenness`) applied to this species (spruce 0.5, cactus 0) |
| `worldgen.desertLife` | 0 | 0..1, Dynamic only: the share of the desert life zones (`DesertZones`, see biomes.md) applied to this species. It never grows on dead sand; it keeps `DesertConfig.PlainTreeShare` of its density in the plain desert and all of it in a lively stretch (cactus 1) |
| `worldgen.spawnClear` | true | whether the species keeps out of the spawn clearing (`TreeSpawnClearRadius`) |
| `worldgen.fallenLog` | none | the block worldgen lays as this species' fallen hollow log on the floor of the biomes it is the tree of (`TreeWorldgenRules.FallenLogId`, read by `FallenLogGenerator.HollowLogFor`); it must be a `facing: "horizontal"` model block, not tree wood or a fluid, or the species is refused at load, since worldgen writes its facing into the state byte. Omitted means that biome gets no fallen logs (oak `hollow_oak_log`, spruce `hollow_spruce_log`, stone pine `hollow_stone_pine_log`) |

`worldgen` as a whole is optional: leaving it out keeps the species out of worldgen entirely
(`TreeSpecies.Worldgen` is null and `TreeGenerator.TryGetTree` never picks it).

### Trees

Trees are grown, not drawn from templates: one generic, deterministic, step-based engine under
`src/WorldGen/Trees/` grows every species from its JSON (`### Tree species schema` above), and the
world stores the result as **plain blocks plus the state byte** — one `tree_wood` block and one
leaves block per species, no per-tree registry or entity.

- **Wood state** (`WoodState`): bits 0-3 the thickness code `n` (diameter `n + 1` px, 15 =
  `FullCube`), bits 4-6 the parent direction in `Chunk.CubeFaces` order (0-5, 6 = `ParentRoot`,
  7 = `ParentDetached`) and bit 7 `ShellBit` (a girth cell of a wide trunk). The one connection
  rule is `TreeWoodShape.Connects`: same id, neither side detached, and one cell's parent points at
  the other — so siblings and two neighboring trees never weld, and the tree graph can be read back
  out of the blocks (`TreeGraph.FromWorld`). Placed wood is `WoodState.Detached`, a full cube that
  never welds or fells; a log placed lying on its side keeps its axis in that cell's thickness code
  (`LyingX` 14, `LyingZ` 13, see `axisFromFace`), which a detached cell never reads as a girth.
- **Leaf state** (`LeafState`): bits 0-2 hydration, bit 3 `PersistentBit` (player-placed leaves,
  which never decay). Hydration is `leafCluster.hydration` minus the Manhattan distance to the
  nearest **live tip** whose cluster shape holds the cell (`LeafCluster.HydrationFromTip`, the one
  per-tip formula, behind `HydrationAt`, `Collect` and decay alike). The cluster radius is one per
  tree and follows the trunk: `LeafCluster.ClusterRadius` scales `minRadius..radius` by the
  tree's **support**, the root cell's stored diameter (`LeafCluster.SupportPx`, the quantized
  root `ThicknessPx` = `WoodState.DiameterPx` of the root cell, capped at 16 px), up to
  `fullRadiusPx`. It changes shape membership only (hydration stays `hydration` minus the
  distance), and every shape is nested — a smaller radius is a subset of a larger one — which is
  what keeps decay's full-radius, best-first tip table exact; a live tip is a non-detached,
  non-shell cell of the species' wood at or under `tipMaxPx` with no child, so a thick stub left by
  a cut is not a tip and its leaves decay. The mesher never reads `LeafState`.

**Growth engine** (GL-free, headless). `TreeGraph` holds int-indexed nodes (cell, parent and
parent direction, children, the girth-free `PipePx`, the displayed `ThicknessPx`, `IsFeature`, a
`FloorPx` that a tree rebuilt from the world never thins below). `ITreeSpace.IsFree` is the obstacle
view, implemented by `VirtualTreeSpace` (a ground-height delegate, optional carved cells and an
occupied set; `FromTerrain` reads `ColumnCache.Get`) for worldgen and DevStudio, and by
`WorldTreeSpace` for live chunks. `TreeGrower.Pulse` sends one Dynamic-Trees style signal up from
the root: each step it weighs the six directions (sideways 1, up `upProbability`, existing limbs
followed by their `PipePx`, no forks under `lowestBranchHeight`, never down, blocked cells masked)
and lets the species' `IGrowthLogic.AdjustWeights` lower, zero or scale them, then either follows a
child or grows exactly one new face-adjacent node and stops, thickening the path on the way back
down. Thickness follows the pipe model on `PipePx` (`pipeExponent`), and the displayed
`ThicknessPx = min(maxPx, max(tipPx, PipePx * Girth))` is raised to the thickest child, so the
girth profile applies once and a parent is never thinner than a child. Everything is deterministic
from `TreeGrower.SeedFor(x, y, z, worldSeed, species)` (position, world seed and an FNV-1a hash of
the species name) through one `SplitMix64` stream:
- `GrowToMaturity` draws the maturity step count and the per-tree energy first, runs that many
  pulses, one final bottom-up `Thicken` (so the girth profile sees the final height), then the
  species' `features` on the same stream;
- `GrowSteps(..., steps, applyFeatures)` replays exactly that stream for any pulse count (DevStudio's
  scrub path); `GrowSteps(MaturityStepsAt(...), applyFeatures: true)` *is*
  `GrowToMaturity`, and without features a shorter grow's nodes are a prefix of a longer one's.
  `MaturityStepsAt` and `TreeEnergyAt` replay the two rolls on their own;
- `GrowFurther` is the reactive path: `Thicken`, N pulses under a node cap, `Thicken`, and the
  features only when asked (a freshly planted sapling), since a feature is not idempotent.

**Rasterizer.** `TreeRasterizer.Rasterize(graph, species, space, out woodCount)` turns a graph into
`TreeCell`s (cell, block, state) in a load-bearing order: the graph nodes in index order (growth
nodes, then feature nodes), then the shells, which end the wood at `woodCount`, then the leaves
(`LeafCluster.Collect`, which never lands a leaf on a shell), then the species' hanging vines
(`HangVines`). Every consumer writes the cells after `woodCount` into air only; reactive growth never
hangs new vines, since a vine cell is never inside a leaf cluster it regrows. The thickness code is
`ThicknessCode(px)` = `ceil(px) - 1` clamped at the full cube. Worldgen stamping, the first far-LOD
ring, reactive growth, the felling and decay tests and DevStudio all share it.
`ReachOf(species)` is the tree's (horizontal, up, down) bound from its root, which sizes chunk-border
margins and the decay schedule. Up is the energy plus the leaf reach (`TreeSpecies.LeafReach`, the radius or a leader's spire). Horizontally it is only the
logic's `IGrowthLogic.MaxSpread` (by default the energy left above `lowestBranchHeight`: the grower
closes every side of the trunk below it and no logic reopens one, so a signal climbs that far before
it may turn; the tiered logic caps it at `tiers.maxArm`) plus the leaf radius, widened by the shell
radius, the buttress reach and a root flare's block. A tall bare trunk therefore costs no batch-cell width
(`2 * horizontal <= TreeCellBlocks`), which is what lets the jungle's trees reach 32-45 blocks;
`TreeGrowerTests.GrowthStaysWithinTheSpeciesReach` holds the bound.

**Wide trunks** are a core plus shells, and only the rasterizer makes them. A node on the
**trunk chain** (`TrunkChain`: the root, then repeated straight-up children) whose diameter `d`
gives `BlockRadius(d)` = `floor((d/16 - 1) / 2)` (capped at `MaxShellRadius`) above 0 stays the
graph node as the **core**, and shell cells fill its footprint at the same Y — `InFootprint`:
Chebyshev `<= r` for a `square` trunk, `dx² + dz² <= r² + r` for a `circle` — so the `2r + 1`
footprint never exceeds the diameter and shells first appear at 48 px. A shell is a full cube with
the shell bit and its parent one step toward the core (`ShellParentDir`, along X when
`|dx| >= |dz|`), so a diagonal shell chains through an edge shell; the `ShellOffsets` tables are
sorted parent-first, and a shell is only emitted when its parent was (or is a full-cube feature
node at the core's Y, a buttress fin) and the space `AcceptsShell`. Because only the trunk chain
grows shells, every core is alone at its Y and the shells are a function of the node set, never of
index order; a wide limb elsewhere renders as a 16 px full cube, and a species that never passes
16 px rasterizes exactly as before shells existed.

**Mesh, collision and the pixel rim.** `tree_wood` meshes on the per-voxel path, never greedy:
`TreeWoodEmitter.EmitTreeWood` draws a thin cell as a node box sized `TreeWoodShape.HalfWidth(t)` plus one
capless tube toward every connection at the thinner of the two widths (`TubeHalf`) and a same-width
capless plug toward the solid occluding non-wood block below a root cell (`TreeWoodShape.PlugMask`: the
ground only, never the sides or top, and never a limb or trunk cell lying over a ledge), so a thin trunk or root meets the ground it rests on instead of floating the node
clear of it, with cropped
UVs and smooth light. A tube as wide as the node continues the node's side faces in their planes, so its walls merge
into the node face (`TreeWoodEmitter.MergeWalls`, along the face's in-plane axis with more such tubes, and only under
a light `FaceLight.IsLinear` says interpolates the same however the face is split): a straight limb's side is one quad
instead of three, the same pixels (`TreeWoodMeshTests`; PERF.md F37); a full-thickness or detached cell takes the model path and culls against a
same-id full cube. A wood block whose species sets `rim: "pixel"` (`BlockType.PixelRimById`, filled
by `TreeSpeciesLoader.LoadTreeSpecies`) gets its outer shells beveled from their eight horizontal
neighbors: `TreeWoodShape.RimCornerMask` carves a corner when neither of its two edge neighbors
is same-id attached full-cube wood (a cell only ever removes its own material, so diagonals never
matter), `RimBoxes` turns the mask into stair-stepped full-height boxes (`RimInsetPx`, at most
`MaxRimBoxes`, `TreeRimBevelPx` deep), and `TreeWoodEmitter.EmitRimWood` meshes exactly those boxes from the
18³ snapshot with caps that subtract a beveled cell above or below. The hitboxes match the mesh:
`TreeWoodShape.GetBoxes`/`GetBoxesAt`/`OverlapsShape` (node, tubes and rim boxes, allocation-free)
feed the raycast, the selection outline and `BodyCollision.BodyCollides`.

**Worldgen** (`TreeGenerator`, a pure function of position like the rest of worldgen).
`TreeGenerator.TryGetTree(x, z, ...)` keeps the placement gates per species from its `worldgen`
block (one hash stream, biome -> species in ordinal name order, density, lowest-hash spacing,
slope, soil, ground band, water, openness, the spawn clearing). Dynamic placement also checks
that species' actual raster reach against the cloud slab; Legacy placement and JSON ground
bands are unchanged. Every tree of a 64x64 XZ cell (`TreeCellShift`/`TreeCellBlocks`,
`TreeGenerator.CellOf`) then grows together as one `TreeBatch`
in placement-hash order inside one `VirtualTreeSpace`, each grown tree's cells occupied before the
next grows, so neighboring crowns grow around each other; the trees of the eight neighboring
cells count as obstacles only as their cached **solo** shapes (`TreeBatches.ShapeOf`), which keeps a batch a
pure function of (cell, seed) and independent of chunk order. The immutable Legacy table still
uses the first eligible name and its original reach, density, fallback leaves and fallen-log
membership. Dynamic has a separate immutable table: only explicit positive-weight members of a
biome enter a weighted row, and an unweighted row keeps its first eligible name. Its separately
salted root roll picks a weighted member before that species' density, footprint and ground gates;
the member's share times its density affects its presence. Weighted members of a biome must use
the same spacing so the shared placement stream remains symmetric. The Dynamic solo obstacle
shape rechecks the actual chosen species, including oasis
palms, against the batch species. Legacy keeps its historical first-by-biome solo recipe (including
the oasis mismatch). The emergent giant shares the oak tile art; the
mahogany has its own placeholder bark and leaves. Their distinct logical logs, leaves and stumps keep
decay, felling and loot owned by each species. Their radius-3 leaves keep the registry-wide leaf-decay
schedule reach at 4, while the giant's height gives Dynamic a horizontal reach of 21 and an up reach
of 56 (chunk radius 2). Dynamic stamper, batch-neighbor, column-fill and arrival sweeps use
that profile bound even outside Jungle. `Stamp` writes wood with its state
into air or leaves, then leaves into air, in a fixed scan order (the root walk extends the trunk
down through cave air only inside the chunk holding the base).
**Footing** (`Trees/TreeFooting.cs`, Dynamic only; `TreeGenerator.TryGetTree` is `TryGetSite`, the heightmap gates,
plus this as the last and dearest gate). Trees grow over the heightmap, but the cave carvers run before the stamp and
the surface structures after it, so a tree roots only where its ground holds: no base cell of its trunk footprint (the
widest the species grows, `BlockRadius(MaxPx)`) is flooded by the water fill (`Bed < WaterLevel` up to the base, which
`IsWaterColumn` can call dry), no column of a dry footprint lies lower than the base's ground (a wide trunk's
bottom shell would hang over it; the baobab's five-block trunk is the only worldgen one, `SavannaTreeTests`), no carver opens the cell under the base in a footprint column the heightmap calls ground
(`NoiseCaves.CarvesAt`, `WormCarver.CarvesAt`: exact point twins of the chunk carves, so a cell in the chunk below a
base on a chunk floor, which the root walk cannot reach, is judged the same from every chunk), and no surface structure
footprint meets its reach box (`SurfaceStructureFootprints`: surface ruins, their and the towers' waystones, the spawn
waystone, the battle towers, the buried dungeons' shaft entrances and adit tunnels). It is a placement verdict, so every
chunk, batch and solo shape agrees on whether the tree exists; the carve queries read no noise outside the entrance
zones and under the worm margin. On the default seed it drops about 5% of the trees, nearly all of them by structures.
The root walk stays for Legacy, which keeps its hanging trunks and cut crowns. `TreeFootingTests`.
The far LOD shows trees as what they are: it is built from the recorded real blocks (see "Far LOD from real
blocks" in `architecture-and-worldgen.md`), so a tree's wood and leaves become cells like any other block, a felled
or grown tree changes with its chunk, and no tree has a proxy of its own. The solo shapes and batches remain
`GenerationalCache` sites (`TreeShapeCache*`, `TreeBatchCache*` in `WorldGenerationConfig`).

**Leaf decay** (`Simulation/LeafDecay/LeafDecayManager.cs`, owned by `World`, main thread only, never while
loading, the `leafDecay` profiler row) is a `FluidManager`-style scheduled-cell simulation. An edit
schedules the cells around it (`ScheduleAround`/`ScheduleBox`, which grow the box by
`ScheduleReach` so callers never know a radius — see the edit-path invariant below); a tick
re-derives each scheduled non-persistent leaf's (either of a species' leaf blocks, `leaves` or `fruitLeaves`) hydration as the best `HydrationFromTip` over the
live tips in its species' cluster box (a full-radius offset table, best first, with each candidate
tip's own tree radius re-checked: `TipHydration.TryTipSupport` walks the tip's parent chain under the
`OrphanWoodCheck.WalkParentChain` link rules to the root cell and reads its diameter, memoized per `Update` in
its `_tipSupport`; an unloaded read freezes the leaf), so a settled canopy reads back bit for bit and costs nothing,
and a leaf left at 0 decays to air (at most `LeafDecayMaxRemovalsPerTick` a tick, in a scattered
order, so a crown dissolves speckled), rolling its loot through `DropManager.SpawnLoot` with a few
leaf particles. The same manager crumbles **orphaned wood**: a scheduled non-root, non-detached
`tree_wood` cell that `TreeSupport` finds no longer anchored (`TickWood` through `OrphanWoodCheck`, a memoized parent-chain
fast path plus the full search on a broken chain) drops with its thickness-band loot and schedules
its reach box, so a blasted subtree crumbles outward a layer per tick. Any read in an unloaded
chunk drops the cell from the schedule (it freezes, never decays), and a chunk load schedules
nothing. Tuning: `LeafDecayTickSeconds`, `MaxLeafDecayTicksPerFrame`, `MaxLeafDecayCellsPerFrame`,
`MaxLeafDecayBacklogCells`.

**Stumps** (`TreeStump.TryFind`, `BlockEditor.LeaveStump`). Breaking the lowest log of a natural trunk (its root, never a shell of a wide trunk, and only a root at least `StumpConfig.MinRootThickness` thick, so a slim young trunk leaves none) fells everything it held up and keeps the root cell, overwritten in place by the block its log names in `wood.stump` (`BlockType.StumpId`, a block with `stump: true`); the root does not fall with the tree (the fall pivots on the cell above it), so the stump keeps that log. A cut higher up leaves the root standing as the log it is, and a wood with no `wood.stump` (a cactus) leaves no stump. A wide trunk (the baobab) is cut through at its base by taking the ring of shells and fins off the root core first (each cut fells nothing above it) and the core last: the whole trunk falls and the core stays as the stump (`TreeFellingTests.AWideTrunkCutThroughAtItsBaseFallsWholeLeavingItsStumpAndNoLeaf`, `GameServerTests.AWideTrunkFelledOnTheServerReachesEveryClientShellsAndAll`). Breaking a stump drops its log (`loot/<species>_stump.json`).

**The log on a stump** (`Simulation/Stumps/`, `StumpManager`, `StumpInteraction`, `StumpConfig`). A right-click on a stump with a log item in hand (any `tree_wood` block whose `StumpId` is set, so a cactus is not one, or a block with `stumpLog` such as a hollow log, which stands upright) stands one log on it, where the aim meets the stump's top (clamped to stay on it, turned by the aim's yaw), spending one from the hand unless creative; a right-click on a stump already holding a log lifts it back into the inventory (or drops it when the pool is full); sneaking leaves the stump alone so a block can still be placed against it. An **axe** blow (`Mining.IsAxe`) splits it instead, over `BlockType.SplitHits` blows (4 by default through `wood.splitHits`, 2 for a hollow log): each blow plays the slow overhead `SwordSwing.AxeSplit`, chips the log and opens it a little more (`StumpLog.SplitHits`, saved as `hits` and sent in the snapshot; `StumpLogPass` draws the log's own model cut in two halves that move and lean apart, `StumpConfig.SplitGapPerHit`/`SplitLeanPerHit`: `SplitLogHalf` crops every quad to its half with its UVs, so the bark and end rings keep their pixel scale instead of squashing, and closes the cut with the cross-section of the block's hitboxes, the whole section of a log or the two walls of a hollow log, wearing the log's `splitFace` tile, its species' hollow-log inner wood; `SplitLogHalfTests`, `visual-examples/split-log.json`), and the last one splits it. Each blow: `LeftClickAction.UpdateStumpHit` starts the slow overhead `SwordSwing.AxeSplit` (`StumpConfig.SplitSwingSeconds`) and `UpdateSplit` lands it at the swing's impact, bursting wood chips off the stump (`ParticleConfig.StumpSplitDebris`, the log's own block as the debris) and sending the blow home; the authoritative world (`StumpInteraction.TryHit` with `split`, the server judging the held axe itself) removes the log and throws out the planks rolled from the log's `wood.split` table (`StumpConfig.SplitScatter`/`SplitLift`) as drops, and the button must be released after the last blow before it can mine the stump (`_awaitRelease`). Any other left-click blow wobbles it (`StumpManager.Wobble`, a ring-down drawn by `StumpLogPass`, `MathUtils.DampedWobble`) instead of mining the stump; the stump can only be mined bare. The state is a block-entity registry like the querns: authoritative in singleplayer and on the server, saved in `stations.json` (`stumps`), sent in the station snapshot, and swept (its log dropped) when the block stops being a stump. A connected client claims the click but changes nothing until the server's snapshot arrives; `NetIntentKind.StumpHit` carries the blow. `StumpManagerTests`; `visual-examples/stump.json`. The stump model stays inside its cell, so the flare is a 16 px base under a 14 px body, 5 px high in all.

**Felling** (`BlockEditor.FellWood` -> `TopplingTree.Collect`). Mining tree wood fells the cells that
lose every path to an anchor once the cut cell is gone, through the GL-free bounded search
`TreeSupport` (`TreeSupportResult` Supported / Unsupported / Unknown): links are parent edges
(`TreeSupport.Links`) plus vertical shell-to-shell adjacency, anchors are root cells and shells
standing on real ground (`TreeSupport.IsAnchor`: solid, neither tree wood nor leaves), and an
unloaded read is no link. So a cut limb drops only the limb, a cut 1-wide trunk drops the crown,
and a wide trunk falls only once a whole horizontal slice of core and shells is cut; no order of cuts
leaves wide wood standing without an anchor (`TreeFellingTests.NoChoppingOrderLeavesWideWoodFloating`).
A shell rolls its wood's `wood.shellLoot` when it has one (the baobab's soft girth). Canopy leaves
within Chebyshev 2 of the falling wood come along. The search is capped at `TreeFellWoodCap` wood cells and the whole fell at
`TreeFellTotalCap` (leaves past it are left standing and decay). The falling tree is meshed by the
real chunk mesher through `CellBatchMesher.Build` (`TopplingTree.BuildMeshData`: one mesh per chunk
the felled cells span, so a crown of any size is drawn whole) and drops through
`TopplingTree.TakeDrops`. The mesh is built on a worker (`TopplingTree.StartMesh`, `Task.Run`; a mahogany's
crown took ~17 ms of the fell frame on the main thread) and taken in by `TopplingTree.PollMeshes` at the top of
`BlockEditor.UpdateToppling`, all parts at once, so a frame sees one state. Until then the chunks the fell cleared
are held on their old meshes (`Interaction/FellRemesh` through `ChunkManager.HoldRemesh`: the scheduler parks their
dirty marks and immediate remeshes and discards a build already running, so nothing else swaps them early), and
their light-dirty marks and the `TreeFellSyncRemeshChunks` synchronous rebuilds run when `TopplingTree.IsMeshReady`
or `TreeFellRemeshHoldSeconds` passes; the standing tree stays drawn for those frames and never blinks out, and the
cells themselves are gone at once. A multiplayer client holds the same way whichever order a fell's two messages
come in: `MirrorFell` holds the fell's chunks, and a cell update that removes a tree cell
(`ClientMirror.ApplyNetworkBlockChanges`, `FellRemesh.HoldForFell`) holds its chunk for `TreeFellCellGraceSeconds`
on its own until the fell message claims it (the server sends a pump's cells first); a removal no fell claims (leaf
decay, a lone log) remeshes when the grace runs out (`ClientIntentFlowTests.AClientNeverShowsAFelledTreeMissing`). A branch snap's rebuild is a worker build too:
the parent keeps drawing its old mesh (branch included) under its new body until both new meshes are in. Only a
tree built with `meshed` builds a mesh at all (`!_serverMode` in `FellWood`, always in `MirrorFell`): a dedicated
server never meshes, and the fall never reads the mesh, so the server and its clients land it identically
(`FallingTreeMeshTests`). `visual-examples/perf-lab/fell.json` fells three mahoganies and reads the fell frame as
the profiler's `breaking` row; `visual-examples/fell-swap.json` shoots the first frames of a fell one by one (the
tree must be on screen in every one).
It falls as a rigid body (`FellBody`, GL-free, fixed 1/120 s substeps; `TopplingTree.Update` runs the whole tree, its
branch snaps, settle cap and rest clock included, in those same ticks and carries unsimulated time instead of dropping
it, so a fall is a function of the fell alone and a server and its clients land it identically): the blocks are point masses with
the shape's inertia, `BodyMotion.Gravity` pulls, and each block touches the terrain through its real
extremities (`FellContacts`: a thin wood block reaches only half its diameter from the cell center, except
along its tubes) with impulse contacts (restitution, friction) and a depenetration push capped at
`TreeFellDepenetrateSpeed`, so no contact can fling the tree. The contacts are sequential impulses
whose push and friction accumulate per contact over the solver iterations and stay non-negative
(`FellBody.SolveContacts`), so a later iteration takes back an earlier overshoot; solved one contact
at a time without that, a 45-block giant's crown landing at ~40 b/s on many contacts left the ground
faster than it hit it. The rebound is also capped at `TreeFellMaxReboundSpeed` however hard a block
lands (`ForestFellTests` covers the jungle's tall trees on a floor sized to their height). The terrain is a `FellTerrain` (`FellTerrain.Of`
over the chunks, the felled cells already gone; `FellTerrain.Ground` for plain ground in tests): `Stops` is
what the wood rests on, and standing trees' leaves and thin wood (branches, a thin trunk, never player-placed
wood) are not in it, so a falling crown crashes through its neighbors' crowns instead of being lifted onto
them (wedged in that tangle it used to climb out at 0.45 block per substep and launch); `HoldsPin` is any
solid but leaves, so a cut on a thin trunk still tips over the stub below it. A point that runs into the side of
a solid column (a neighboring trunk's top block: clear one substep, deeper than a fall can sink the next) is
not lifted onto it either.
`ForestFellTests` fells every species alone and through nearby crowns and thin wood. It checks that no
piece climbs, the tree comes down and the stem travels toward the fall. A separate emergent giant case
keeps solid neighboring trunks in the fall path and checks that their contact cannot launch a piece.
A tree standing on its stump (ground under the cut, its wood centered within `TreePinMaxLeanRadians` of straight
up, so a leaning palm counts) starts pinned to the cut by a hinge and tips over it from a small kick. "Fall
forward" is a rule of the pinned phase, not luck (`FellBody.DriveTip`): the body turns only around the tip
axis, and never slower than the kick unless wood on the ground is holding it up, so a lopsided crown cannot
pull it over sideways or backward. While pinned, leaves touch nothing (a skirt of leaves on the ground used to
stop a spruce where it stood; what they sink into stays crushed under them, and `RestCell` lifts such a block
onto the ground for the thud and the drops) and neither does the butt within `TreeFellButtRadius` of the pin.
Wood that does hold the tip up is reported (`FellBody.HeldUp`, the blocks in `HardImpacts`): `TopplingTree`
snaps those branches off under the trunk's weight, and when none can snap (the stem on a ledge) it lets go of
the stump (`Unpin`). Otherwise the pin lets go when the tree is nearly flat (`TreeHingeReleaseRadians`). A limb
or branch set (no ground under the cut or wood leaning out) is free from the start, so it drops and tumbles to
the ground. The first hard impact is
the thud (`TryTakeLanding`, shake, leaf burst, dust at the cells the blocks are in then); once the body has
been still for `TreeFellRestHoldSeconds` (or `TreeFellSettleCapSeconds` passed since the first hard impact) it freezes, and `TreeFellRestSeconds`
later the drops pop out at the blocks' resting cells. Tuning: the `TreeFell*` and `TreeHinge*` constants.
Wood is heavier toward the root (`TreeFellRootWeightBoost`) so the base outweighs the crown and a canopy
cannot prop the tree up on its branches. A side branch (`FellBranches`: the wood walked from the cut over
`TreeSupport.Links`, the main stem going up at each fork) whose block hits the ground or runs into a wall
faster than `TreeFellDetachSpeed`, or holds the pinned tree up at any speed, snaps off whole, leaves included, into its
own `FellPart` that carries on from the parent's pose and speed, free of the pin; the rest is rebuilt and
remeshed without it, keeping the pin if it still had it (`TopplingTree.Parts`, one model matrix
and mesh set per part). Only the original part sheds branches. Falling wood hurts: each update `BlockEditor.StrikeWithTree` (singleplayer and server, never a client)
asks `TopplingTree.TryStrike` per player (`IMobTarget.TakeHit`, skipped when immune or dead) and per mob
(`MobStrikes.StrikeMob`) whether moving wood overlaps its body box faster than `TreeHitMinSpeed`; damage is
`TopplingTree.StrikeDamage` (`TreeHitDamagePerSpeed` per block/s, capped at `TreeHitMaxDamage`), the victim
is shoved along the wood's motion and not hit again for `TreeHitCooldownSeconds`. Leaves and pieces at rest
hurt nobody. Walls are not collided with, only ground: a contact point more than a block below the top of
its solid column (`FellBody.MaxGroundDepth`) is inside a wall, such as a neighboring trunk, and gives no
contact, so the tree is never lifted up the wall (which used to launch it in a dense forest). Likewise a
contact point already inside a solid cell in the standing pose (the hillside beside the base, a neighbor's
branch beside the crown; a block's side-face points sit on the neighboring cell's boundary) is marked
embedded and touches nothing until it has left the solid; a split-off piece keeps its parent's marks.

**Reactive growth** (`World.TryGrowTree(species, x, yHint, z, steps)`, refused while loading or
for an unknown species; the `grow` scenario op calls it). `TreeGrowthWriter` (`Simulation/`, GL-free,
main thread; `TreeGrowthResult`/`TreeGrowthStatus` Grew / Planted / NoGround / NotGrowable) scans
the target column for the species' root and rebuilds the tree with `TreeGraph.FromWorld` (a
breadth-first walk over child edges only, so detached and cut-off wood is never reached; every node
floored at its stored diameter, a wide core's floor recovered from its shell run, nodes below the
root loaded as feature nodes; null on an unloaded read or past `TreeGrowNodeCap`), or plants a
sapling on solid ground when there is none. It then runs `GrowFurther` (at most
`TreeGrowMaxPulsesPerCall` pulses) in a `WorldTreeSpace` — a cell is free when it is loaded, not
reserved by a falling block, air or a non-persistent leaf of the species, and not the missing parent
of an orphan, which is what keeps a cut branch cut — rasterizes once and writes back only the
difference: existing nodes are only re-coded thicker, new wood goes only into free cells, leaves
only around changed tips — or, when the thicker trunk changed the tree's `ClusterRadius`, around
every original tip still in the world (never one whose wood the write skipped, whose leaves would
hang off wood that never landed) — and shells follow the **new-ring-only** rule (inside the footprint a core
already had, existing shells are only re-coded, so a mined shell or a partial slice cut stays
mined). All writes are `Chunk.SetBlockRaw`, followed by `FluidManager.ScheduleAround` per changed
id, one `LeafDecayManager.ScheduleBox` over the written box (pruning is left to decay), and a
`ChunkManager.MarkDirty` per touched chunk (the far LOD re-reads the written chunks through `Chunk.MarkModified`).

**The sapling clock** (`Simulation/SaplingManager.cs`, owned by `World`, main thread only, skipped on
a client): a `plant_tree` use (an acorn on dirt or grass, `WorldItemUse.PlantTree`, which maps the hit
cell and face to the ground cell) plants through the writer's Planted branch and schedules the root
cell; every `SaplingPulseSeconds` (jittered by `SaplingPulseJitter`) the manager grows it one pulse
through the same `TryGrowTree` path, up to the species' `MaturityStepsAt` for its own root cell and
seed, then forgets it — so a sapling becomes a tree over a few minutes. A cell in an unloaded chunk
waits, and a cell whose wood is gone (mined, or grown over) is forgotten. Saved with the stations
(`stations.json`'s `Saplings`, `SaplingManager.Capture`/`Restore`), so a reload carries every clock on where it was.

**The magic stalk** (`trees/magic_stalk.json`, the `stalk` logic `Logics/StalkGrowthLogic.cs`). A magic bean
(`items/magic_bean.json`, `plant_tree`) plants it; the sapling clock grows only its `maturitySteps` sprout, and every ash
use feeds it `feedPulses` more. The logic climbs one straight trunk and, from `lowestBranchHeight`, allows one shoot every
`ShootSpacing` (3) trunk cells, its side turning a quarter each time (north, east, south, west); a shoot runs straight out
until it reaches one block past the trunk's current shell radius at its root plus a block per `ShootGrowthHeight` of trunk
over it (at most `MaxShootExtra`), so a widening trunk and a taller stalk both reopen the shoots under them. Once the trunk
has reached its ceiling it stops pulling pulses up, so they go into the shoots. Through the pipe model every shoot cell
widens the trunk below it: the more the stalk is fed, the wider it grows, the base widest and the top tapering, up to
`maxPx` 256 (`TreeSpeciesCompiler.MaxTrunkPx`, a shell radius of 7: about 16 blocks across), and the width can always be
rebuilt from the world (no feed count is stored). `growth.maxY` 330 is an absolute ceiling just over the sky islands' floor,
so a bean planted on an island grows only `minHeight`. It overgrows the clouds and other trees' foliage (`growth.overgrows`,
`overgrowsFoliage`), so neither the cloud sea nor a forest canopy stops it climbing or widening. Measured on flat ground at y 64: about 800 pulses (some 135 ash at
`feedPulses` 6) take it to the ceiling at full width, about 820 nodes and 14k wood cells. The shoots' tips wear `pad` leaves
(`tipMaxPx` 16, since the girth profile thickens the shoots), and `solidLimbs` keeps the swallowed shoot roots solid.
**The climbing spiral** (`helix`, `TreeRasterizer.WindHelix`, after the vines): at every trunk-chain node from
`lowestBranchHeight` up, the cells of the two rings just outside the trunk's footprint (never nearer the trunk's column than
`HelixMinRing` 3) whose angle round the trunk falls in that height's slice (`HelixHeightOf`, one turn per `turnHeight`),
written into free cells only: a ramp a block or more long per height, climbed a jump at a time. A slice depends on the height
alone, so the spiral never shifts as the tree grows; the spiral's block is free to `WorldTreeSpace` and the writer's
`IsOwnGrowable`, so a widening trunk's new shell ring takes the old spiral over, and `TreeGrowthWriter` writes the new spiral
cells into air after the leaves. The stalk's `turnHeight` 12 matches the shoots' rhythm (3 heights a quarter), so the spiral
always passes a side six heights from that side's shoots and they never block its headroom. Spiral pads are not leaves: they
never decay and stay when the stalk is cut. **Feeding** finds the tree from any of its wood cells (`TreeRoot.TryFind` walks
the stored parent directions: a shell to its core, a shoot to the trunk, the trunk down to the root), so ash on the stalk's
top or a wide trunk's rim reaches the right root; the column scan below the hint skips unloaded cells over the hint. Known
gaps: a stalk taller than the load sphere (`StreamingConfig.ChunkRadius`, 256 blocks) cannot be fed from its base, since
`TreeGraph.FromWorld` refuses a tree crossing an unloaded chunk (climb part of the way first); a full-size stalk (about 820
nodes, `TreeGrowNodeCap` 2048) is far past `TreeFellWoodCap` and stays standing when cut; one feeding of a full stalk
rebuilds and rasterizes it whole (about 40 ms). `MagicStalkTests`, `MagicStalkGrowthTests`; `visual-examples/magic-stalk.json`.

**DevStudio's TREES tab** (`OpenGLTest.DevStudio/TreePreviewState.cs`, see "Build and
run") grows any species pulse by pulse over flat grass at a fixed seed through `GrowSteps`, and
meshes it with `CellBatchMesher` (`src/Chunks/Meshing/CellBatchMesher.cs`): the real chunk mesher over as many
scratch chunks as the cells span, each at its real position inside an empty one-chunk ring, so a
wide or tall tree is never clipped at a chunk seam and wears the real biome tint.

A grown tree shows in the far LOD once its chunks are re-read: its raw writes mark them stale
(`Chunk.MarkModified`), the far-LOD scanner records their new cells and the regions holding them rebuild.

Known gap, open: the wide-trunk residue of `M-14` — a wide core cut while its shells stand leaves
the crown unreachable for reactive growth (`TreeGraph.FromWorld` stops at the missing core). The crown
still stands on the shells and falls with them, so it never floats.
