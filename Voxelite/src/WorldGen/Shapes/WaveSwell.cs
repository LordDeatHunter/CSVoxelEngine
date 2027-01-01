using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// A field of smooth slickrock swells: a surface over <see cref="BaseY"/> summed from rounded elliptical domes
/// (<see cref="Dome"/>, each rising <c>(1 - d²)^1.5</c> of its height toward its center), with a winding trough
/// (a sine path across the axis) scoured through it, so the swells rise and fall in long curves like dune-bedded
/// sandstone. Solid from far below up to the surface wherever it is above the base. Shared shape code (the wave rock);
/// a pure value built once per site, every cell a function of its fields.
/// </summary>
internal sealed class WaveSwell
{
    /// <summary>One rounded dome: its center, unit axis, half extents along and across it, and height.</summary>
    internal readonly record struct Dome(float X, float Z, float AxisX, float AxisZ, float Along, float Across, float Height);

    internal readonly int BaseY;
    private readonly Dome[] _domes;
    private readonly float _troughX, _troughZ, _troughAxisX, _troughAxisZ, _troughDepth, _troughWidth, _troughWave,
        _troughPeriod, _troughPhase;

    /// <summary>The inclusive world box of the columns it covers.</summary>
    internal readonly (int MinX, int MinZ, int MaxX, int MaxZ) Box;

    /// <summary>The highest solid cell any column can hold.</summary>
    internal readonly int Top;

    internal WaveSwell(int baseY, Dome[] domes, float troughX, float troughZ, float troughAxisX, float troughAxisZ,
        float troughDepth, float troughWidth, float troughWave, float troughPeriod, float troughPhase)
    {
        BaseY = baseY;
        _domes = domes;
        (_troughX, _troughZ, _troughAxisX, _troughAxisZ) = (troughX, troughZ, troughAxisX, troughAxisZ);
        (_troughDepth, _troughWidth, _troughWave, _troughPeriod, _troughPhase) =
            (troughDepth, troughWidth, troughWave, troughPeriod, troughPhase);
        var (minX, minZ, maxX, maxZ) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        foreach (var d in domes)
        {
            var r = MathF.Max(d.Along, d.Across) + 1f;
            minX = Math.Min(minX, (int)MathF.Floor(d.X - r));
            minZ = Math.Min(minZ, (int)MathF.Floor(d.Z - r));
            maxX = Math.Max(maxX, (int)MathF.Ceiling(d.X + r));
            maxZ = Math.Max(maxZ, (int)MathF.Ceiling(d.Z + r));
        }
        Box = (minX, minZ, maxX, maxZ);
        // The highest surface, sampled every other column (a dome is smooth, so the samples miss it by under a block)
        var high = 0f;
        for (var x = minX; x <= maxX; x += 2)
        for (var z = minZ; z <= maxZ; z += 2)
            high = MathF.Max(high, SurfaceAt(x, z));
        Top = baseY + (int)MathF.Ceiling(high) + 1;
    }

    internal IReadOnlyList<Dome> Domes => _domes;

    /// <summary>The swells' height over <see cref="BaseY"/> at the column (x, z): 0 off the field.</summary>
    internal float SurfaceAt(int x, int z)
    {
        float px = x + 0.5f, pz = z + 0.5f;
        var s = 0f;
        foreach (var d in _domes)
        {
            var dx = px - d.X;
            var dz = pz - d.Z;
            var a = (dx * d.AxisX + dz * d.AxisZ) / d.Along;
            var b = (dz * d.AxisX - dx * d.AxisZ) / d.Across;
            var d2 = a * a + b * b;
            if (d2 >= 1f) continue;
            var k = 1f - d2;
            s += d.Height * k * MathF.Sqrt(k);
        }
        if (s <= 0f) return 0f;
        var tx = px - _troughX;
        var tz = pz - _troughZ;
        var along = tx * _troughAxisX + tz * _troughAxisZ;
        var across = tz * _troughAxisX - tx * _troughAxisZ - _troughWave * MathF.Sin(along / _troughPeriod + _troughPhase);
        var t = across / _troughWidth;
        return MathF.Max(0f, s - _troughDepth * MathF.Exp(-t * t));
    }

    /// <summary>
    /// The solid cells of column (x, z) as a band mask over <paramref name="bandBase"/> (<see cref="Funky.FunkyColumns"/>'
    /// layout): every cell above the base up to the surface, none where the surface is under one cell.
    /// </summary>
    internal UInt128 Bits(int x, int z, int bandBase)
    {
        if (x < Box.MinX || x > Box.MaxX || z < Box.MinZ || z > Box.MaxZ) return UInt128.Zero;
        var s = SurfaceAt(x, z);
        if (s < 1f) return UInt128.Zero;
        var top = Math.Min(BaseY + (int)MathF.Floor(s), bandBase + 127);
        var count = top - bandBase;
        if (count <= 0) return UInt128.Zero;
        // Cells bandBase + 1 .. top
        var run = count >= 127 ? ~UInt128.Zero >> 1 : (UInt128.One << count) - UInt128.One;
        return run << 1;
    }
}
