namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// One size class of the trailed ranges (<see cref="TrailRanges"/>): how far apart its candidates lie, how large and how
/// high a body it lays, and the ceiling its rock may reach.
/// </summary>
internal sealed record TrailRangeTier
{
    internal required int CellBlocks { get; init; }
    internal required int Salt { get; init; }
    internal required float Chance { get; init; }
    internal required (float Min, float Max) HalfLength { get; init; }
    internal required (float Min, float Max) Width { get; init; }
    internal required (float Min, float Max) Height { get; init; }
    internal required float MinClampedHeight { get; init; }
    internal required float MaxBend { get; init; }
    internal required float Ceiling { get; init; }
    internal required float Teeth { get; init; }
    internal required float RibBlocks { get; init; }

    /// <summary>Whether the class stands through the block clouds, and so has its own snow line and parts the clouds.</summary>
    internal required bool Great { get; init; }

    /// <summary>The farthest a column of any range of the class can lie from its middle.</summary>
    internal float MaxReach => CraggyRangeSite.ReachOf(HalfLength.Max, Width.Max) + MaxBend;
}
