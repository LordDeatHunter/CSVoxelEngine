using System.Numerics;
using VoxelEngine.Simulation;

namespace VoxelEngine.Tests.Entities.Hazards;

/// <summary>A stone floor four blocks thick (a body stands with its feet at <see cref="FeetY"/>), three chunks on a side,
/// that the tests cut pools into and stand hedges and fires on.</summary>
internal sealed class HazardWorld
{
    /// <summary>The height of the cells a body on the floor stands in.</summary>
    public const int FeetY = 4;

    /// <summary>The lowest and the highest column of the floor, on both axes.</summary>
    public const int Min = -Chunk.Size, Max = 2 * Chunk.Size - 1;

    private readonly CampfireManager _campfires = new();

    public ChunkManager Chunks { get; } = MobTestWorld.WideFloor(Id("stone"));

    public HazardWorld()
    {
        Chunks.Campfires = _campfires;
        Fill("stone", Min, Max, Min, Max, 1, FeetY - 1);
    }

    private static ushort Id(string block) => ContentRegistry.RequireBlock(block).Id;

    public void Fill(string block, int minX, int maxX, int minZ, int maxZ, int minY, int maxY)
    {
        for (var x = minX; x <= maxX; x++)
        for (var z = minZ; z <= maxZ; z++)
        for (var y = minY; y <= maxY; y++)
        {
            var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
            Chunks.ChunkAt(x, y, z)!.SetBlockRaw(lx, ly, lz, Id(block), 0);
        }
    }

    /// <summary>Puts the hazard <paramref name="kind"/> on every column of the rectangle: "lava" and "water" two deep and
    /// flush with the floor, "spill" lava on top of it, "thorns" a hedge, "campfire" lit piles.</summary>
    public void Lay(string kind, int minX, int maxX, int minZ, int maxZ)
    {
        switch (kind)
        {
            case "lava" or "water":
                Fill(kind, minX, maxX, minZ, maxZ, FeetY - 2, FeetY - 1);
                break;
            case "spill":
                Fill("lava", minX, maxX, minZ, maxZ, FeetY, FeetY);
                break;
            case "thorns":
                Fill("garden_thorns", minX, maxX, minZ, maxZ, FeetY, FeetY + 1);
                break;
            default:
                for (var x = minX; x <= maxX; x++)
                for (var z = minZ; z <= maxZ; z++)
                    _campfires.Ignite(x, FeetY, z);
                break;
        }
    }

    /// <summary>The center of a body <paramref name="height"/> tall standing on the floor.</summary>
    public static Vector3 Standing(float x, float z, float height) => new(x, FeetY + 0.02f + height * 0.5f, z);

    /// <summary>Somebody standing on the floor.</summary>
    public static StubTarget Somebody(float x, float z) => new(StubTarget.EyeAt(new Vector3(x, FeetY, z)));
}
