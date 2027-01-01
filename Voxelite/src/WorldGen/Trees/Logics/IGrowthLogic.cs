using System;

namespace VoxelEngine.WorldGen.Trees.Logics;

/// <summary>
/// The direction chooser a tree species' <c>growth.logic</c> names (oak, conifer, cactus, ...).
/// <see cref="TreeGrower.Pulse(TreeGraph, TreeSpecies, ITreeSpace, SplitMix64, int)"/> pre-fills
/// the six direction weights and the logic reshapes them; blocked directions are masked after
/// the logic runs, so a logic can never grow into an occupied or terrain cell. Implementations
/// must hold no mutable state, because the generation worker threads call them concurrently;
/// every random draw comes from the <see cref="SplitMix64"/> passed in.
/// </summary>
public interface IGrowthLogic
{
    /// <summary>The name a species' <c>growth.logic</c> refers to.</summary>
    string Name { get; }

    /// <summary>
    /// The energy every pulse of one tree starts with, rolled once per tree (Dynamic Trees'
    /// per-tree energy variation). Must return 1..<see cref="TreeSpecies.SignalEnergy"/>.
    /// </summary>
    int TreeEnergy(TreeSpecies species, SplitMix64 rng);

    /// <summary>
    /// Reshapes the direction weights at the signal's node. <paramref name="weights"/> has six
    /// entries in <c>Chunk.CubeFaces</c> order, pre-filled by <see cref="TreeGrower"/>; the
    /// logic may raise, lower or zero entries.
    /// </summary>
    void AdjustWeights(in GrowthSignal signal, Span<float> weights);

    /// <summary>
    /// Called when the chosen direction differs from <see cref="GrowthSignal.IncomingDir"/>,
    /// with the energy left after the step; returns the remaining energy. The grower clamps the
    /// result to 0..<paramref name="energy"/>, so a turn can cost energy but never add any.
    /// </summary>
    int EnergyAfterTurn(in GrowthSignal signal, int chosenDir, int energy);

    /// <summary>
    /// The farthest (Chebyshev, in blocks) a growth node of the species may stand from the root column, which sizes
    /// <see cref="Shape.TreeRasterizer.ReachOf"/>. By default the energy left once a signal reaches
    /// <c>lowestBranchHeight</c>: the grower closes every side of the trunk below it, so a signal spends at least that
    /// much climbing before it may turn. A logic that bounds its limbs tighter returns that bound.
    /// </summary>
    int MaxSpread(TreeSpecies species) => Math.Max(0, species.SignalEnergy - species.LowestBranchHeight);

    /// <summary>
    /// Whether the grower lets this logic's down weight through (<c>TreeGrower.MaskBlocked</c>); false by default, so a
    /// signal never descends. A logic that returns true must only step down over <see cref="TreeGraph.FeatureLevels"/>
    /// of the root, never below it, so <see cref="Shape.TreeRasterizer.ReachOf"/> and <see cref="TreeGraph.FromWorld"/>
    /// stay exact (the tiered logic's drooping arm tips).
    /// </summary>
    bool MayDescend => false;

    /// <summary>
    /// Whether this logic's thick trunk steps aside as it climbs; false by default, so only the nodes straight over the
    /// root grow shells (<see cref="Shape.TreeRasterizer.TrunkChain"/>). Where it is true every growth node that is wide
    /// enough does, whichever column it stands in.
    /// </summary>
    bool LeansTrunk => false;
}
