namespace VoxelEngine.WorldGen.Shrines;

/// <summary>
/// The size and layout of a surface shrine: one to three stepped tiers under a chamber the stairs down start in. In its
/// frame the way down ends at (0, 0, 0), the chamber's floor, and v runs out of the front.
/// </summary>
internal readonly record struct ShrineTempleShape(int Tiers, bool OpenTop, bool Fallen)
{
    internal const int TierHeight = 4;
    internal const int TierRun = 3;

    /// <summary>The chamber inside its walls: this far to each side, back and front.</summary>
    internal const int ChamberHalf = 3;
    internal const int ChamberBack = -6;
    internal const int ChamberFront = 3;
    internal const int ChamberHeight = 5;

    /// <summary>The top tier's edges.</summary>
    internal const int TopHalf = 6;
    internal const int TopBack = -10;
    internal const int TopFront = 6;

    /// <summary>The front stairs' half width.</summary>
    internal const int StairHalf = 2;

    /// <summary>How high the chamber's floor stands over the ground.</summary>
    internal int Rise => Tiers * TierHeight;

    internal int Half => TopHalf + (Tiers - 1) * TierRun;
    internal int Back => TopBack - (Tiers - 1) * TierRun;
    internal int Front => TopFront + (Tiers - 1) * TierRun;

    /// <summary>The foot of the front stairs.</summary>
    internal int StairFoot => TopFront + Rise;

    /// <summary>The highest cell over the chamber's floor.</summary>
    internal int Top => ChamberHeight + 5;
}
