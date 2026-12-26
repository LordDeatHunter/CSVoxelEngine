using System.Numerics;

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

    /// <summary>The height of the cell its feet are in.</summary>
    public int Level => MathUtils.FloorToInt(Feet.Y + FeetTolerance);

    /// <summary>The same body standing in the middle of a cell.</summary>
    public static Vector3 StandingIn(int x, int level, int z) => new(x + 0.5f, level, z + 0.5f);
}
