using System;
using System.Numerics;
using VoxelEngine.WorldGen.Structures.Dungeons;

namespace VoxelEngine.Simulation.Dungeons;

/// <summary>
/// Marks a dungeon on a player's map once they come near it (<see cref="DungeonMarks"/>): any site of a kind that names a
/// map icon (<c>DungeonSpec.MapIcon</c>, the places to be conquered) whose bounds lie within
/// <see cref="WorldFeatureConfig.DungeonDiscoverRadiusBlocks"/> of the player horizontally, marked at the column of its way in
/// (<see cref="DungeonSite.WayIn"/>). Run by <c>MobDirector</c> on authoritative worlds every
/// <see cref="WorldFeatureConfig.DungeonDiscoverSeconds"/>. GL-free.
/// </summary>
public static class DungeonDiscovery
{
    /// <summary>Marks every mapped dungeon near <paramref name="eye"/>; true when a mark was added.</summary>
    public static bool Discover(DungeonMarks marks, Vector3 eye)
    {
        const int r = WorldFeatureConfig.DungeonDiscoverRadiusBlocks;
        var added = false;
        foreach (var site in DungeonPlacement.SitesNear((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z), r))
        {
            if (site.Spec.MapIcon == null) continue;
            if (eye.X < site.MinX - r || eye.X > site.MaxX + r + 1 || eye.Z < site.MinZ - r || eye.Z > site.MaxZ + r + 1) continue;
            var (x, z) = site.WayIn;
            added |= marks.Add(new DungeonMark(site.Spec.Name, x, z));
        }
        return added;
    }
}
