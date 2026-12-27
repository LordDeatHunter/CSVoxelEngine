namespace VoxelEngine.WorldGen.Sky.Ground;

/// <summary>
/// What one column of a Dynamic world's island is dressed in (<see cref="SkyCover.Of"/>), worked out once and read for
/// every cell of it: the top cell, the soil under it and the rock under that, the plant over it with its upper half, what
/// floats on its water and how far its vine hangs.
/// </summary>
internal readonly record struct SkyDress(ushort Top, ushort Soil, int SoilDepth, ushort Core, ushort Plant = BlockType.Air,
    ushort PlantTop = BlockType.Air, ushort Afloat = BlockType.Air, int Vine = 0)
{
    /// <summary>The cells over the top a dress can fill: a plant's two halves.</summary>
    internal const int Headroom = 2;

    /// <summary>The block at world y of a column whose land is <paramref name="bottom"/>..<paramref name="top"/>, its water
    /// reaching up to <paramref name="water"/> (<paramref name="top"/> itself when dry).</summary>
    internal ushort BlockAt(int y, int bottom, int top, int water)
    {
        if (y < bottom) return y >= bottom - Vine ? SkyFlora.VineBlock : BlockType.Air;
        if (y <= top) return y == top ? Top : y >= top - SoilDepth ? Soil : Core;
        if (water > top) return y <= water ? SkyIslandGenerator.WaterBlock : y == water + 1 ? Afloat : BlockType.Air;
        return y == top + 1 ? Plant : y == top + 2 ? PlantTop : BlockType.Air;
    }
}
