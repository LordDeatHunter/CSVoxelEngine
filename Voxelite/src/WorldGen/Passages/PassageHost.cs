using System;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Passages;

/// <summary>
/// How far the rock that carries a passage runs on past the opening to either side, in blocks from the walls: from the
/// highest rock over the way it follows the crest outward and ends where the crest comes down to the arch's own top. A
/// mountain runs on well past the opening; a lone block ends beside it, and a rock tower (<paramref name="OnTower"/>) looks
/// like one even where low hills run on behind it.
/// </summary>
internal readonly record struct PassageHost(float Left, float Right, bool OnTower)
{
    // One stride along the crest, and how far the crest may swing in it
    private const float Stride = 8f;
    private const float Swing = 4f;
    private const int Swings = 3;

    /// <summary>The farther and the nearer end of the rock.</summary>
    internal float Longer => MathF.Max(Left, Right);
    internal float Shorter => MathF.Min(Left, Right);

    /// <summary>Whether it is a mountain rather than a lone block.</summary>
    internal bool IsMountain => (OnTower ? Shorter : Longer) >= PassageConfig.HostRun;

    /// <summary>The host of <paramref name="site"/> on <paramref name="land"/>, followed to
    /// <see cref="PassageConfig.HostReach"/> blocks on each side.</summary>
    internal static PassageHost Of(MountainPassage site, Func<float, float, float> land) =>
        new(Follow(site, land, -1f), Follow(site, land, 1f), RockTowers.IsNear(site.X, site.Z, 0f));

    private static float Follow(MountainPassage site, Func<float, float, float> land, float side)
    {
        var along = 0.5f * (site.MouthA + site.MouthB);
        var roof = site.FloorAt(along) + site.Height;
        var run = 0f;
        for (; run < PassageConfig.HostReach; run += Stride)
        {
            var highest = float.MinValue;
            var at = along;
            for (var k = -Swings; k <= Swings; k++)
            {
                var (x, z) = site.PointAt(along + k * Swing, side * (site.HalfWidth + run + Stride));
                var height = land(x, z);
                if (height <= highest) continue;
                highest = height;
                at = along + k * Swing;
            }
            if (highest < roof) break;
            along = at;
        }
        return run;
    }
}
