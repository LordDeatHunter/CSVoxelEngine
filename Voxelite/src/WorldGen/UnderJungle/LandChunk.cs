using System;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.UnderJungle;

/// <summary>
/// The underground jungle's columns under one chunk column and the ring of one round it, finished: a bank stands as high
/// as the water beside it, a river falls off each terrace into the water under it, and the falls from the roof have
/// their springs. Immutable, cached, shared by every chunk of the column, so a cell's answer never depends on the chunk
/// that asks.
/// </summary>
internal sealed class LandChunk
{
    private const int Side = Chunk.Size + 2;

    /// <summary>The chunk columns the land does not come near all share this one.</summary>
    private static readonly LandChunk Empty = new();

    private static readonly GenerationalCache<(int X, int Z), LandChunk> Cache =
        new(WorldGenerationConfig.ColumnCacheCapacity, WorldGenerationConfig.ColumnCacheGenerations);

    private static readonly Func<(int X, int Z), LandChunk> BuildFor = static key => Build(key.X, key.Z);

    private readonly LandColumn[]? _columns;

    /// <summary>Whether the land opens any column here, the ring included.</summary>
    internal bool AnyOpen { get; }

    /// <summary>The rows the land and the ground it lays can write here.</summary>
    internal int MinY { get; }

    /// <inheritdoc cref="MinY"/>
    internal int MaxY { get; }

    private LandChunk() => (MinY, MaxY) = (int.MaxValue, int.MinValue);

    private LandChunk(LandColumn[] columns)
    {
        _columns = columns;
        (MinY, MaxY) = (int.MaxValue, int.MinValue);
        foreach (var column in columns)
        {
            if (!column.IsOpen) continue;
            AnyOpen = true;
            MinY = Math.Min(MinY, column.Floor - UnderJungleStamp.GroundDepth);
            MaxY = Math.Max(MaxY, Math.Max(column.Roof, column.Spring) + UnderJungleStamp.RoofDepth);
        }
    }

    /// <summary>Whether the land or its glow comes near the chunk column.</summary>
    internal bool IsNear => _columns != null;

    internal static LandChunk Get(int chunkX, int chunkZ) => Cache.GetOrAdd((chunkX, chunkZ), BuildFor);

    internal static void ResetCache() => Cache.Clear();

    /// <summary>The column at chunk-local (<paramref name="x"/>, <paramref name="z"/>), each -1..<see cref="Chunk.Size"/>.</summary>
    internal LandColumn this[int x, int z] => _columns == null ? LandColumn.Far : _columns[(x + 1) * Side + z + 1];

    private static LandChunk Build(int chunkX, int chunkZ)
    {
        int x0 = chunkX * Chunk.Size - 2, z0 = chunkZ * Chunk.Size - 2;
        const int rawSide = Side + 2;
        var land = new LandBuilder(x0, z0, rawSide);
        if (!land.Any) return Empty;

        var raw = new LandColumn[rawSide * rawSide];
        for (var x = 0; x < rawSide; x++)
        for (var z = 0; z < rawSide; z++)
            raw[x * rawSide + z] = land.Column(x0 + x, z0 + z);

        var columns = new LandColumn[Side * Side];
        for (var x = 0; x < Side; x++)
        for (var z = 0; z < Side; z++)
        {
            var at = (x + 1) * rawSide + z + 1;
            var beside = Math.Max(Math.Max(raw[at - 1].WaterTop, raw[at + 1].WaterTop),
                Math.Max(raw[at - rawSide].WaterTop, raw[at + rawSide].WaterTop));
            columns[x * Side + z] = Finish(raw[at], beside, x0 + x + 1, z0 + z + 1);
        }
        return new LandChunk(columns);
    }

    // The column among its neighbors, the highest water of which tops out at beside
    private static LandColumn Finish(LandColumn column, short beside, int x, int z)
    {
        if (!column.IsOpen) return column;
        if (column.HasWater)
        {
            if (beside > column.WaterTop) return column with { FallTop = Math.Min(beside, column.Roof) };
            return JungleFall.Over(x, z) is { } fall ? column with { Spring = (short)fall.Spring } : column;
        }
        if (beside != LandColumn.None) column = column with { Burrowed = false };
        if (beside < column.Floor) return column;
        // The bank: as high as the water beside it, or rock where the roof is too low over that
        var bank = (short)(beside + 1);
        return column.Roof - bank + 1 >= UnderJungleConfig.MinOpening
            ? column with { Floor = bank, Burrowed = false }
            : column with { Floor = 0, Roof = -1 };
    }
}
