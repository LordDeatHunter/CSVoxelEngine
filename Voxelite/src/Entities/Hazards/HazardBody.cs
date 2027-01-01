using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Hazards;

/// <summary>A mob's body as the ground it may walk on is judged for it.</summary>
/// <param name="Feet">The middle of its underside.</param>
/// <param name="HalfWidth">Half its width.</param>
/// <param name="Height">Its height.</param>
/// <param name="Harm">What hurts it.</param>
public readonly record struct HazardBody(Vector3 Feet, float HalfWidth, float Height, MobHarm Harm)
{
    // A body resting on a block may lie a float step under its top
    private const float FeetTolerance = 0.05f;

    /// <summary>The height of the cell it walks on from: the one its feet are in, or, sunk in a fluid, the top one of
    /// that fluid, since a body floats up and climbs ashore off the surface, not off its feet; sunk in a mire, the one over
    /// its surface.</summary>
    public int LevelIn(ChunkManager chunks)
    {
        var level = MathUtils.FloorToInt(Feet.Y + FeetTolerance);
        var x = MathUtils.FloorToInt(Feet.X);
        var z = MathUtils.FloorToInt(Feet.Z);
        for (var i = 0; i < HazardConfig.SearchRadiusBlocks && IsFluid(chunks, x, level, z) && IsFluid(chunks, x, level + 1, z); i++)
            level++;
        // Out of a mire it climbs onto the ground beside its surface
        for (var i = 0; i < HazardConfig.SearchRadiusBlocks && BlockType.MireOf(chunks.GetBlockGlobal(x, level, z)) != null; i++)
            level++;
        return level;
    }

    private static bool IsFluid(ChunkManager chunks, int x, int y, int z) =>
        chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.HoldsFluid(id);

    /// <summary>The same body standing in the middle of a cell.</summary>
    public static Vector3 StandingIn(int x, int level, int z) => new(x + 0.5f, level, z + 0.5f);
}
