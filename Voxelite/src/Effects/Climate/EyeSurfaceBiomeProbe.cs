using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.Effects.Climate;

/// <summary>
/// The surface biome under one player's eye, memoized per column: <see cref="Update"/> recomputes only when the eye
/// enters another column. A generated column reads worldgen's undithered biome (<see cref="TerrainGenerator.BiomeAt"/>,
/// so the atmosphere keyed to it does not flicker along a dithered border), a column the world source supplies its
/// own stored one. Runs only on an authoritative world (singleplayer and the server, one per player, main thread): a
/// client has no seed and its streamed columns carry no biome, so it takes the byte from its <c>PlayerStatus</c>.
/// </summary>
public sealed class EyeSurfaceBiomeProbe
{
    private int _x, _z;
    private bool _hasColumn;

    /// <summary>The surface biome under the eye as of the last <see cref="Update"/>; forest before the first.</summary>
    public Biome Current { get; private set; }

    /// <summary>Whether that column lies in a bamboo forest (<see cref="BambooGroves.IsGrove"/>), which has no biome of its
    /// own; never one a world source supplies.</summary>
    public bool InBambooForest { get; private set; }

    /// <summary>The surface biome under <paramref name="eye"/> over <paramref name="source"/>'s columns.</summary>
    public Biome Update(IWorldSource source, Vector3 eye)
    {
        var x = (int)MathF.Floor(eye.X);
        var z = (int)MathF.Floor(eye.Z);
        if (_hasColumn && x == _x && z == _z) return Current;
        _x = x;
        _z = z;
        _hasColumn = true;

        var chunkX = x >> Chunk.SizeShift;
        var chunkZ = z >> Chunk.SizeShift;
        var supplied = source.Supplies(chunkX, chunkZ);
        InBambooForest = !supplied && BambooGroves.IsGrove(x, z);
        Current = supplied
            ? source.GetColumn(chunkX, chunkZ).Biomes[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)]
            : TerrainGenerator.BiomeAt(x, z);
        return Current;
    }
}
