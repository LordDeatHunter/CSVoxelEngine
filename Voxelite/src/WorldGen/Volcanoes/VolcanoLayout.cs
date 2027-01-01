using System;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>
/// Where a volcano's dungeon lies, a pure function of its site: the entrance side (a hashed cardinal, <see cref="Facing"/>)
/// every hall runs out along and the arena's gate opens on, and the standing height of each floor. Local coordinates
/// measure <c>a</c> blocks out from the deep axis along the entrance side and <c>b</c> across it (a quarter turn
/// counter-clockwise seen from above), so every room is an axis-aligned box whichever way the site faces. Top down:
/// the throat (<see cref="Top"/>, the crater floor's cell), the gate hall, the foundry, the vault and the gate level
/// (the arena's arm tips, the antechamber). The chamber is a constant, so the summit's spread is taken up above the
/// foundry: by the loops of the first stairwell and the first helix's drop.
/// </summary>
internal readonly record struct VolcanoLayout(int Facing, int Top, int GateHall, int Foundry, int Vault, int Gate)
{
    private const int FacingSalt = 0x3A7;

    /// <summary>Outward cardinal directions, counter-clockwise from +X.</summary>
    private static readonly (int X, int Z)[] Cardinals = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    /// <summary>The standing height of the arena's arm tips, its gate and the antechamber: a constant of the chamber.</summary>
    internal const int GateLevel = WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1
        + WorldGenerationConfig.VolcanoArenaDeckRise;

    internal const int VaultLevel = GateLevel + WorldGenerationConfig.VolcanoVaultRise;
    internal const int FoundryLevel = VaultLevel + WorldGenerationConfig.VolcanoFoundryRise;

    internal static VolcanoLayout Of(VolcanoSite site)
    {
        var top = site.Floor - WorldGenerationConfig.VolcanoFunnelDepth;
        const int loop = WorldGenerationConfig.VolcanoStairwellLoopDrop;
        const int least = WorldGenerationConfig.VolcanoStairwellMinLoops;
        // Whatever the summit leaves past the least stairwell and helix: a loop more for every loop and a half of it
        var spare = top + 1 - FoundryLevel - least * loop - WorldGenerationConfig.VolcanoHelixMinDrop;
        var loops = least + Math.Clamp(FloorDiv(2 * spare, 3 * loop), 0,
            WorldGenerationConfig.VolcanoStairwellMaxLoops - least);
        return new VolcanoLayout(FacingOf(site), top, FoundryLevel + loops * loop, FoundryLevel, VaultLevel, GateLevel);
    }

    /// <summary>The site's entrance side, an index into the cardinals counter-clockwise from +X.</summary>
    internal static int FacingOf(VolcanoSite site) =>
        (int)(SplitMix64.Hash(site.Deep.AxisX, site.Deep.AxisZ, FacingSalt) % 4);

    /// <summary>The entrance side's unit vector.</summary>
    internal static (int X, int Z) Forward(VolcanoSite site) => Cardinals[FacingOf(site)];

    /// <summary>An axis-relative column in local coordinates.</summary>
    internal (long A, long B) ToLocal(long dx, long dz)
    {
        var (fx, fz) = Cardinals[Facing];
        return (dx * fx + dz * fz, dz * fx - dx * fz);
    }

    /// <summary>A local column, axis-relative.</summary>
    internal (int Dx, int Dz) ToWorld(int a, int b)
    {
        var (fx, fz) = Cardinals[Facing];
        return (a * fx - b * fz, a * fz + b * fx);
    }

    /// <summary>The engine face index (north -Z 0, south +Z 1, west -X 2, east +X 3) a local direction points to.</summary>
    internal int FaceOf(int a, int b)
    {
        var (dx, dz) = ToWorld(a, b);
        return FaceToward(dx, dz);
    }

    /// <summary>The engine face index nearest a horizontal world direction.</summary>
    internal static int FaceToward(long x, long z) =>
        Math.Abs(x) >= Math.Abs(z) ? (x > 0 ? 3 : 2) : (z > 0 ? 1 : 0);

    /// <summary>How many loops the first stairwell (gate hall to foundry) turns.</summary>
    internal int UpperLoops => (GateHall - Foundry) / WorldGenerationConfig.VolcanoStairwellLoopDrop;

    private static int FloorDiv(int value, int divisor) => (int)Math.Floor(value / (double)divisor);
}
