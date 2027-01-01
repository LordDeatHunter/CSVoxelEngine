using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Entities;

/// <summary>
/// The GL-free, state-free steering rules of a flying mob (<see cref="RiggedMob.Fly"/>): where it
/// hovers over a chased target, the floor under it, the height it keeps above that floor, the velocity
/// it steers toward a goal and the wall probe that slides it along a solid (or lifts it over one). The
/// body itself still moves through <see cref="BoxSweep"/>, so it can never enter a solid cell whatever
/// the steering asks. Main thread (it reads the live chunk map).
/// </summary>
public static class FlightSteering
{
    /// <summary>The point a flyer chasing a target hovers at: <paramref name="hoverHeight"/> above the
    /// target's <paramref name="targetEye"/>.</summary>
    public static Vector3 ChaseGoal(Vector3 targetEye, float hoverHeight) =>
        targetEye + new Vector3(0f, hoverHeight, 0f);

    /// <summary>
    /// How far the floor lies under <paramref name="bottomY"/> (the body's base) in the column of
    /// <paramref name="center"/>: the gap down to the top of the first solid cell, or of the first fluid cell too
    /// while <paramref name="fluidIsFloor"/> (a flyer hovers over water, never in it; a swimmer's floor is the
    /// seabed), 0 when the base already touches it; null when there is none within
    /// <paramref name="maxDepth"/> (open sky, or unloaded cells, which read as air).
    /// </summary>
    public static float? GroundBelow(ChunkManager chunks, Vector3 center, float bottomY, float maxDepth,
        bool fluidIsFloor = true)
    {
        var x = (int)MathF.Floor(center.X);
        var z = (int)MathF.Floor(center.Z);
        var top = (int)MathF.Floor(bottomY);
        var bottom = (int)MathF.Floor(bottomY - maxDepth);
        for (var y = top; y >= bottom; y--)
        {
            var id = chunks.GetBlockGlobal(x, y, z);
            if (BlockType.IsSolid(id) || (fluidIsFloor && BlockType.IsFluid(id)))
                return MathF.Max(0f, bottomY - (y + 1));
        }
        return null;
    }

    /// <summary>
    /// The body-center height a flyer steers to for a goal at <paramref name="goalY"/> over a floor whose
    /// top is <paramref name="groundTop"/> (null: no floor rule). Idle (<paramref name="overGround"/>) it
    /// stays inside its hover band above the floor; chasing it only keeps its minimum clearance, so it
    /// follows a target up a cliff or over a pit.
    /// </summary>
    public static float GoalHeight(float goalY, float? groundTop, float halfHeight, FlightTuning flight, bool overGround)
    {
        if (groundTop is not { } ground) return goalY;
        var lowest = ground + halfHeight + (overGround ? flight.HoverMinBlocks : flight.MinClearanceBlocks);
        if (goalY < lowest) return lowest;
        return overGround ? MathF.Min(goalY, ground + halfHeight + flight.HoverMaxBlocks) : goalY;
    }

    /// <summary>
    /// The highest body-center height a swimmer <paramref name="halfHeight"/> half tall keeps in the water column it
    /// is in: <see cref="MobConfig.MobSwimSurfaceMarginBlocks"/> below the surface for its half height, so it cruises
    /// just under the waves and never breaks out. The column is its center's cell's, or its belly's when its back is
    /// already out (<see cref="SwimDepth.InWater"/>); positive infinity, no ceiling, when neither is in loaded fluid.
    /// </summary>
    public static float SwimCeiling(Vector3 center, float halfHeight, ChunkManager chunks)
    {
        var (x, y, z) = center.BlockCell();
        var top = chunks.GetFluidColumnTopGlobal(x, y, z);
        if (float.IsNegativeInfinity(top))
            top = chunks.GetFluidColumnTopGlobal(x, MathUtils.FloorToInt(center.Y - halfHeight * 0.5f), z);
        return float.IsNegativeInfinity(top) ? float.PositiveInfinity : top - halfHeight - MobConfig.MobSwimSurfaceMarginBlocks;
    }

    /// <summary>A swimmer's vertical speed <paramref name="desiredY"/> held so its center at
    /// <paramref name="centerY"/> rises no higher than <paramref name="ceiling"/> (<see cref="SwimCeiling"/>): the wall
    /// probe's climb over a step never lifts it out of the water, it eases up to the ceiling instead.</summary>
    public static float HoldUnderCeiling(float desiredY, float centerY, float ceiling) =>
        MathF.Min(desiredY, MathF.Max(0f, ceiling - centerY) * MobConfig.MobFlightAltitudeGain);

    /// <summary>
    /// A swimmer's horizontal move with every component that would carry the body's center into a cell that
    /// holds no fluid (the shore, a ledge above the waterline), or into water shallower than
    /// <paramref name="minDepth"/> (<see cref="SwimDepth"/>) and shallower than where it is now, dropped,
    /// <see cref="MobConfig.MobFlightProbeBlocks"/> ahead along that axis, so it presses along the shore and the edge of
    /// the shallows instead of stranding itself, while one already in the shallows can still swim out. The vertical
    /// component is left to <see cref="SwimCeiling"/>.
    /// </summary>
    public static Vector3 AvoidDry(Vector3 position, Vector3 desired, float minDepth, ChunkManager chunks)
    {
        if (minDepth > 0f)
        {
            var (x, y, z) = position.BlockCell();
            minDepth = MathF.Min(minDepth, SwimDepth.WaterDepth(chunks, x, y, z) - 1e-3f);
        }
        if (Dry(position, 0, desired.X, minDepth, chunks)) desired.X = 0f;
        if (Dry(position, 2, desired.Z, minDepth, chunks)) desired.Z = 0f;
        return desired;
    }

