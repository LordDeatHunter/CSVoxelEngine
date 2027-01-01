using System.Numerics;

namespace VoxelEngine.Tests.Support;

/// <summary>Small headless islands for the sky's animals: sheets of sky grass two cells thick in otherwise open, loaded
/// air. The feet of whoever stands on one are at <see cref="FeetY"/>.</summary>
internal sealed class SkyIsle
{
    /// <summary>The height of the feet on an island's top.</summary>
    public const int FeetY = 18;

    private const int Reach = 4;

    /// <summary>The loaded world the islands lie in.</summary>
    public ChunkManager Chunks { get; } = new(null!);

    public SkyIsle()
    {
        for (var cx = -Reach; cx <= Reach; cx++)
        for (var cy = -1; cy <= 3; cy++)
        for (var cz = -Reach; cz <= Reach; cz++)
        {
            var key = new Vector3(cx, cy, cz);
            Chunks.Chunks[key] = new Chunk(null!, key, generateBlockData: false)
                { IsBlockDataReady = true, WriteHook = Chunks.CellWrites };
        }
    }

    /// <summary>The ground of an island.</summary>
    public static ushort Turf => ContentRegistry.RequireBlock("sky_grass").Id;

    /// <summary>Lays an island over the columns from (<paramref name="x0"/>, <paramref name="z0"/>) to
    /// (<paramref name="x1"/>, <paramref name="z1"/>), both included.</summary>
    public SkyIsle Lay(int x0, int z0, int x1, int z1, ushort? ground = null)
    {
        for (var x = x0; x <= x1; x++)
        for (var z = z0; z <= z1; z++)
        for (var y = FeetY - 2; y < FeetY; y++)
            Set(x, y, z, ground ?? Turf);
        return this;
    }

    /// <summary>Writes one cell.</summary>
    public void Set(int x, int y, int z, ushort id) =>
        Chunks.ChunkAt(x, y, z)!.SetBlockRaw(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask, id, 0);

    /// <summary>What a cell holds.</summary>
    public ushort At(int x, int y, int z) => Chunks.TryGetCell(x, y, z, out var id, out _) ? id : (ushort)0;

    /// <summary>The body center of an animal <paramref name="height"/> tall standing over (<paramref name="x"/>,
    /// <paramref name="z"/>).</summary>
    public static Vector3 Standing(float x, float z, float height) => new(x, FeetY + height * 0.5f + 0.01f, z);
}
