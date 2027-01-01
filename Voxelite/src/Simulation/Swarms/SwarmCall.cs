using System;

namespace VoxelEngine.Simulation.Swarms;

/// <summary>The swarm a weapon calls (a bow's <c>bow.swarm</c>, a blade's <c>hitSwarm</c>): its kind and how many come,
/// <paramref name="Min"/> to <paramref name="Max"/>.</summary>
public sealed record SwarmCall(SwarmKind Kind, int Min, int Max)
{
    /// <summary>How many come for <paramref name="share"/> (0..1): a bow's draw, a blade's roll.</summary>
    public int CountFor(float share) =>
        Min + (int)MathF.Round((Max - Min) * MathUtils.Clamp01(share), MidpointRounding.AwayFromZero);
}
