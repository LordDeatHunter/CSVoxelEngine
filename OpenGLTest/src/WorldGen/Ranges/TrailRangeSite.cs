namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// One trailed range (<see cref="TrailRanges"/>): the body it shares its shape with a craggy range through, and the trails
/// up its flanks. Immutable and a pure function of its cell and the seed, so it is safe in the verdict cache.
/// </summary>
internal sealed class TrailRangeSite(TrailRangeTier tier, CraggyRangeSite body, float teethPhase, RangeTrail[] trails)
{
    internal TrailRangeTier Tier { get; } = tier;
    internal CraggyRangeSite Body { get; } = body;

    /// <summary>Where on their noise this range's crest teeth lie.</summary>
    internal float TeethPhase { get; } = teethPhase;

    /// <summary>The trails, the one that runs from the foot to near the top first.</summary>
    internal RangeTrail[] Trails { get; } = trails;

    /// <summary>The nearest point of any trail within <paramref name="reach"/> blocks of (x, z).</summary>
    internal bool TryTrail(float x, float z, float reach, out TrailPoint nearest)
    {
        nearest = default;
        var found = false;
        foreach (var trail in Trails)
        {
            if (!trail.TryNearest(x, z, reach, out var point) || found && point.Past >= nearest.Past) continue;
            nearest = point;
            found = true;
        }
        return found;
    }
}
