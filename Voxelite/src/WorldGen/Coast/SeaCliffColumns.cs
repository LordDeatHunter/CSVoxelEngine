using System;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// The sea cliff coast's per-column inputs of one chunk column for <see cref="SeaCliffCarver"/>, every array indexed
/// (x &lt;&lt; Chunk.SizeShift) | z like <see cref="ColumnData"/>'s: the region strength, the blocks to the face
/// (positive on land, <see cref="float.NaN"/> off the face band) and whether the cliff is the cold coast's gray stone
/// rather than the pale rock. Only <see cref="TerrainGenerator.Compute"/> builds one, and only for a chunk column where
/// some column has cliff strength or a site reaches; a supplied column has none.
/// </summary>
public sealed class SeaCliffColumns
{
    /// <summary>The region strength of each column (<see cref="SeaCliffs.Region"/>), 0 off the cliff coast.</summary>
    internal readonly float[] Strength;

    /// <summary>The blocks from each column to the face, positive on land (<see cref="SeaCliffs.FaceDistance"/>).</summary>
    internal readonly float[] FaceDistance;

    /// <summary>Whether each column's cliff is the cold coast's stone.</summary>
    internal readonly bool[] Cold;

    /// <summary>No sea cliff hollow of this chunk column reaches below this y.</summary>
    internal const int LowestHollow = WorldGenerationConfig.SeaLevel - SeaCliffConfig.MaxCarveDepth;

    private SeaCliffColumns(float[] strength, float[] faceDistance, bool[] cold)
    {
        Strength = strength;
        FaceDistance = faceDistance;
        Cold = cold;
    }

    /// <summary>
    /// The inputs of chunk column (<paramref name="chunkX"/>, <paramref name="chunkZ"/>) from each column's
    /// <paramref name="strength"/> and final <paramref name="oceanWeight"/> (both null when no column has strength), or
    /// null when no column has strength and no site reaches the chunk column.
    /// </summary>
    internal static SeaCliffColumns? Build(int chunkX, int chunkZ, float[]? strength, float[]? oceanWeight)
    {
        const int count = Chunk.Size * Chunk.Size;
        var x0 = chunkX * Chunk.Size;
        var z0 = chunkZ * Chunk.Size;
        if (strength is null)
        {
            Span<SeaCliffSite> sites = stackalloc SeaCliffSite[16];
            if (SeaCliffSites.InBox(x0, z0, x0 + Chunk.SizeMask, z0 + Chunk.SizeMask, sites) == 0) return null;
            strength = new float[count];
            oceanWeight = new float[count];
        }

        var distance = new float[count];
        var cold = new bool[count];
        for (var i = 0; i < count; i++)
        {
            distance[i] = float.NaN;
            if (strength[i] <= 0f) continue;
            float x = x0 + (i >> Chunk.SizeShift), z = z0 + (i & Chunk.SizeMask);
            var w = oceanWeight![i];
            if (w >= SeaCliffConfig.FaceBandLow && w <= SeaCliffConfig.FaceBandHigh)
            {
                var d = SeaCliffs.FaceDistance(x, z, w);
                if (MathF.Abs(d) <= SeaCliffConfig.FaceReach) distance[i] = d;
            }
            cold[i] = TerrainGenerator.ColdWeight(x, z) >= WorldGenerationConfig.ColdBiomeMinCold;
        }
        return new SeaCliffColumns(strength, distance, cold);
    }
}
