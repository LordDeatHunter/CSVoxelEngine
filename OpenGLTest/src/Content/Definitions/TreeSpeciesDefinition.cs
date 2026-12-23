using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Features;
using VoxelEngine.WorldGen.Trees.Logics;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.Content.Definitions;

/// <summary>
/// JSON shape of <c>assets/data/trees/&lt;species&gt;.json</c>: one tree species, the wood and
/// leaves it grows, how it grows, how thick it gets, how its leaves cluster, the post-growth
/// features and (optionally) where worldgen plants it. Every property is
/// nullable so <see cref="TreeSpeciesCompiler"/> can tell "not written" from a written value and
/// apply defaults or report the missing field, naming the file.
/// </summary>
public sealed class TreeSpeciesDefinition
{
    /// <summary>The wood block the species grows (<c>"block/log"</c> or a bare block name). Required.</summary>
    public string? Wood { get; set; }

    /// <summary>The leaves block, or omitted for a leafless species (cactus). When present,
    /// <see cref="LeafCluster"/> is required; when absent, it must be absent too.</summary>
    public string? Leaves { get; set; }

    /// <summary>How the tree grows. Required.</summary>
    public GrowthDefinition? Growth { get; set; }

    /// <summary>Branch and trunk thickness. Required.</summary>
    public ThicknessDefinition? Thickness { get; set; }

    /// <summary>The leaf cluster grown at branch tips; required exactly when <see cref="Leaves"/> is set.</summary>
    public LeafClusterDefinition? LeafCluster { get; set; }

    /// <summary>A second leaf block scattered through the crown (an apple tree's fruiting leaves); omitted means
    /// none. Needs <see cref="Leaves"/>.</summary>
    public FruitLeavesDefinition? FruitLeaves { get; set; }

    /// <summary>Hanging vines under the crown; omitted means none. Needs <see cref="Leaves"/>.</summary>
    public VinesDefinition? Vines { get; set; }

    /// <summary>The <c>fruitLeaves</c> object.</summary>
    public sealed class FruitLeavesDefinition
    {
        /// <summary>The fruiting leaf block, not the species' leaves or wood. Required.</summary>
        public string? Block { get; set; }

        /// <summary>The share (0..1) of the crown's leaf cells it takes, on average. Required.</summary>
        public float? Share { get; set; }
    }

    /// <summary>Post-growth stages (roots, buttress); omitted means none.</summary>
    public FeatureDefinition[]? Features { get; set; }

    /// <summary>The <c>vines</c> object.</summary>
    public sealed class VinesDefinition
    {
        /// <summary>The hanging block (<c>support: "above"</c>). Required.</summary>
        public string? Block { get; set; }

        /// <summary>The chance (0..1) a leaf with free air under it hangs a vine. Required.</summary>
        public float? Chance { get; set; }

        /// <summary>The longest vine in blocks (at least 1). Required.</summary>
        public int? MaxLength { get; set; }

        /// <summary>The chance (0..1) a tree hangs any vines at all, one roll per tree; omitted means 1.</summary>
        public float? TreeChance { get; set; }

        /// <summary>Hang only under leaves at most this many blocks sideways from the trunk's top; omitted means
        /// anywhere under the crown.</summary>
        public int? NearTrunk { get; set; }

        /// <summary>Hang only under the species' <see cref="FruitLeaves"/>; omitted means false.</summary>
        public bool? UnderFruit { get; set; }
    }

    /// <summary>Worldgen placement; omitted means the species never generates naturally.</summary>
    public WorldgenDefinition? Worldgen { get; set; }

    /// <summary>The <c>growth</c> object.</summary>
    public sealed class GrowthDefinition
    {
        /// <summary>Name of a registered <see cref="IGrowthLogic"/>. Required.</summary>
        public string? Logic { get; set; }

        /// <summary>Energy a growth signal starts with, at least 1. Required.</summary>
        public int? SignalEnergy { get; set; }

        /// <summary>Weight of growing straight up against the sideways choices, at least 0. Required.</summary>
        public int? UpProbability { get; set; }

        /// <summary>Height above the root below which no branch forks, at least 0. Required.</summary>
        public int? LowestBranchHeight { get; set; }

        /// <summary>Two ints <c>[min, max]</c> with 1 &lt;= min &lt;= max: growth steps to maturity. Required.</summary>
        public int[]? MaturitySteps { get; set; }

        /// <summary>The absolute world y no growth node rises above (a ceiling, not a height over the root); omitted
        /// means none.</summary>
        public int? MaxY { get; set; }

        /// <summary>Rows over the root a tree may always reach, even when its root stands at or above
        /// <see cref="MaxY"/> (default 0).</summary>
        public int? MinHeight { get; set; }

        /// <summary>Growth pulses one ash use feeds the tree, at least 1; omitted means the shared
        /// <c>SimulationConfig.AshGrowthPulses</c>.</summary>
        public int? FeedPulses { get; set; }

