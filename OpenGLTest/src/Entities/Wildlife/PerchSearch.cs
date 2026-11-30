using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>Where a bird that likes a perch of its own settles: the nearest tree top (the crow, the owl, the parrot)
/// or the nearest open water (the duck) among sampled columns round it.</summary>
public static class PerchSearch
{
    /// <summary>
    /// A tree top within <see cref="WildlifeConfig.FlyerPerchSearchRadiusBlocks"/> of <paramref name="position"/>: the
    /// point over a leaf or branch it could settle on, found by dropping a probe down
    /// <see cref="WildlifeConfig.FlyerPerchSamples"/> sampled columns, the nearest of them; null when none has one.
    /// </summary>
    public static Vector3? Tree(ChunkManager chunks, Vector3 position) =>
        Find(chunks, position, BlockType.IsSolid, IsTreeTop);

    /// <summary>Open water within the same radius of <paramref name="position"/>: the point over the surface of the
    /// nearest sampled column whose top is water (never a burning fluid); null when none is.</summary>
    public static Vector3? Water(ChunkManager chunks, Vector3 position) =>
        Find(chunks, position, static id => BlockType.IsSolid(id) || BlockType.IsFluid(id), IsCalmWater);

    /// <summary>Whether <paramref name="id"/> is water a bird can float on: a fluid that does not burn.</summary>
    public static bool IsCalmWater(ushort id) => BlockType.IsFluid(id) && !BurningFluid.Is(id);

    private static bool IsTreeTop(ushort id) => BlockType.IsTreeWood(id) || BlockType.ById[id] is { Cutout: true };

    // The nearest sampled column whose top (the first cell from above that `stops` the probe) `suits`
    private static Vector3? Find(ChunkManager chunks, Vector3 position, Func<ushort, bool> stops, Func<ushort, bool> suits)
    {
        Vector3? best = null;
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
                if (suits(id) && radius < bestDistance)
                {
                    bestDistance = radius;
                    best = new Vector3(x + 0.5f, y + 1.5f, z + 0.5f);
                }
                break;
            }
        }
        return best;
    }
}
