using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Trees.Features;
using VoxelEngine.WorldGen.Trees.Logics;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Trees;

/// <summary>
/// One compiled, immutable tree species (<c>assets/data/trees/&lt;name&gt;.json</c> through
/// <see cref="TreeSpeciesCompiler"/>): resolved block ids, the growth logic and features from
/// their registries, and validated numbers with defaults applied.
/// </summary>
public sealed class TreeSpecies
{
    /// <summary>The species key: its file name.</summary>
    public required string Name { get; init; }

    /// <summary>The wood block id.</summary>
    public required ushort WoodId { get; init; }

    /// <summary>The leaves block id, 0 for a leafless species.</summary>
    public required ushort LeavesId { get; init; }

    /// <summary>Whether the species grows leaves; the leaf fields below are meaningful only then.</summary>
    public bool HasLeaves => LeavesId != 0;

    /// <summary>The direction chooser <c>growth.logic</c> named.</summary>
    public required IGrowthLogic Logic { get; init; }

    /// <summary>Energy a growth signal starts with.</summary>
    public required int SignalEnergy { get; init; }

    /// <summary>Weight of growing straight up.</summary>
    public required int UpProbability { get; init; }

    /// <summary>Height above the root below which no branch forks.</summary>
    public required int LowestBranchHeight { get; init; }

    /// <summary>The tiered logic's whorls of short arms (<c>growth.tiers</c>); set exactly when <see cref="Logic"/> is
    /// the <c>tiered</c> logic.</summary>
    public TreeTiers? Tiers { get; init; }

    /// <summary>Fewest growth steps to maturity.</summary>
    public required int MaturityStepsMin { get; init; }

    /// <summary>Most growth steps to maturity.</summary>
    public required int MaturityStepsMax { get; init; }

    /// <summary>Whether a limb node inside a wide core's footprint rasterizes as a full cube carrying the shells beyond it
    /// (<c>thickness.solidLimbs</c>).</summary>
    public bool SolidLimbs { get; init; }

    /// <summary>The absolute world y no growth node rises above (<see cref="int.MaxValue"/> for none).</summary>
    public int MaxY { get; init; } = int.MaxValue;

    /// <summary>Rows over its root a tree may always reach, whatever <see cref="MaxY"/> says.</summary>
    public int MinHeight { get; init; }

    /// <summary>Growth pulses one ash use feeds the tree.</summary>
    public int FeedPulses { get; init; } = SimulationConfig.AshGrowthPulses;

    /// <summary>The highest world y a growth node of a tree rooted at <paramref name="rootY"/> may stand at: the species'
    /// ceiling, or <see cref="MinHeight"/> over the root when the root stands near or above it.</summary>
    public int CeilingFor(int rootY) => Math.Max(MaxY, rootY + MinHeight);

    /// <summary>The tag of blocks the tree grows through, replacing them (<c>growth.overgrows</c>), or null.</summary>
    public string? OvergrowTag { get; init; }

    /// <summary>Whether the tree also grows through other trees' non-persistent leaves and placement-replaceable cover
    /// (<c>growth.overgrowsFoliage</c>).</summary>
    public bool OvergrowsFoliage { get; init; }

    /// <summary>Whether the tree grows through water, replacing it (<c>growth.overgrowsWater</c>, a mangrove).</summary>
    public bool OvergrowsWater { get; init; }

    /// <summary>Whether the tree's growth may replace the cell (<paramref name="id"/>, <paramref name="state"/>): a block
    /// of its <see cref="OvergrowTag"/>, or with <see cref="OvergrowsFoliage"/> another tree's non-persistent leaf or a
    /// placement-replaceable cover, or with <see cref="OvergrowsWater"/> water. Never its own wood, any other fluid or
    /// anything else.</summary>
    public bool Overgrows(ushort id, byte state)
    {
        if (id == 0 || id == WoodId) return false;
        if (BlockType.IsFluid(id)) return OvergrowsWater && id == TerrainGenerator.SeaBlock;
        if (OvergrowTag != null && ContentRegistry.IsInTag(OvergrowTag, id)) return true;
        if (!OvergrowsFoliage) return false;
        return (TreeGenerator.IsLeaf(id) && !LeafState.IsPersistent(state)) || BlockType.IsReplaceableByPlacement(id, state);
    }

    /// <summary>The block of the climbing spiral round the trunk, 0 for none.</summary>
    public ushort HelixId { get; init; }

