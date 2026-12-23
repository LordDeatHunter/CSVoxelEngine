using System;
using System.Numerics;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Structures.Dungeons;

namespace VoxelEngine.Simulation.Dungeons;

/// <summary>
/// Marks a dungeon on a player's map once they come near it (<see cref="DungeonMarks"/>): any site of a kind that names a
/// map icon (<c>DungeonSpec.MapIcon</c>, the places to be conquered) whose bounds lie within
/// <see cref="WorldFeatureConfig.DungeonDiscoverRadiusBlocks"/> of the player horizontally, marked at the column of its way in
/// (<see cref="DungeonSite.WayIn"/>). Run by <c>MobDirector</c> on authoritative worlds every
/// <see cref="WorldFeatureConfig.DungeonDiscoverSeconds"/>. A desert pyramid is marked the same way (it is no dungeon
/// kind of its own, so its mark carries <see cref="PyramidMark"/> and the map its own icon and label), at the mouth of its
/// entrance tunnel. GL-free.
/// </summary>
public static class DungeonDiscovery
{
    /// <summary>The mark name of a desert pyramid, its map icon (<c>textures/ui/map/pyramid.png</c>) and its label.</summary>
    public const string PyramidMark = "desert_pyramid";
    public const string PyramidIcon = "pyramid";
    public const string PyramidLabel = "Desert pyramid";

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
        foreach (var pyramid in PyramidPlacement.SitesNear((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z), r))
        {
            if (eye.X < pyramid.MinX - r || eye.X > pyramid.MaxX + r + 1 || eye.Z < pyramid.MinZ - r
                || eye.Z > pyramid.MaxZ + r + 1)
                continue;
            var (x, z) = pyramid.EntranceMouth;
            added |= marks.Add(new DungeonMark(PyramidMark, x, z));
        }
        return added;
    }
}
