using System;
using System.Numerics;

namespace VoxelEngine.Simulation.Tower;

/// <summary>
/// Where a tower's roof altar and its forcefield dome are, from its record alone, so a client's mirror knows it too.
/// </summary>
/// <param name="Altar">The middle of the altar's top, where the beam starts.</param>
/// <param name="Hit">Where the beam strikes the dome: its apex.</param>
/// <param name="BaseY">The dome's lowest layer.</param>
/// <param name="Radius">The dome's radius at its base.</param>
/// <param name="Reach">The distance from the hit to the farthest film.</param>
public readonly record struct TowerDomeShape(Vector3 Altar, Vector3 Hit, float BaseY, float Radius, float Reach)
{
    public static TowerDomeShape Of(TowerRecord tower)
    {
        var x = tower.CenterX + 0.5f;
        var z = tower.CenterZ + 0.5f;
        var baseY = tower.Floors[^1].TopY + WorldGenerationConfig.TowerParapetHeight;
        var radius = tower.OuterRadius - WorldGenerationConfig.TowerApronDepth + 1f;
        const float height = WorldGenerationConfig.TowerDomeHeight + 0.5f;
        return new TowerDomeShape(new Vector3(x, tower.AltarCell.Y + 1f, z), new Vector3(x, baseY + height, z), baseY, radius,
            MathF.Sqrt(radius * radius + height * height));
    }

    /// <summary>The point of the dome in the direction (<paramref name="cos"/>, <paramref name="sin"/>),
    /// <paramref name="lift"/> (0..1) of the way up from its base to the apex.</summary>
    public Vector3 On(float cos, float sin, float lift)
    {
        var angle = lift * MathF.PI * 0.5f;
        var across = Radius * MathF.Cos(angle);
        return new Vector3(Hit.X + cos * across, BaseY + (Hit.Y - BaseY) * MathF.Sin(angle), Hit.Z + sin * across);
    }

    /// <summary>How far up (<see cref="On"/>'s lift) the dome is <paramref name="distance"/> from the hit.</summary>
    public float LiftAt(float distance)
    {
        // The distance only shrinks going up, so halving finds it
        var (low, high) = (0f, 1f);
        for (var i = 0; i < 10; i++)
        {
            var middle = (low + high) * 0.5f;
            if (Vector3.Distance(On(1f, 0f, middle), Hit) > distance) low = middle;
            else high = middle;
        }
        return (low + high) * 0.5f;
    }
}