    private static bool Dry(Vector3 position, int axis, float component, float minDepth, ChunkManager chunks)
    {
        if (MathF.Abs(component) <= 1e-4f) return false;
        var (x, y, z) = BoxSweep.OffsetAxis(position, axis, MathF.Sign(component) * MobConfig.MobFlightProbeBlocks)
            .BlockCell();
        if (!BlockType.HoldsFluid(chunks.GetBlockGlobal(x, y, z))) return true;
        return minDepth > 0f && SwimDepth.WaterDepth(chunks, x, y, z) < minDepth;
    }

    /// <summary>
    /// A flyer's <paramref name="velocity"/> with every component dropped that would carry it from outside into a Lost
    /// Garden's dungeon (<see cref="GardenPlacement.IsIndoors"/>) within <see cref="MobConfig.MobFlightProbeBlocks"/>, so
    /// the open mouth stops it like a wall. One already inside flies as it likes, out again included.
    /// </summary>
    public static Vector3 KeepOutdoors(Vector3 position, Vector3 velocity)
    {
        if (velocity.LengthSquared() < 1e-6f || GardenPlacement.IsIndoors(position)) return velocity;
        if (LeadsIndoors(position, 0, velocity.X)) velocity.X = 0f;
        if (LeadsIndoors(position, 1, velocity.Y)) velocity.Y = 0f;
        if (LeadsIndoors(position, 2, velocity.Z)) velocity.Z = 0f;
        if (velocity.LengthSquared() < 1e-6f) return Vector3.Zero;
        // Past a corner neither axis alone meets
        return GardenPlacement.IsIndoors(position + Vector3.Normalize(velocity) * MobConfig.MobFlightProbeBlocks)
            ? Vector3.Zero
            : velocity;
    }

    private static bool LeadsIndoors(Vector3 position, int axis, float component) =>
        MathF.Abs(component) > 1e-4f
        && GardenPlacement.IsIndoors(BoxSweep.OffsetAxis(position, axis, MathF.Sign(component) * MobConfig.MobFlightProbeBlocks));

    /// <summary>The gentle hover bob added to the goal height at <paramref name="time"/> seconds, offset by
    /// a mob's own <paramref name="phase"/> (radians) so a flock does not bob in step.</summary>
    public static float BobOffset(float time, float phase, FlightTuning flight) =>
        flight.BobBlocks * MathF.Sin(MathF.Tau * flight.BobHz * time + phase);

    /// <summary>
    /// The velocity a flyer at <paramref name="position"/> steers toward to reach <paramref name="goal"/>:
    /// horizontally the cruise speed toward it, easing off within <see cref="MobConfig.MobFlightArriveBlocks"/>
    /// so it settles instead of circling; vertically <see cref="MobConfig.MobFlightAltitudeGain"/> per block
    /// of height error, capped by the vertical speed. Both scaled by <paramref name="speedFactor"/> (a
    /// slowing status effect, or a stroll).
    /// </summary>
    public static Vector3 DesiredVelocity(Vector3 position, Vector3 goal, FlightTuning flight, float speedFactor)
    {
        var to = new Vector3(goal.X - position.X, 0f, goal.Z - position.Z);
        var distance = to.Length();
        var horizontal = distance > 1e-4f
            ? to / distance * (flight.CruiseSpeed * MathUtils.Clamp01(distance / MobConfig.MobFlightArriveBlocks))
            : Vector3.Zero;
        var climb = Math.Clamp((goal.Y - position.Y) * MobConfig.MobFlightAltitudeGain,
            -flight.VerticalSpeed, flight.VerticalSpeed);
        return new Vector3(horizontal.X, climb, horizontal.Z) * speedFactor;
    }

    /// <summary>
    /// The wall probe: each horizontal component of <paramref name="desired"/> that would carry the body
    /// (<paramref name="halfExtents"/> about <paramref name="position"/>) into a solid cell within
    /// <see cref="MobConfig.MobFlightProbeBlocks"/> is dropped, so the flyer slides along the wall on the
    /// other axis, and it climbs at <paramref name="climbSpeed"/> instead to get over it. A vertical
    /// component into a floor or a ceiling is dropped last, so a flyer under a roof slides along it.
    /// </summary>
    public static Vector3 AvoidSolids(Vector3 position, Vector3 halfExtents, Vector3 desired, float climbSpeed,
        ChunkManager chunks)
    {
        var blockedSide = false;
        if (Blocked(position, halfExtents, 0, desired.X, chunks))
        {
            desired.X = 0f;
            blockedSide = true;
        }
        if (Blocked(position, halfExtents, 2, desired.Z, chunks))
        {
            desired.Z = 0f;
            blockedSide = true;
        }
        if (blockedSide) desired.Y = MathF.Max(desired.Y, climbSpeed);
        if (Blocked(position, halfExtents, 1, desired.Y, chunks)) desired.Y = 0f;
        return desired;
    }

    // Whether moving along one axis in the sign of a component would meet a solid within the probe
    private static bool Blocked(Vector3 position, Vector3 halfExtents, int axis, float component, ChunkManager chunks) =>
        MathF.Abs(component) > 1e-4f
        && BoxSweep.IsColliding(BoxSweep.OffsetAxis(position, axis, MathF.Sign(component) * MobConfig.MobFlightProbeBlocks),
            halfExtents, chunks);
}
