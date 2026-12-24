using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.SkyMobs;

/// <summary>
/// The fixed line of a <see cref="Galeraptor"/>'s raking swoop, planned once when the swoop is committed
/// (<see cref="Aim"/>) and never changed after: from where the raptor hangs (<see cref="Start"/>) straight down to
/// where its target's chest was (<see cref="Strike"/>), then on along the same heading to where it comes down
/// (<see cref="End"/>), on the ground a few blocks past the target when there is ground there, so a swoop that touched
/// nobody leaves it sitting in a blade's reach of where its target stood. GL-free.
/// </summary>
/// <param name="Start">The body center the swoop leaves from.</param>
/// <param name="Strike">Where the target's chest was when the line was fixed.</param>
/// <param name="End">The body center the swoop ends at.</param>
/// <param name="Forward">The unit ground-plane heading of the whole line.</param>
/// <param name="Lands">Whether <see cref="End"/> rests on ground (else it ends in the air, with none under the line).</param>
/// <param name="GroundY">The height of the ground the target stood on, where the line is marked.</param>
public readonly record struct SwoopPlan(Vector3 Start, Vector3 Strike, Vector3 End, Vector3 Forward, bool Lands,
    float GroundY)
{
    /// <summary>The length of the stoop, from <see cref="Start"/> to <see cref="Strike"/>.</summary>
    public float StoopLength => Vector3.Distance(Start, Strike);

    /// <summary>The whole length flown, the stoop and the tail after it.</summary>
    public float Length => StoopLength + Vector3.Distance(Strike, End);

    /// <summary>The unit direction flown once <paramref name="traveled"/> blocks of the line are behind.</summary>
    public Vector3 DirectionAt(float traveled)
    {
        var (from, to) = traveled < StoopLength ? (Start, Strike) : (Strike, End);
        var along = to - from;
        return along.LengthSquared() > 1e-6f ? Vector3.Normalize(along) : Forward;
    }

    /// <summary>The ground mark of the line: the strip from under <see cref="Start"/> to under <see cref="End"/>, filling
    /// in over <paramref name="seconds"/>.</summary>
    public RaptorMark Mark(float seconds)
    {
        var from = new Vector3(Start.X, GroundY, Start.Z);
        var across = new Vector3(End.X - Start.X, 0f, End.Z - Start.Z).Length();
        return RaptorMark.Swoop(from, Forward, across, seconds);
    }

    /// <summary>
    /// Plans the swoop of a raptor whose body (<paramref name="halfExtents"/>) hangs at <paramref name="start"/> at a
    /// target whose eye is at <paramref name="targetEye"/>, heading along <paramref name="facing"/> when the target is
    /// straight below. The tail runs as far past the chest as <see cref="GaleraptorConfig.SwoopTailMaxBlocks"/> allows
    /// while its end still has ground under it (and a little further along, so the skid stays on the island) and room
    /// for the body; with no such spot it ends in the air <see cref="GaleraptorConfig.SwoopTailMinBlocks"/> past the chest.
    /// </summary>
    public static SwoopPlan Aim(Vector3 start, Vector3 targetEye, Vector3 facing, Vector3 halfExtents, ChunkManager chunks)
    {
        var strike = RealmMob.ChestOf(targetEye);
        var feetY = targetEye.Y - Camera.EyeHeight;
        var across = new Vector3(strike.X - start.X, 0f, strike.Z - start.Z);
        var forward = across.Length() > 0.5f ? Vector3.Normalize(across) : facing;

        for (var tail = GaleraptorConfig.SwoopTailMaxBlocks; tail >= GaleraptorConfig.SwoopTailMinBlocks - 1e-3f;
             tail -= GaleraptorConfig.SwoopTailStepBlocks)
        {
            var spot = strike + forward * tail;
            if (GroundTop(chunks, spot, feetY) is not { } top) continue;
            if (GroundTop(chunks, spot + forward * GaleraptorConfig.SwoopEdgeMarginBlocks, feetY) == null) continue;
            var end = new Vector3(spot.X, top + halfExtents.Y + 0.02f, spot.Z);
            if (BoxSweep.IsColliding(end, halfExtents, chunks)) continue;
            return new SwoopPlan(start, strike, end, forward, true, feetY);
        }

        return new SwoopPlan(start, strike, strike + forward * GaleraptorConfig.SwoopTailMinBlocks, forward, false, feetY);
    }

    // The top of the ground in a column near the height a target stands at: within a step above its feet down to the
    // landing reach under them; null with none (the island's edge, or cells not loaded)
    private static float? GroundTop(ChunkManager chunks, Vector3 column, float feetY)
    {
        const float above = 1f;
        var from = feetY + above;
        return FlightSteering.GroundBelow(chunks, column, from, above + GaleraptorConfig.SwoopLandingReachBlocks,
            fluidIsFloor: false) is { } depth
            ? MathF.Round(from - depth, 3)
            : null;
    }
}
