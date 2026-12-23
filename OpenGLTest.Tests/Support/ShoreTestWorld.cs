using System.Numerics;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Player;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// A headless shore: over chunk columns -3..3 on both axes, a flat land of one block up to <see cref="LandTop"/> for
/// chunk x up to 0 (block x up to 15) and water from a bed at <see cref="BedTop"/> up to the sea level beside it, both
/// halves of one biome; the world source says so, so the spawn searches, the beach test and the shore judge read it as
/// worldgen would. <see cref="PlayerEye"/> stands on the land a few blocks from the water.
/// </summary>
internal static class ShoreTestWorld
{
    /// <summary>The land's top cell: in the shoreline band, so sand there is beach.</summary>
    public const int LandTop = 1;

    /// <summary>The water's bed; water fills the cells above it up to the sea level.</summary>
    public const int BedTop = -7;

    /// <summary>The last land column (block x); the water starts at the next.</summary>
    public const int ShoreX = 15;

    /// <summary>The eye of a player standing on the land, a few blocks from the water.</summary>
    public static Vector3 PlayerEye => new(ShoreX - 5.5f, LandTop + 1 + Camera.EyeHeight, 0.5f);

    /// <summary>The shore of <paramref name="land"/> (sand for a beach) beside water, both of <paramref name="biome"/>
    /// (<see cref="Biome.Ocean"/> water is the sea, any other a lake).</summary>
    public static ChunkManager Build(ushort land, Biome biome, Biome? waterBiome = null)
    {
        var warm = biome is Biome.Jungle or Biome.Savanna or Biome.Desert or Biome.Swamp or Biome.Mangrove;
        var dry = new FlatWorldSource(-3, 0, -3, 3, LandTop, land, biome, warm ? 0.8f : 0.2f, 0.5f);
        var wet = new FlatWorldSource(1, 3, -3, 3, BedTop, land, waterBiome ?? biome, warm ? 0.8f : 0.2f, 0.5f,
            waterLevel: WorldGenerationConfig.SeaLevel);
        var source = new SplitSource(dry, wet);
        var chunks = new ChunkManager(null!) { WorldSource = source };
        for (var cx = -3; cx <= 3; cx++)
        for (var cz = -3; cz <= 3; cz++)
        for (var cy = -1; cy <= 0; cy++)
        {
            var pos = new Vector3(cx, cy, cz);
            var chunk = new Chunk(null!, pos, generateBlockData: false);
            source.Fill(chunk);
            chunk.IsBlockDataReady = true;
            chunks.Chunks[pos] = chunk;
        }
        return chunks;
    }

    // Land up to chunk column x = 0, water from x = 1
    private sealed class SplitSource(IWorldSource dry, IWorldSource wet) : IWorldSource
    {
        private IWorldSource Of(int chunkX) => chunkX <= 0 ? dry : wet;

        public bool Supplies(int chunkX, int chunkZ) => Of(chunkX).Supplies(chunkX, chunkZ);

        public ColumnData GetColumn(int chunkX, int chunkZ) => Of(chunkX).GetColumn(chunkX, chunkZ);

        public void Fill(Chunk chunk) => Of((int)chunk.Position.X).Fill(chunk);

        public bool IsReady(int chunkX, int chunkZ) => Of(chunkX).IsReady(chunkX, chunkZ);

        public bool TryGet(int chunkX, int chunkZ, out ColumnTerrain terrain) =>
            Of(chunkX).TryGet(chunkX, chunkZ, out terrain);
    }
}
