namespace VoxelEngine.WorldGen.Trees.Logics;

/// <summary>
/// How a palm's trunk leans (<see cref="PalmGrowthLogic"/>): the cumulative shares of the trees that take fewer than one,
/// two, ... sideways steps (<paramref name="StepShares"/>), how far above the lowest branch height the first step may
/// start (<paramref name="StartSpread"/>), the cells from each step to the next (<paramref name="Gaps"/>, one per
/// possible step), and which of a diagonal lean's steps go to its second side (every <paramref name="CrossEvery"/>th).
/// </summary>
internal sealed record PalmLean(float[] StepShares, int StartSpread, int[] Gaps, int CrossEvery)
{
    /// <summary>The oasis palm: none to three steps, well apart.</summary>
    internal static readonly PalmLean Upright = new([0.2f, 0.55f, 0.9f], 3, [3, 4, 5], 2);

    /// <summary>The coconut palm: three to five steps crowded at the foot, so the trunk leans out low and curves up.</summary>
    internal static readonly PalmLean Bowed = new([0f, 0f, 0f, 0.3f, 0.75f], 2, [1, 2, 2, 3, 3], 3);
}
