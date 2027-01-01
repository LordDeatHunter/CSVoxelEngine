using System;
using VoxelEngine.WorldGen.Sky.Islands;

namespace VoxelEngine.WorldGen.Sky.Ground;

/// <summary>
/// How the land beside a column lies against its top: the farthest <see cref="Drop"/> to one of its four neighbors
/// (<see cref="SkyGroundConfig.OpenDrop"/> where one is open sky) and the highest <see cref="Rise"/> of one over it. Water
/// counts as ground.
/// </summary>
internal readonly record struct SkySlope(int Drop, int Rise)
{
    /// <summary>The slope at the top of a span of <paramref name="body"/>.</summary>
    internal static SkySlope Of(SkyIslandBody body, int x, int z, int top) => default(SkySlope)
        .With(StepTo(body.At(x + 1, z), top)).With(StepTo(body.At(x - 1, z), top))
        .With(StepTo(body.At(x, z + 1), top)).With(StepTo(body.At(x, z - 1), top));

    /// <summary>The slope at the top of a column of <paramref name="island"/>, its neighbors asked one by one.</summary>
    internal static SkySlope Of(in SkyIsland island, int x, int z, int top) => default(SkySlope)
        .With(StepTo(island, x + 1, z, top)).With(StepTo(island, x - 1, z, top))
        .With(StepTo(island, x, z + 1, top)).With(StepTo(island, x, z - 1, top));

    /// <summary>The slope at the top of local column (x, z) of island <paramref name="k"/> of a chunk column's shapes.</summary>
    internal static SkySlope Of(SkyColumnShapes shapes, int k, int x, int z, int top) => default(SkySlope)
        .With(StepTo(shapes, k, x + 1, z, top)).With(StepTo(shapes, k, x - 1, z, top))
        .With(StepTo(shapes, k, x, z + 1, top)).With(StepTo(shapes, k, x, z - 1, top));

    private SkySlope With(int step) => new(Math.Max(Drop, -step), Math.Max(Rise, step));

    /// <summary>How far the land of <paramref name="island"/> in column (x, z) lies over <paramref name="top"/>, below it when
    /// negative.</summary>
    internal static int StepTo(in SkyIsland island, int x, int z, int top) => island.Plan is { } plan ? StepTo(plan.Body.At(x, z), top)
        : SkyIslandGenerator.TryGetColumn(island, x, z, out _, out _, out var water) ? water - top : -SkyGroundConfig.OpenDrop;

    private static int StepTo(SkyColumnShapes shapes, int k, int x, int z, int top) =>
        shapes.TryGet(k, x, z, out _, out _, out var water) ? water - top : -SkyGroundConfig.OpenDrop;

    // Land hanging clear over the top is no neighbor of it: the first span from above that reaches down to it is
    private static int StepTo(ReadOnlySpan<SkySpan> beside, int top)
    {
        for (var i = beside.Length - 1; i >= 0; i--)
            if (beside[i].Bottom <= top + 1) return Math.Max(beside[i].Water - top, -SkyGroundConfig.OpenDrop);
        return -SkyGroundConfig.OpenDrop;
    }
}