    /// <summary>Heights one turn of the climbing spiral climbs.</summary>
    public int HelixTurnHeight { get; init; }

    /// <summary>Branch tip diameter in pixels.</summary>
    public required int TipPx { get; init; }

    /// <summary>Pipe-model exponent combining child diameters.</summary>
    public required float PipeExponent { get; init; }

    /// <summary>Largest diameter in pixels.</summary>
    public required int MaxPx { get; init; }

    /// <summary>Girth multiplier along the trunk, heights strictly increasing from 0.</summary>
    public required IReadOnlyList<(float Height01, float Multiplier)> GirthProfile { get; init; }

    /// <summary>Cross-section of the wood.</summary>
    public required TrunkShape TrunkShape { get; init; }

    /// <summary>How a wide trunk's rim meets the cell grid.</summary>
    public required TrunkRim Rim { get; init; }

    /// <summary>Leaf cluster volume (meaningful only when <see cref="HasLeaves"/>).</summary>
    public required LeafClusterShape LeafShape { get; init; }

    /// <summary>Leaf cluster radius in blocks (meaningful only when <see cref="HasLeaves"/>).</summary>
    public required int LeafRadius { get; init; }

    /// <summary>Hydration a fresh leaf starts with (meaningful only when <see cref="HasLeaves"/>).</summary>
    public required int LeafHydration { get; init; }

    /// <summary>Leaves a leader tip (one grown straight up) carries in a one-wide column above it, the spire of a
    /// conifer, 0..<see cref="LeafHydration"/> - 1 (see <see cref="LeafCluster.InSpire"/>).</summary>
    public int LeafSpire { get; init; }

    /// <summary>The farthest a leaf stands from its tip along any axis: the larger of <see cref="LeafRadius"/> and
    /// <see cref="LeafSpire"/>, which bounds every per-tip leaf scan.</summary>
    public int LeafReach => Math.Max(LeafRadius, LeafSpire);

    /// <summary>Largest branch diameter still growing a cluster (meaningful only when <see cref="HasLeaves"/>).</summary>
    public required int TipMaxPx { get; init; }

    /// <summary>
    /// Cluster radius of a tree whose root is 1 px thick; the radius grows with the root diameter up to
    /// <see cref="LeafRadius"/> (meaningful only when <see cref="HasLeaves"/>).
    /// </summary>
    public required int LeafMinRadius { get; init; }

    /// <summary>
    /// Root diameter (pixels) at which the cluster reaches <see cref="LeafRadius"/> (meaningful only
    /// when <see cref="HasLeaves"/>).
    /// </summary>
    public required int LeafFullRadiusPx { get; init; }

    /// <summary>The hanging block grown under the crown, 0 for none (meaningful only when <see cref="HasLeaves"/>).</summary>
    public ushort VineId { get; init; }

    /// <summary>The chance a leaf with free air under it hangs a vine.</summary>
    public float VineChance { get; init; }

    /// <summary>The longest vine in blocks.</summary>
    public int VineMaxLength { get; init; }

    /// <summary>The chance a tree hangs any vines at all: one roll per tree (<see cref="TreeRasterizer.HangsVines"/>).</summary>
    public float VineTreeChance { get; init; } = 1f;

    /// <summary>The farthest a vine's leaf lies sideways from the trunk's top, in blocks (Chebyshev).</summary>
    public int VineNearTrunk { get; init; } = int.MaxValue;

    /// <summary>Whether vines hang only under the <see cref="FruitLeavesId"/> leaves.</summary>
    public bool VineUnderFruit { get; init; }

    /// <summary>A second leaf block scattered through the crown (an apple tree's fruiting leaves), 0 for none. It is the
    /// species' leaf as much as <see cref="LeavesId"/> is: it decays, fells and regrows with the crown.</summary>
    public ushort FruitLeavesId { get; init; }

    /// <summary>The share of the crown's leaf cells that are <see cref="FruitLeavesId"/>, on average.</summary>
    public float FruitLeafShare { get; init; }

    /// <summary>Whether <paramref name="id"/> is one of the species' leaf blocks (its leaves or its fruit leaves).</summary>
    public bool IsOwnLeaf(ushort id) => id != 0 && (id == LeavesId || id == FruitLeavesId);

    /// <summary>Post-growth features, each type at most once.</summary>
    public required IReadOnlyList<TreeFeatureSpec> Features { get; init; }

    /// <summary>Worldgen placement, null when the species never generates naturally.</summary>
    public required TreeWorldgenRules? Worldgen { get; init; }
}
