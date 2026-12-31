using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Particles.Splashes;
using VoxelEngine.Player;

namespace VoxelEngine.Particles;

/// <summary>
/// The water-splash rule, GL-free beside <see cref="LandingDust"/>: how many droplets a body
/// crossing the water surface throws and how fast, from the speed it crossed at. Nothing under
/// <see cref="JuiceConfig.WaterSplashMinSpeed"/> (a body drifting across), then both grow
/// along <see cref="MathUtils.ImpactStrength"/> to their caps at
/// <see cref="JuiceConfig.WaterSplashFullSpeed"/>; the count also scales with the body's size.
/// <see cref="Track"/> steps one body's <see cref="WaterSplashTracker"/> and throws the droplets: pale
/// <see cref="DebrisLook.Color"/> chips from the water top of the column it crossed
/// (<see cref="ChunkManager.GetFluidColumnTopGlobal"/>), never off lava or oil; the splash that stands on the surface where a
/// body falls in (<see cref="FluidSplashSystem"/>) rises off every fluid. Cosmetic: the world runs it in
/// singleplayer and on a client, never on a headless server.
/// </summary>
public static class WaterSplash
{
    /// <summary>Droplets a body of <paramref name="scale"/> (1 for the player) crossing the surface at
    /// <paramref name="speed"/> blocks per second throws; 0 under the minimum speed.</summary>
    public static int Count(float speed, float scale = 1f)
    {
        if (!(speed >= JuiceConfig.WaterSplashMinSpeed) || !(scale > 0f)) return 0;
        return (int)MathF.Round(MathUtils.Lerp(JuiceConfig.WaterSplashMinCount,
            JuiceConfig.WaterSplashMaxCount, Strength(speed)) * scale);
    }

    /// <summary>Launch speed in blocks per second of those droplets; 0 under the minimum speed.</summary>
    public static float Speed(float speed)
    {
        if (!(speed >= JuiceConfig.WaterSplashMinSpeed)) return 0f;
        return MathUtils.Lerp(JuiceConfig.WaterSplashMinLaunch, JuiceConfig.WaterSplashMaxLaunch,
            Strength(speed));
    }

    /// <summary>
    /// One frame of a body whose lowest point is <paramref name="bottom"/>: steps its
    /// <paramref name="tracker"/> (in water when that point is under the fluid surface of its cell, or
    /// as <paramref name="inWater"/> says when given, as the player's swim state does) and, on an entry or
    /// exit, throws <see cref="Count"/> droplets up off the water top of the column it crossed, out of a
    /// ring <paramref name="scale"/> times a player's width. Returns how many it threw (0 off lava, where
    /// no water is found, or for a crossing too slow to splash). A body that fell in also starts a
    /// <paramref name="standing"/> splash, whatever the fluid.
    /// </summary>
    internal static int Track(WaterSplashTracker tracker, Vector3 bottom, float deltaTime, float scale,
        ChunkManager chunks, BlockDebrisSystem debris, bool? inWater = null, Random? random = null,
        RippleSystem? ripples = null, FluidSplashSystem? standing = null)
    {
        var x = MathUtils.FloorToInt(bottom.X);
        var y = MathUtils.FloorToInt(bottom.Y);
        var z = MathUtils.FloorToInt(bottom.Z);
        var wet = inWater ?? bottom.Y < chunks.GetFluidSurfaceGlobal(x, y, z);
        tracker.Crossed = 0;
        if (!tracker.Step(wet, bottom.Y, deltaTime, out var speed)) return 0;
        if (!TryFluidTop(chunks, x, y, z, out var fluid, out var top)) return 0;
        if (tracker.InWater) standing?.Spawn(fluid, new Vector3(bottom.X, top, bottom.Z), speed, scale);
        var count = Count(speed, scale);
        if (count > 0) tracker.Crossed = fluid;
        // Only water throws water droplets and ripples (BlockType.IsWater): lava and oil throw none
        if (!BlockType.IsWater(fluid)) return 0;

        // A ripple spreads for every crossing the tracker reports, however gentle: a drop landing too
        // softly to throw droplets still dimples the surface
        ripples?.Spawn(new Vector3(bottom.X, top, bottom.Z), Strength(speed), RippleScale(scale));

        if (count <= 0) return 0;

        debris.Splash(new Vector3(bottom.X, top, bottom.Z), JuiceConfig.WaterSplashColor,
            PlayerPhysics.PlayerRadius * scale, count, Speed(speed), JuiceConfig.WaterSplashSize, random);
        return count;
    }

    // The fluid the body crossed and its top: its own cell going in, the cell under it coming out
    private static bool TryFluidTop(ChunkManager chunks, int x, int y, int z, out ushort fluid, out float top)
    {
        for (var cy = y; cy >= y - 1; cy--)
        {
            if (!chunks.TryGetCell(x, cy, z, out fluid, out _) || !BlockType.IsFluid(fluid)) continue;
            top = chunks.GetFluidColumnTopGlobal(x, cy, z);
            return float.IsFinite(top);
        }

        fluid = 0;
        top = 0f;
        return false;
    }

    /// <summary>How far a body of <paramref name="scale"/> spreads its ring against the player's: wider for a
    /// big one, never under a third of it so a pebble still reads.</summary>
    public static float RippleScale(float scale) => MathF.Max(0.33f, MathF.Sqrt(scale));

    /// <summary>The 0..1 strength of a crossing at <paramref name="speed"/>: 0 under the minimum splash
    /// speed (still a faint ring), 1 at the full one.</summary>
    public static float Strength(float speed) =>
        MathUtils.ImpactStrength(speed, JuiceConfig.WaterSplashMinSpeed,
            JuiceConfig.WaterSplashFullSpeed);
}
