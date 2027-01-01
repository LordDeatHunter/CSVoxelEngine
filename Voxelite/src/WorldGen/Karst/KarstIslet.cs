using System;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Karst;

/// <summary>
/// One accepted karst islet (<see cref="KarstIslets"/>): a sheer rock block standing in its water at
/// <see cref="Level"/>, its lobed outline (<see cref="LobedOutline"/>) jittered per column so the rim reads as broken
/// rock, its cap <see cref="Rise"/> blocks over the water at the rim, domed and tilted a little, sometimes stepped by an
/// inner block <see cref="TierRise"/> higher, and its rim undercut by the waterline notch. Immutable and a pure function
/// of its cluster's cell and the seed, so every chunk it reaches reads the same columns.
/// </summary>
internal sealed class KarstIslet
{
    private const int RimSalt = 0x4B524D31;  // "KRM1"
    private const int TierSalt = 0x4B524D32; // "KRM2"
    private const int TopSalt = 0x4B524D33;  // "KRM3"

    internal readonly float CenterX;
    internal readonly float CenterZ;

    /// <summary>The nominal outline radius (blocks).</summary>
    internal readonly float Radius;

    /// <summary>The farthest any of its columns lies from the center (blocks).</summary>
    internal readonly float Reach;

    /// <summary>The level of the water it stands in: the sea level or its lake's surface.</summary>
    internal readonly int Level;

    /// <summary>The land biome its top wears (the coast's behind a sea islet, the lake's own).</summary>
    internal readonly Biome Land;

    internal readonly int Rise;
    internal readonly float Dome;
    internal readonly float TiltX;
    internal readonly float TiltZ;
    internal readonly float TierShare;
    internal readonly int TierRise;
    internal readonly float NotchDepth;
    internal readonly int NotchHeight;
    private readonly LobedOutline _outline;
    private readonly LobedOutline _tierOutline;

    internal KarstIslet(float centerX, float centerZ, float radius, int level, Biome land, int rise, float dome,
        float tiltX, float tiltZ, float tierShare, int tierRise, float notchDepth, int notchHeight,
        LobedOutline outline, LobedOutline tierOutline)
    {
        CenterX = centerX;
        CenterZ = centerZ;
        Radius = radius;
        Reach = MaxReachOf(radius);
        Level = level;
        Land = land;
        Rise = rise;
        Dome = dome;
        TiltX = tiltX;
        TiltZ = tiltZ;
        TierShare = tierShare;
        TierRise = tierRise;
        NotchDepth = notchDepth;
        NotchHeight = notchHeight;
        _outline = outline;
        _tierOutline = tierOutline;
    }

    /// <summary>The farthest a column of an islet of nominal <paramref name="radius"/> can lie from its center.</summary>
    internal static float MaxReachOf(float radius) => radius * (1f + KarstConfig.Lobing) + KarstConfig.RimJitter + 1f;

    /// <summary>
    /// Whether column (<paramref name="x"/>, <paramref name="z"/>) lies inside the islet, with the top of its cap and
    /// whether its rim is undercut at the waterline there.
    /// </summary>
    internal bool TryColumn(int x, int z, out int top, out bool notched)
    {
        top = 0;
        notched = false;
        var dx = x - CenterX;
        var dz = z - CenterZ;
        var distance2 = dx * dx + dz * dz;
        if (distance2 >= Reach * Reach) return false;

        var distance = MathF.Sqrt(distance2);
        var rim = Radius * _outline.Factor(dx, dz) + 2f * KarstConfig.RimJitter * LobedOutline.Jitter(x, z, RimSalt);
        if (distance >= rim) return false;

        var t = distance / rim;
        var lift = Dome * (1f - t * t) + (TiltX * dx + TiltZ * dz) / Radius
                   + 0.6f * (LobedOutline.Jitter(x, z, TopSalt) + 0.5f);
        top = Level + Rise + (int)MathF.Floor(MathF.Max(0f, lift));
        if (TierRise > 0)
        {
            var tierRim = Radius * TierShare * _tierOutline.Factor(dx, dz)
                          + 2f * KarstConfig.RimJitter * LobedOutline.Jitter(x, z, TierSalt);
            if (distance < tierRim) top += TierRise;
        }
        top = Math.Min(top, (int)WorldGenerationConfig.DynamicReliefCeilingHeight);
        notched = NotchHeight > 0 && rim - distance < NotchDepth;
        return true;
    }
}
