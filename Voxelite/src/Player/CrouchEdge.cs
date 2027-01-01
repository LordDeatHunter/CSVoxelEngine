using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Player;

/// <summary>
/// The crouch edge slowdown: a crouched body on the ground is slowed, per axis, as its footing toward that axis's
/// move runs out (<see cref="SupportMargin"/>), along <see cref="MathUtils.CrouchEdgeSpeed"/>, so it creeps up to an
/// edge and only tips off if it keeps pushing. The damping is per axis, so walking along an edge is never slowed and
/// an outer corner slows both axes. A pure function of the body and the cells, so the server's judge
/// (<see cref="Networking.ServerSide.MovementRules"/>, which only ever sees the slower moves it yields) and every
/// client move under the very same rule. GL-free, main thread.
/// </summary>
internal static class CrouchEdge
{
    // The coarse probe walks out at the sweep's step; the bisection then pins the tipping point to a hair
    private const float ProbeStep = BoxSweep.StepSize;
    private const int Refinements = 6;

    /// <summary>
    /// The factor <see cref="PlayerPhysics"/> scales a crouched grounded body's move of <paramref name="delta"/>
    /// blocks along <paramref name="axis"/> (0 = X, 2 = Z) by: 1 with no move or plenty of footing that way, down to
    /// <see cref="PlayerConfig.CrouchEdgeMinSpeedFactor"/> at the tipping point.
    /// </summary>
    internal static float SpeedFactor(Vector3 eyePosition, int axis, float delta, ChunkManager chunkManager)
    {
        if (MathF.Abs(delta) < float.Epsilon) return 1f;
        var margin = SupportMargin(eyePosition, axis, MathF.Sign(delta), PlayerConfig.CrouchEdgeSlowStartMargin,
            chunkManager);
        return MathUtils.CrouchEdgeSpeed(margin, PlayerConfig.CrouchEdgeSlowStartMargin,
            PlayerConfig.CrouchEdgeFullSlowMargin, PlayerConfig.CrouchEdgeMinSpeedFactor);
    }

    /// <summary>
    /// How far the body at <paramref name="eyePosition"/> can move along <paramref name="axis"/> in the
    /// <paramref name="sign"/> direction before no part of its footprint stands on anything
    /// (<see cref="BodyCollision.IsSupported"/>), capped at <paramref name="maxDistance"/>. A body without support
    /// to begin with (not on the ground) reports the cap: there is no edge to slow for.
    /// </summary>
    internal static float SupportMargin(Vector3 eyePosition, int axis, float sign, float maxDistance,
        ChunkManager chunkManager)
    {
        if (!BodyCollision.IsSupported(eyePosition, chunkManager)) return maxDistance;

        var supported = 0f;
        float lost;
        while (true)
        {
            var t = MathF.Min(supported + ProbeStep, maxDistance);
            if (!BodyCollision.IsSupported(BoxSweep.OffsetAxis(eyePosition, axis, sign * t), chunkManager))
            {
                lost = t;
                break;
            }
            if (t >= maxDistance) return maxDistance;
            supported = t;
        }

        for (var i = 0; i < Refinements; i++)
        {
            var mid = (supported + lost) * 0.5f;
            if (BodyCollision.IsSupported(BoxSweep.OffsetAxis(eyePosition, axis, sign * mid), chunkManager))
                supported = mid;
            else
                lost = mid;
        }

        return supported;
    }
}
