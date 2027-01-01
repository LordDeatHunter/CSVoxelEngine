using System;
using VoxelEngine.WorldGen.Water.Shores;

namespace VoxelEngine.WorldGen.Water.Grand;

/// <summary>
/// One accepted grand lake (<see cref="GrandLakes.SiteAt"/>; a cell without one is null): its bent center line
/// (<see cref="Line"/>), its <see cref="Depth"/> under the sea level in the middle, the forms along its shores, and
/// <see cref="Reach"/>, the farthest from the line's center any column it changes lies.
/// </summary>
internal sealed record GrandLakeSite(LakeReach Line, float Depth, float Reach, ShoreForms Shores)
{
    /// <summary>The most water either side of the line, before the shore forms.</summary>
    internal float MaxHalfWidth => Line.HalfWidth * (1f + GrandLakeConfig.WidthVariation) + GrandLakeConfig.RaggedBlocks;

    /// <summary>The water's half-width at <paramref name="u"/> blocks along the line, tapering toward the round ends.</summary>
    internal float HalfWidthAt(float u)
    {
        var along = Math.Clamp(u, -Line.HalfLength, Line.HalfLength);
        var width = 1f + GrandLakeConfig.WidthVariation * TerrainNoise.GrandLakeWidthNoise.GetNoise(along, Line.WidthRow);
        var end = MathUtils.SmoothStep(0.5f, 1f, MathF.Abs(along) / Line.HalfLength);
        return Line.HalfWidth * width * MathUtils.Lerp(1f, GrandLakeConfig.EndWidthShare, end);
    }
}
