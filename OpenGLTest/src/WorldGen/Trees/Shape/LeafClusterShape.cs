namespace VoxelEngine.WorldGen.Trees.Shape;

/// <summary>The volume a species' leaf cluster fills around a branch tip.</summary>
public enum LeafClusterShape : byte
{
    /// <summary>A rounded blob (broadleaf).</summary>
    Blob = 0,

    /// <summary>A downward-widening cone (conifer).</summary>
    Cone = 1,

    /// <summary>
    /// A flat cap resting on the tip (umbrella pads): a disc at the tip's own level and a slightly
    /// wider one just above it, nothing below, so the limb under the pad stays bare.
    /// </summary>
    Pad = 2,

    /// <summary>
    /// A flat cap resting on the tip with its fronds drooping one level below (a palm): the pad's
    /// discs — <c>max(1, radius - 1)</c> at the tip's own level and <c>radius</c> one
    /// above — plus the full disc of <c>radius</c> one level below, so the crown has
    /// some depth. Nothing deeper, so the trunk under it stays bare.
    /// </summary>
    Fan = 3,

    /// <summary>
    /// A flat spray of needles round a conifer's arm tip: the diamond (Manhattan) of <c>radius</c> at the tip's own
    /// level and the diamond one smaller one level above, nothing below (a lone cell at radius 1: the leaf point over
    /// the trunk's top). One leaf thick, so the tiers of a tiered tree stay apart and the trunk shows between them.
    /// </summary>
    Spray = 4,

    /// <summary>
    /// A palm's crown of long drooping fronds round its one tip: a plus of leaves capping the tip, and eight one-leaf
    /// arms (four along the axes, <c>radius</c> long, four along the diagonals, two thirds of that) that leave the tip
    /// at its level, run out and then droop a level a block, a five-long arm's end hanging three levels under the tip
    /// (<see cref="LeafCluster.FrondProfile"/>). Its hydration falls by one per block out along a frond (the
    /// horizontal Chebyshev distance), not per Manhattan step, so a long drooping frond keeps its leaves.
    /// </summary>
    Frond = 5,
}
