using System;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// One thread's island column shapes (<see cref="SkyIslandGenerator.TryGetColumn(in SkyIsland, int, int, out int, out int, out int)"/>)
/// over the last chunk column <see cref="SkyIslandGenerator.Stamp"/> stamped, each asked once and kept. A shape
/// depends only on the island, the column and the seed, never on the height, so the 13 chunks of a column's sky band
/// share one set: the far LOD's scanner fills them one after another, and a landmass's shapes (its plates, coast and
/// keel noises) were most of a sky chunk's fill, asked again in every chunk the land did not even reach (PERF.md G16).
/// Exact: a new seed (<see cref="SkyIslands.Generation"/>), another chunk column or another island list starts over.
/// </summary>
internal sealed class SkyColumnShapes
{
    // The chunk's columns and one more all round it, which a column at its edge asks for its slope
    private const int Side = Chunk.Size + 2;
    private const int Columns = Side * Side;

    [ThreadStatic] private static SkyColumnShapes? t_last;

    private readonly SkyIsland[] _islands = new SkyIsland[SkyIslands.MaxIslandsPerBox];
    // Per island and column: 0 not asked yet, 1 held, 2 open sky; the cells only while held
    private readonly byte[] _state = new byte[SkyIslands.MaxIslandsPerBox * Columns];
    private readonly int[] _bottom = new int[SkyIslands.MaxIslandsPerBox * Columns];
    private readonly int[] _top = new int[SkyIslands.MaxIslandsPerBox * Columns];
    private readonly int[] _water = new int[SkyIslands.MaxIslandsPerBox * Columns];
    private int _generation = -1;
    private int _x0, _z0, _count;

    /// <summary>The calling thread's shapes for the chunk column at (<paramref name="x0"/>, <paramref name="z0"/>)
    /// whose box collected <paramref name="islands"/>, kept from its last call when that was the same column.</summary>
    internal static SkyColumnShapes For(int x0, int z0, ReadOnlySpan<SkyIsland> islands)
    {
        var shapes = t_last ??= new SkyColumnShapes();
        var generation = SkyIslands.Generation;
        if (shapes._generation == generation && shapes._x0 == x0 && shapes._z0 == z0
            && islands.SequenceEqual(shapes._islands.AsSpan(0, shapes._count)))
            return shapes;

        shapes._generation = generation;
        (shapes._x0, shapes._z0, shapes._count) = (x0, z0, islands.Length);
        islands.CopyTo(shapes._islands);
        Array.Clear(shapes._state, 0, islands.Length * Columns);
        return shapes;
    }

    /// <summary>The cells of island <paramref name="k"/> of the list in local column (<paramref name="x"/>,
    /// <paramref name="z"/>), each -1 to the chunk's size, as <see cref="SkyIslandGenerator.TryGetColumn(in SkyIsland, int, int, out int, out int, out int)"/>
    /// answers them.</summary>
    internal bool TryGet(int k, int x, int z, out int bottom, out int top, out int water)
    {
        var i = k * Columns + (x + 1) * Side + z + 1;
        switch (_state[i])
        {
            case 1:
                (bottom, top, water) = (_bottom[i], _top[i], _water[i]);
                return true;
            case 2:
                (bottom, top, water) = (0, -1, -1);
                return false;
        }

        var held = SkyIslandGenerator.TryGetColumn(_islands[k], _x0 + x, _z0 + z, out bottom, out top, out water);
        _state[i] = held ? (byte)1 : (byte)2;
        (_bottom[i], _top[i], _water[i]) = (bottom, top, water);
        return held;
    }
}
