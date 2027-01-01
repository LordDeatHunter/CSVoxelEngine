using System;

namespace VoxelEngine.WorldGen.Trees;

/// <summary>
/// What a species' <see cref="TreeTiers"/> answer for one tree, kept while its thread grows it: every step of every pulse
/// asks for the same tiers, arms and twigs, each a few hashes. A pure memo of the species, the root cell and the energy.
/// </summary>
internal sealed class TierPlan
{
    private const int Sides = 4;
    // Arm cells a twig is remembered for; one farther out is hashed again
    private const int Runs = 16;
    private const sbyte Unasked = -2;

    [ThreadStatic] private static TierPlan? t_plan;

    private TreeSpecies? _species;
    private TreeTiers _tiers = null!;
    private int _rootX, _rootY, _rootZ, _energy;
    private ulong _key;
    private int _featureLevels;
    // By height over the root: the sides the trunk forks to. By height and side: an arm's reach there, forked or not
    private int[] _masks = [];
    private int[] _lengths = [];
    private sbyte[] _twigs = [];

    /// <summary>The plan of the tree <paramref name="graph"/> roots, growing with <paramref name="energy"/>.</summary>
    internal static TierPlan Of(TreeSpecies species, TreeGraph graph, int energy)
    {
        var plan = t_plan ??= new TierPlan();
        if (plan._species != species || plan._energy != energy || plan._rootX != graph.RootX || plan._rootY != graph.RootY
            || plan._rootZ != graph.RootZ)
            plan.Build(species, graph, energy);
        return plan;
    }

    private void Build(TreeSpecies species, TreeGraph graph, int energy)
    {
        (_species, _tiers, _energy) = (species, species.Tiers!, energy);
        (_rootX, _rootY, _rootZ) = (graph.RootX, graph.RootY, graph.RootZ);
        _key = TreeTiers.KeyOf(_rootX, _rootY, _rootZ, energy);
        _featureLevels = TreeGraph.FeatureLevels(species);

        // Every step costs an energy, so no node a signal stands on is higher
        var heights = Math.Max(0, energy);
        _masks = new int[heights];
        _lengths = new int[heights * Sides];
        _twigs = new sbyte[heights * Sides * Runs];
        Array.Fill(_twigs, Unasked);
        for (var tier = species.LowestBranchHeight; tier < heights; tier = _tiers.NextTier(_key, tier))
            if (tier >= 0) _masks[tier] = _tiers.ArmMask(_key, tier);
        for (var i = 0; i < _lengths.Length; i++)
            _lengths[i] = _tiers.ArmLength(_key, energy, species.LowestBranchHeight, i / Sides, i % Sides);
    }

    /// <summary>The sides (bits) the trunk grows arms to at <paramref name="height"/>: 0 between two tiers.</summary>
    internal int ArmMask(int height) => (uint)height < (uint)_masks.Length ? _masks[height] : 0;

    /// <summary><see cref="TreeTiers.ArmLength"/> of this tree.</summary>
    internal int ArmLength(int height, int side) =>
        (uint)height < (uint)_masks.Length && (uint)side < Sides
            ? _lengths[height * Sides + side]
            : _tiers.ArmLength(_key, _energy, _species!.LowestBranchHeight, height, side);

    /// <summary><see cref="TreeTiers.TwigSide"/> of this tree.</summary>
    internal int TwigSide(int height, int side, int run)
    {
        if ((uint)height >= (uint)_masks.Length || (uint)side >= Sides || (uint)run >= Runs)
            return _tiers.TwigSide(_key, height, side, run);
        ref var twig = ref _twigs[(height * Sides + side) * Runs + run];
        if (twig == Unasked) twig = (sbyte)_tiers.TwigSide(_key, height, side, run);
        return twig;
    }

    /// <summary>Whether the arm of the tier at <paramref name="height"/> droops: a long enough arm, and its drooped tip
    /// above the levels a tree rebuilt from the world reads as features.</summary>
    internal bool Droops(int height, int length) => _tiers.Droops(length) && height - 1 >= _featureLevels;
}
