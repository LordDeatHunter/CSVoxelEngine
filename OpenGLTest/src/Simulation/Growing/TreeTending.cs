using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Simulation.Growing;

/// <summary>
/// Grows trees in play: a planted sapling on its clock, and one pushed on by ash, a spell or a script. Owned by
/// <see cref="World"/>; main thread only.
/// </summary>
internal sealed class TreeTending(World world, ChunkManager chunks, FluidManager fluids, LeafDecayManager leafDecay,
    FallingBlockManager falling)
{
    private readonly TreeGrowthWriter _writer = new();
    // The sapling clock's grow callback, built once: a method group allocates a delegate each time it is converted
    private Func<string, int, int, int, int, TreeGrowthResult>? _growTree;

    /// <summary>The saplings growing on their own (<see cref="SaplingManager"/>), saved with the stations.</summary>
    internal SaplingManager Saplings { get; } = new();

    /// <summary>One frame of the sapling clock; authoritative worlds only.</summary>
    internal void Update(float deltaTime) => Saplings.Update(deltaTime, chunks, _growTree ??= TryGrowTree);

    /// <summary>
    /// Grows the tree of the named species rooted in column (<paramref name="x"/>,
    /// <paramref name="z"/>) by up to <paramref name="steps"/> growth pulses, or plants a sapling
    /// on the column's ground when it has no such tree (<see cref="TreeGrowthWriter"/>). Main
    /// thread only; this is the scripted visual tests' <c>grow</c> op's entry point.
    /// <paramref name="yHint"/> centers the column scan (the generated ground + 1). Refused with
    /// <see cref="TreeGrowthStatus.NotGrowable"/> while the world is still loading or for an
    /// unknown species.
    /// </summary>
    public TreeGrowthResult TryGrowTree(string speciesName, int x, int yHint, int z, int steps)
    {
        var species = world.IsPlaying ? TreeSpeciesRegistry.TryGet(speciesName) : null;
        if (species == null)
            return new TreeGrowthResult(TreeGrowthStatus.NotGrowable, x, yHint, z, 0, 0, 0, 0);

        var result = _writer.Grow(chunks, species, x, yHint, z, steps, WorldGenerationConfig.Seed,
            fluids, leafDecay, falling.OverlapsAny);

        // One synchronous remesh at the root so the grow frame already shows the base; the
        // writer's MarkDirty batch rebuilds every other touched chunk asynchronously. Never loop
        // immediate remeshes here, and never use RemeshAfterBatchEdit: tree blocks are
        // light-neutral, and it would dirty the whole light radius around every touched chunk.
        if (result.MeshCellsWritten > 0)
        {
            var rootCell = new Vector3(result.RootX, result.RootY, result.RootZ);
            chunks.ImmediateRemeshWithBorders(VoxelCoords.ChunkPosOf(rootCell), rootCell);
        }

        // A freshly planted sapling joins the sapling clock and grows on its own over the next
        // few minutes (SaplingManager); an existing tree the call grew needs no clock
        if (result.Status == TreeGrowthStatus.Planted)
            Saplings.Schedule(species.Name, result.RootX, result.RootY, result.RootZ);
        return result;
    }
}