        /// <summary>A tag (<c>data/tags</c>) of blocks the tree grows through, replacing them (the stalk's clouds);
        /// omitted means none.</summary>
        public string? Overgrows { get; set; }

        /// <summary>Whether the tree also grows through other trees' non-persistent leaves and placement-replaceable cover
        /// such as grass, flowers and snow layers (default false).</summary>
        public bool? OvergrowsFoliage { get; set; }

        /// <summary>Whether the tree grows through water, replacing it (a mangrove's trunk and roots standing in the
        /// shallows); default false. No other fluid is ever overgrown.</summary>
        public bool? OvergrowsWater { get; set; }

        /// <summary>The tiered logic's whorls of short arms (<c>growth.logic: "tiered"</c>); required by that logic and
        /// refused by every other.</summary>
        public TiersDefinition? Tiers { get; set; }
    }

    /// <summary>The <c>growth.tiers</c> object; see <see cref="TreeTiers"/>.</summary>
    public sealed class TiersDefinition
    {
        /// <summary><c>[min, max]</c>, at least 1: trunk cells from one tier to the next. Required.</summary>
        public int[]? Gap { get; set; }

        /// <summary><c>[min, max]</c> within 1..4: arms per tier. Required.</summary>
        public int[]? Arms { get; set; }

        /// <summary>Longest arm in blocks, at least 1. Required.</summary>
        public int? MaxArm { get; set; }

        /// <summary>Lowest tier's arm length per block of the tree's energy (its height), above 0. Required.</summary>
        public float? Spread { get; set; }

        /// <summary>The chance (0..1) an arm cell sprouts a one-block twig to one side (default 0).</summary>
        public float? TwigChance { get; set; }

        /// <summary>The share (0..1) of the signal energy a tree may lose to its per-tree roll (default 0).</summary>
        public float? HeightVariation { get; set; }

        /// <summary><c>[min, max]</c>, at least 0: rows at the top of the trunk with no arm, the bare leader (default none).</summary>
        public int[]? Spike { get; set; }

        /// <summary>The shortest arm whose last cell droops one block, at least 0; 0 or omitted means none droops.</summary>
        public int? Droop { get; set; }
    }

    /// <summary>A climbing spiral round the trunk; omitted means none.</summary>
    public HelixDefinition? Helix { get; set; }

    /// <summary>The <c>helix</c> object.</summary>
    public sealed class HelixDefinition
    {
        /// <summary>The block the spiral is made of (not the wood, the leaves or a fluid). Required.</summary>
        public string? Block { get; set; }

        /// <summary>Heights one turn of the spiral climbs, at least 8 (default 16).</summary>
        public int? TurnHeight { get; set; }
    }

    /// <summary>The <c>thickness</c> object.</summary>
    public sealed class ThicknessDefinition
    {
        /// <summary>Diameter of a branch tip in pixels, 1..16. Required.</summary>
        public int? TipPx { get; set; }

        /// <summary>Exponent of the pipe model combining child diameters, finite and &gt; 0. Required.</summary>
        public float? PipeExponent { get; set; }

        /// <summary>Largest diameter in pixels, tipPx..128 (wide trunks span several blocks). Required.</summary>
        public int? MaxPx { get; set; }

        /// <summary>
        /// <c>[[height01, multiplier], ...]</c>: girth multiplier along the trunk, heights strictly
        /// increasing from exactly 0 and within 0..1, multipliers &gt; 0. Omitted means <c>[[0, 1]]</c>.
        /// </summary>
        public float[][]? GirthProfile { get; set; }

        /// <summary><c>circle</c> (default) or <c>square</c>; see <see cref="VoxelEngine.WorldGen.Trees.Shape.TrunkShape"/>.</summary>
        public string? TrunkShape { get; set; }

        /// <summary><c>block</c> (default) or <c>pixel</c>; see <see cref="TrunkRim"/>.</summary>
        public string? Rim { get; set; }

        /// <summary>Whether a growth node off the trunk chain inside a wide core's footprint (a limb leaving the trunk at a
        /// core's height) rasterizes as a full cube carrying the shells beyond it (default false).</summary>
        public bool? SolidLimbs { get; set; }
    }

    /// <summary>The <c>leafCluster</c> object.</summary>
    public sealed class LeafClusterDefinition
    {
        /// <summary><c>blob</c> (default), <c>cone</c>, <c>pad</c>, <c>fan</c> or <c>spray</c>; see <see cref="LeafClusterShape"/>.</summary>
        public string? Shape { get; set; }

        /// <summary>Cluster radius in blocks, 1..8. Required.</summary>
        public int? Radius { get; set; }

        /// <summary>Hydration a fresh leaf starts with, 1..<see cref="LeafState.MaxHydration"/>. Required.</summary>
        public int? Hydration { get; set; }

        /// <summary>Largest branch diameter (pixels) that still grows a cluster, 1..maxPx. Required.</summary>
        public int? TipMaxPx { get; set; }

