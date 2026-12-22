using System;

namespace VoxelEngine.WorldGen.Anomalies;

/// <summary>
/// A sinkhole's cut into the heightmap: a shaft of <see cref="Radius"/> (its wall wobbling by
/// <see cref="AnomalyConfig.SinkholeWallWobble"/> round three lobes turned by <see cref="Phase"/>) from the
/// <see cref="Ground"/> at its center down to an uneven floor: low mounds over <see cref="Floor"/>, its lowest level
/// (<see cref="AnomalyConfig.SinkholeMoundHeight"/>), with rubble banked against the wall. Over half the circle from
/// <see cref="LedgeAngle"/> a shelf <see cref="AnomalyConfig.SinkholeLedgeWidth"/> wide runs down the wall from just under
/// the mouth to <see cref="AnomalyConfig.SinkholeLedgeShare"/> of the depth, and round the mouth the ground slumps out to
/// <see cref="AnomalyConfig.SinkholeSlumpRadii"/> radii. A <see cref="Desert"/> sinkhole's rock is sandstone
/// (<see cref="SinkholeStone"/>). A pure value.
/// </summary>
internal readonly record struct SinkholeCut(float CenterX, float CenterZ, float Radius, int Ground, int Floor, float Phase,
    float LedgeAngle, bool Desert)
{
    /// <summary>The farthest column the slump reaches from the center.</summary>
    internal float Reach => Radius * (1f + AnomalyConfig.SinkholeWallWobble) * AnomalyConfig.SinkholeSlumpRadii + 1f;

    /// <summary>The highest the floor's mounds and rubble rise over <see cref="Floor"/>.</summary>
    internal static int MaxFloorRise => (int)MathF.Ceiling(AnomalyConfig.SinkholeMoundHeight + AnomalyConfig.SinkholeRubbleHeight);

    /// <summary>
    /// Lowers <paramref name="height"/> to the shaft's floor or ledge inside it (never raising it) and slumps it round the
    /// mouth. Returns 2 inside the shaft, 1 on the slump and 0 (unchanged) elsewhere.
    /// </summary>
    internal int Apply(float x, float z, ref int height)
    {
        var dx = x + 0.5f - CenterX;
        var dz = z + 0.5f - CenterZ;
        var d2 = dx * dx + dz * dz;
        if (d2 >= Reach * Reach) return 0;
        var angle = MathF.Atan2(dz, dx);
        var wall = WallAt(angle);
        var d = MathF.Sqrt(d2);
        var r = d / wall;
        if (r >= 1f)
        {
            var slump = AnomalyConfig.SinkholeSlumpDepth * (1f - MathUtils.SmoothStep(1f, AnomalyConfig.SinkholeSlumpRadii, r));
            var slumped = (int)MathF.Floor(Ground - slump);
            if (slumped >= height) return 0;
            height = slumped;
            return 1;
        }

        var floor = Floor + FloorRise(x, z, r);
        // The ledge: the outer ring of the wall over half the circle, stepping down as it goes round
        var turn = angle - LedgeAngle;
        turn -= MathF.Floor(turn / MathF.Tau) * MathF.Tau;
        if (d >= wall - AnomalyConfig.SinkholeLedgeWidth && turn <= MathF.PI)
            floor = (int)MathF.Floor(Ground - 3f - (Ground - Floor) * AnomalyConfig.SinkholeLedgeShare * turn / MathF.PI);
        height = Math.Min(height, floor);
        return 2;
    }

    /// <summary>
    /// Whether column (<paramref name="x"/>, <paramref name="z"/>) lies within <see cref="AnomalyConfig.SinkholeShellThickness"/>
    /// of the shaft's wall or inside it: the rock a desert sinkhole wears as sandstone, down to <see cref="ShellBottom"/>.
    /// </summary>
    internal bool InShell(int x, int z)
    {
        var dx = x + 0.5f - CenterX;
        var dz = z + 0.5f - CenterZ;
        var shell = WallAt(MathF.Atan2(dz, dx)) + AnomalyConfig.SinkholeShellThickness;
        return dx * dx + dz * dz < shell * shell;
    }

    /// <summary>The lowest y of a desert sinkhole's sandstone.</summary>
    internal int ShellBottom => Floor - AnomalyConfig.SinkholeShellDepth;

    private float WallAt(float angle) => Radius * (1f + AnomalyConfig.SinkholeWallWobble * MathF.Sin(3f * angle + Phase));

    // How far the floor rises over its lowest level at column (x, z), r of the way out to the wall: smooth mounds from a
    // hashed value lattice, and rubble rising toward the wall with a per-column jitter
    private int FloorRise(float x, float z, float r)
    {
        var seed = (int)(LedgeAngle * 65536f);
        var mounds = ValueNoise(x / AnomalyConfig.SinkholeMoundBlocks, z / AnomalyConfig.SinkholeMoundBlocks, seed);
        var jitter = 0.5f + 0.5f * SplitMix64.Unit(SplitMix64.Hash((int)x, (int)z, seed), 1);
        var rubble = AnomalyConfig.SinkholeRubbleHeight * MathUtils.SmoothStep(AnomalyConfig.SinkholeRubbleFrom, 1f, r) * jitter;
        return (int)MathF.Floor(AnomalyConfig.SinkholeMoundHeight * mounds + rubble);
    }

    // 0..1 bilinear value noise over a hashed integer lattice
    private static float ValueNoise(float x, float z, int seed)
    {
        var x0 = (int)MathF.Floor(x);
        var z0 = (int)MathF.Floor(z);
        var tx = MathUtils.SmoothStep(x - x0);
        var tz = MathUtils.SmoothStep(z - z0);
        var a = MathUtils.LerpUnclamped(Corner(x0, z0, seed), Corner(x0 + 1, z0, seed), tx);
        var b = MathUtils.LerpUnclamped(Corner(x0, z0 + 1, seed), Corner(x0 + 1, z0 + 1, seed), tx);
        return MathUtils.LerpUnclamped(a, b, tz);
    }

    private static float Corner(int x, int z, int seed) => SplitMix64.Unit(SplitMix64.Hash(x, z, seed), 0);
}
