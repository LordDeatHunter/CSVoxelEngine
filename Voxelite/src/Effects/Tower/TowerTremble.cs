using System.Numerics;
using VoxelEngine.Simulation.Tower;

namespace VoxelEngine.Effects.Tower;

/// <summary>The trembling tower as the world shader draws it: its blocks lean with their height, the foot stands
/// still.</summary>
/// <param name="Center">The center column's middle, x and z.</param>
/// <param name="Radius">How far out its blocks reach.</param>
/// <param name="FootY">The height it stands still at, and below.</param>
/// <param name="SwayPerBlock">How far it leans per block above that, along x and z.</param>
internal readonly record struct TowerTremble(Vector2 Center, float Radius, float FootY, Vector2 SwayPerBlock)
{
    internal static readonly TowerTremble None = default;

    internal static TowerTremble Of(TowerRecord tower, float seconds)
    {
        // The ground slab's top: the apron and the terrain round the tower lie at it
        var foot = tower.Floors[0].BottomY + 1f;
        return new TowerTremble(new Vector2(tower.CenterX + 0.5f, tower.CenterZ + 0.5f), tower.OuterRadius + 1f, foot,
            TowerTremor.Sway(seconds) / (tower.Floors[^1].TopY - foot));
    }

    internal void Apply(Shader program)
    {
        program.SetUniform("uTrembleAt", new Vector4(Center, Radius, FootY));
        program.SetUniform("uTrembleSway", SwayPerBlock);
    }
}
