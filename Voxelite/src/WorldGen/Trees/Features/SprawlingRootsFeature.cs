using System;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Trees.Features;

/// <summary>
/// Sprawling roots: thick roots that leave a wide trunk on every side, wander out over the ground up to <c>depth</c>
/// blocks past it and step down where the ground does. Full cubes like a buttress fin, so the
/// trunk's shells chain through the part inside its footprint and no root floats over the floor. A root stops at
/// anything in its way and never hangs over a drop. Feature nodes, so never leaf tips. Stateless; a side draws from its
/// own hash of the tree's roll, so the stream never depends on the surroundings.
/// </summary>
internal sealed class SprawlingRootsFeature : ITreeFeature
{
    /// <summary>The feature's <c>type</c> in a species' <c>features</c>.</summary>
    internal const string FeatureName = "sprawling_roots";

    private const float TurnChance = 0.38f;

    /// <inheritdoc />
    public string Name => FeatureName;

    /// <inheritdoc />
    public void Apply(TreeGraph graph, TreeSpecies species, ITreeSpace space, int depth, SplitMix64 rng)
    {
        var roll = rng.NextULong();
        var radius = TreeRasterizer.BlockRadius(graph[TreeGraph.Root].ThicknessPx);
        if (radius == 0) return;
        for (var dir = 0; dir < TreeDirections.Up; dir++)
            Root(graph, space, dir, radius, depth, new SplitMix64(roll + (ulong)dir));
    }

    private static void Root(TreeGraph graph, ITreeSpace space, int dir, int radius, int depth, SplitMix64 rng)
    {
        const float px = WoodState.PixelsPerBlock;
        var pipe = MathF.Min(graph[TreeGraph.Root].PipePx, px);
        var length = radius + Math.Max(1, (int)(depth * (0.5f + 0.5f * rng.NextFloat())));
        // A root bends to one side only, so it sprawls out and never curls back on itself
        var aside = dir < 2 ? 2 : 0;
        if (rng.NextFloat() < 0.5f) aside++;
        var node = TreeGraph.Root;
        for (var run = 1; run <= length; run++)
        {
            var step = run > radius + 1 && rng.NextFloat() < TurnChance ? aside : dir;
            int x = graph[node].X + TreeDirections.Dx[step], y = graph[node].Y, z = graph[node].Z + TreeDirections.Dz[step];
            if (graph.Occupies(x, y, z) || !space.IsFree(x, y, z)) return;
            var drops = space.IsFree(x, y - 1, z);
            if (drops && (run <= radius || space.IsFree(x, y - 2, z))) return;
            node = Add(graph, node, step, pipe, px);
            if (drops) node = Add(graph, node, TreeDirections.Down, pipe, px);
        }
    }

    private static int Add(TreeGraph graph, int parent, int dir, float pipe, float px)
    {
        var node = graph.AddChild(parent, dir, px, feature: true);
        graph.SetThickness(node, pipe, px);
        return node;
    }
}
