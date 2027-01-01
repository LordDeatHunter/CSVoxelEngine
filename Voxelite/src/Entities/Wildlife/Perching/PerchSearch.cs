using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Entities.Wildlife.Perching;

/// <summary>Where a bird that likes a perch of its own settles: the nearest tree top (the crow, the owl, the parrot),
/// a ledge high over the ground (the pterodactyl) or the nearest open water (the duck) among sampled columns round it.</summary>
public static class PerchSearch
{
    /// <summary>
    /// A tree top within <see cref="WildlifeConfig.FlyerPerchSearchRadiusBlocks"/> of <paramref name="position"/>: the
    /// foothold on a leaf or branch with room for a body of <paramref name="halfExtents"/> that <paramref name="suits"/>
    /// accepts, found by dropping a probe down <see cref="WildlifeConfig.FlyerPerchSamples"/> sampled columns, the nearest of
    /// them; null when none has one.
    /// </summary>
    internal static BlockFoothold? Tree(ChunkManager chunks, Vector3 position, Vector3 halfExtents, Func<Vector3, bool> suits) =>
        Find(chunks, position, BlockType.IsSolid, IsTreeTop, (x, y, z) =>
            BlockFoothold.On(chunks, (x, y, z), new Vector3(x + 0.5f, y, z + 0.5f), halfExtents) is { } spot && suits(spot.Point)
                ? spot
                : null);

    /// <summary>Open water within the same radius of <paramref name="position"/>: the point over the surface of the
    /// nearest sampled column whose top is water (never a burning fluid); null when none is.</summary>
    public static Vector3? Water(ChunkManager chunks, Vector3 position) =>
        Find(chunks, position, static id => BlockType.IsSolid(id) || BlockType.IsFluid(id), IsCalmWater,
            static (x, y, z) => new Vector3(x + 0.5f, y + 1.5f, z + 0.5f) as Vector3?);

    /// <summary>
    /// The nearest place high up among <paramref name="samples"/> columns within <paramref name="radius"/> of
    /// <paramref name="position"/> that <paramref name="reaches"/> accepts: a solid top (a ledge, a pillar, a trunk) with
    /// <paramref name="room"/> blocks of air over it and, on at least one side, the ground <paramref name="drop"/> blocks or
    /// more below. The point over that top; null when there is none.
    /// </summary>
    public static Vector3? Ledge(ChunkManager chunks, Vector3 position, float radius, int samples, float drop, float room,
        Func<Vector3, bool> reaches)
    {
        Vector3? best = null;
        var bestDistance = float.PositiveInfinity;
        var (cx, cy, cz) = position.BlockCell();
        for (var i = 0; i < samples; i++)
        {
            var angle = Random.Shared.NextSingle() * MathF.Tau;
            var away = MathF.Sqrt(Random.Shared.NextSingle()) * radius;
            if (away >= bestDistance) continue;
            var x = cx + (int)MathF.Round(MathF.Cos(angle) * away);
            var z = cz + (int)MathF.Round(MathF.Sin(angle) * away);
            // From where it flies down to the first top; a column solid right there is the wall of the hall
            if (BlockType.IsSolid(chunks.GetBlockGlobal(x, cy, z))) continue;
            var top = new Vector3(x + 0.5f, cy, z + 0.5f);
            if (FlightSteering.GroundBelow(chunks, top, cy, radius) is not { } depth) continue;
            var y = cy - (int)depth;
            if (!BlockType.IsSolid(chunks.GetBlockGlobal(x, y - 1, z)) || !StandsOver(chunks, x, y, z, drop)) continue;
            var spot = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
            if (BlockRaycaster.SegmentHitsBlock(spot, spot + new Vector3(0f, room, 0f), chunks) || !reaches(spot)) continue;
            bestDistance = away;
            best = spot;
        }
        return best;
    }

    // Whether the ground falls away by drop on one side of the top at y, two blocks out
    private static bool StandsOver(ChunkManager chunks, int x, int y, int z, float drop)
    {
        foreach (var (dx, dz) in ((int, int)[])[(2, 0), (-2, 0), (0, 2), (0, -2)])
            if (!BlockType.IsSolid(chunks.GetBlockGlobal(x + dx, y, z + dz))
                && FlightSteering.GroundBelow(chunks, new Vector3(x + dx + 0.5f, y, z + dz + 0.5f), y, drop) == null)
                return true;
        return false;
    }

    /// <summary>Whether <paramref name="id"/> is water a bird can float on: water, never lava or oil.</summary>
    public static bool IsCalmWater(ushort id) => BlockType.IsWater(id);

    private static bool IsTreeTop(ushort id) => BlockType.IsTreeWood(id) || BlockType.ById[id] is { Cutout: true };

    // The place `at` makes of the nearest sampled column whose top (the first cell from above that `stops` the probe) `suits`
    private static T? Find<T>(ChunkManager chunks, Vector3 position, Func<ushort, bool> stops, Func<ushort, bool> suits,
        Func<int, int, int, T?> at)
    {
        T? best = default;
        var bestDistance = float.PositiveInfinity;
        var (cx, cy, cz) = position.BlockCell();
        for (var i = 0; i < WildlifeConfig.FlyerPerchSamples; i++)
        {
            var angle = Random.Shared.NextSingle() * MathF.Tau;
            var radius = MathF.Sqrt(Random.Shared.NextSingle()) * WildlifeConfig.FlyerPerchSearchRadiusBlocks;
            var x = cx + (int)MathF.Round(MathF.Cos(angle) * radius);
            var z = cz + (int)MathF.Round(MathF.Sin(angle) * radius);
            for (var y = cy + 6; y >= cy - 20; y--)
            {
                var id = chunks.GetBlockGlobal(x, y, z);
                if (!stops(id)) continue;
                if (suits(id) && radius < bestDistance && at(x, y, z) is { } place)
                {
                    bestDistance = radius;
                    best = place;
                }
                break;
            }
        }
        return best;
    }
}
