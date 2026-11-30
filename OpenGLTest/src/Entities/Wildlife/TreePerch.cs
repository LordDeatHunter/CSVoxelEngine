using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>Where a bird that likes a high perch settles (the crow, the owl, the parrot): the nearest tree top
/// among sampled columns round it.</summary>
public static class TreePerch
{
    /// <summary>
    /// A tree top within <see cref="WildlifeConfig.FlyerPerchSearchRadiusBlocks"/> of <paramref name="position"/>: the
    /// point over a leaf or branch it could settle on, found by dropping a probe down
    /// <see cref="WildlifeConfig.FlyerPerchSamples"/> sampled columns, the nearest of them; null when none has one.
    /// </summary>
    public static Vector3? Find(ChunkManager chunks, Vector3 position)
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
                if (!BlockType.IsSolid(id)) continue;
                if (IsPerchBlock(id) && radius < bestDistance)
                {
                    bestDistance = radius;
                    best = new Vector3(x + 0.5f, y + 1.5f, z + 0.5f);
                }
                break;
            }
        }
        return best;
    }

    private static bool IsPerchBlock(ushort id) => BlockType.IsTreeWood(id) || BlockType.ById[id] is { Cutout: true };
}
