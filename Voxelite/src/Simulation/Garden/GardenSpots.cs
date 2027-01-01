using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>Where a garden room's mobs are set down: on its open floor, over the mounds, clear of whoever stands there.</summary>
internal static class GardenSpots
{
    private const int Tries = 12;

    /// <summary>The middle of the room, on its floor.</summary>
    internal static Vector3 MiddleOf(GardenSite site, GardenSpace room) => FeetAt(site, room, room.Box.CenterU, room.Box.CenterV, 0);

    /// <summary>A spot for a mob's feet at least <paramref name="gap"/> blocks from every point of
    /// <paramref name="taken"/> (feet too), the farthest of a few tries when none is.</summary>
    internal static Vector3 Pick(GardenSite site, GardenSpace room, List<Vector3> taken, float gap)
    {
        var area = room.FreeArea;
        var best = MiddleOf(site, room);
        var bestGap = -1f;
        for (var i = 0; i < Tries; i++)
        {
            int u = area.U0 + Random.Shared.Next(area.Width), v = area.V0 + Random.Shared.Next(area.Depth);
            var rise = GardenRelief.RiseAt(site, room, u, v);
            if (rise < 0) continue;
            var spot = FeetAt(site, room, u, v, rise);
            var nearest = float.PositiveInfinity;
            foreach (var point in taken) nearest = MathF.Min(nearest, Vector3.Distance(spot, point));
            if (nearest >= gap) return spot;
            if (nearest <= bestGap) continue;
            bestGap = nearest;
            best = spot;
        }
        return best;
    }

    private static Vector3 FeetAt(GardenSite site, GardenSpace room, int u, int v, int rise)
    {
        var (x, z) = site.ToWorld(u, v);
        return new Vector3(x + 0.5f, room.FloorY + 1f + rise, z + 0.5f);
    }
}