        /// <summary>
        /// Cluster radius of a tree whose root is 1 px thick, 1..radius. The radius grows with the
        /// root diameter from here to <see cref="Radius"/> at <see cref="FullRadiusPx"/>. Defaults to
        /// <see cref="Radius"/>, which means the crown never scales.
        /// </summary>
        public int? MinRadius { get; set; }

        /// <summary>
        /// Root diameter (pixels) at which the cluster reaches its full <see cref="Radius"/>,
        /// 1..min(maxPx, 16): the world stores at most a full cube per wood cell. Defaults to 16
        /// (<see cref="WoodState.PixelsPerBlock"/>).
        /// </summary>
        public int? FullRadiusPx { get; set; }

        /// <summary>Leaves a leader tip (grown straight up) carries in a one-wide column above it, 0..hydration - 1
        /// (default 0).</summary>
        public int? Spire { get; set; }
    }

    /// <summary>One entry of the <c>features</c> array.</summary>
    public sealed class FeatureDefinition
    {
        /// <summary>Name of a registered <see cref="ITreeFeature"/>. Required; at most once per species.</summary>
        public string? Type { get; set; }

        /// <summary>Feature depth in blocks; default 0. <c>roots</c> needs at least 1, <c>buttress</c> takes 0,
        /// <c>root_flares</c> needs at least 1 (the tallest flare).</summary>
        public int? Depth { get; set; }
    }

    /// <summary>The <c>worldgen</c> object.</summary>
    public sealed class WorldgenDefinition
    {
        /// <summary>Eligible world profiles; omitted admits both existing profiles.</summary>
        public string[]? Profiles { get; set; }

        /// <summary><see cref="Biome"/> names the species grows in; non-empty, no duplicates. Required.</summary>
        public string[]? Biomes { get; set; }

        /// <summary>Chance per candidate column, 0..1. Required.</summary>
        public float? Density { get; set; }

        /// <summary>Dynamic-only density override; omitted keeps density.</summary>
        public float? DynamicDensity { get; set; }

        /// <summary>Explicit positive share of a biome's Dynamic weighted choice; omitted keeps its first species.</summary>
        public float? DynamicWeight { get; set; }

        /// <summary>Whether the species is planted only inside an oasis disc (an oasis palm), the
        /// biomes list then only naming the climate it belongs to. Default false.</summary>
        public bool? Oasis { get; set; }

        /// <summary>Minimum gap to another trunk in blocks, at least 0. Required.</summary>
        public int? Spacing { get; set; }

        /// <summary>Minimum gap in blocks to another tree of the same species (a landmark tree), at least 0; 0 or
        /// absent keeps only <see cref="Spacing"/>.</summary>
        public int? LandmarkSpacing { get; set; }

        /// <summary>Largest height step across the footprint, at least 0. Required.</summary>
        public int? MaxSlope { get; set; }

        /// <summary>Soil depth the column needs, at least 0; default 0.</summary>
        public int? MinSoil { get; set; }

        /// <summary>Lowest ground height the species grows on. Required, &lt;= <see cref="MaxGround"/>.</summary>
        public int? MinGround { get; set; }

        /// <summary>Highest ground height the species grows on. Required.</summary>
        public int? MaxGround { get; set; }

        /// <summary>Share of the forest-openness thinning applied, 0..1; default 1.</summary>
        public float? Openness { get; set; }

        /// <summary>Share of the Dynamic desert's life zones applied, 0..1; default 0. At 1 the species
        /// grows nowhere on dead sand, thinly in the plain desert and fully in a lively stretch (DesertZones).</summary>
        public float? DesertLife { get; set; }

        /// <summary>Whether the species keeps out of the spawn clearing; default true.</summary>
        public bool? SpawnClear { get; set; }

        /// <summary>
        /// The facing block worldgen lays as this species' fallen (hollow) log on the floor of the
        /// biomes it is the tree of (<c>"block/hollow_oak_log"</c> or a bare block name); omitted
        /// means the species lays no fallen logs.
        /// </summary>
        public string? FallenLog { get; set; }

        /// <summary>
        /// The blocks the species roots on (<c>["block/sand"]</c>): a sapling planted on any other ground is refused,
        /// whatever <see cref="MinSoil"/> says. Omitted keeps the soil rule (grass or dirt when <see cref="MinSoil"/>
        /// is above 0, any solid ground otherwise). Worldgen still decides by <see cref="MinSoil"/>, which keeps a
        /// species off bare-rock columns (a mesa cap, a ravine floor).
        /// </summary>
        public string[]? Ground { get; set; }

        /// <summary>
        /// The deepest water, in blocks, the species roots in: a flooded column at most this deep takes the tree with
        /// its base one above the water surface, its roots reaching down through the water to the floor (a mangrove).
        /// Needs <c>growth.overgrowsWater</c> and a <c>roots</c> feature deeper than it. Default 0: never in water.
        /// </summary>
        public int? WadeDepth { get; set; }
    }
}
