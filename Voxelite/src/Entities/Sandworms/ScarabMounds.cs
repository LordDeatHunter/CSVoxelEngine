using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// Where the giant scarabs a worm calls dig themselves out: a ring of mounds round a point, laid out from the point and a
/// yaw alone (GL-free), so a client's mirror marks the very spots the server's scarabs come out of.
/// </summary>
public static class ScarabMounds
{
    /// <summary>The ground point of mound <paramref name="index"/> of <see cref="SandwormConfig.CallScarabs"/> round
    /// <paramref name="center"/>, the first one toward <paramref name="yaw"/>.</summary>
    public static Vector3 At(Vector3 center, float yaw, int index)
    {
        var angle = yaw + MathF.Tau * index / SandwormConfig.CallScarabs;
        // Alternately nearer and farther, so they do not come out in one circle
        var radius = (index & 1) == 0 ? SandwormConfig.CallMinRadius : SandwormConfig.CallMaxRadius;
        return center + new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle)) * radius;
    }

    /// <summary>The ground point the standing worm, rooted at <paramref name="root"/> and facing <paramref name="yaw"/>,
    /// retches scarab <paramref name="index"/> at (<see cref="SandwormPhase.Brood"/>): a fan before it.</summary>
    public static Vector3 BroodSpot(Vector3 root, float yaw, int index)
    {
        var angle = yaw + MathUtils.ToRadians((index - (SandwormStandConfig.BroodScarabs - 1) * 0.5f) * SandwormStandConfig.BroodFanDegrees);
        return root + new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle)) * SandwormStandConfig.BroodReach;
    }

    /// <summary>Appends every mound to <paramref name="into"/>.</summary>
    public static void Collect(Vector3 center, float yaw, List<Vector3> into)
    {
        for (var i = 0; i < SandwormConfig.CallScarabs; i++) into.Add(At(center, yaw, i));
    }
}
