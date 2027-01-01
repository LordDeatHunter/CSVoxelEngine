using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// The rock of one hill outcrop (<see cref="HillOutcrops"/>), voxelized whole from its hash and the ground round it,
/// so every chunk it reaches stamps the same cells. A rib is a thin (1-2 block) superellipsoid plate whose length runs
/// up the slope and is pitched up steeper than it, so it rises out of the hillside at a clear diagonal like a stratum breaking the
/// surface; a rounded stone is a low, squat, elongated one. Either sits with its center near the ground surface, so it
/// is partly buried, and rises a hashed number of blocks over the center column's ground. Every column the shape reaches
/// above the ground is filled from the ground up to the shape's highest cell there, so the top edge steps up like a
/// staircase and no part floats or overhangs; cells deeper than <see cref="UplandsConfig.HillOutcropBurial"/> under their
/// column's ground are dropped. The rock is plain stone with sparse cobblestone and mossy accents, and on most rocks grass
/// over dirt caps the low stretch of the back so it blends into the hillside. A pure function of the hash, the center,
/// the uphill direction and the column heights.
/// </summary>
internal static class OutcropShape
{
    private const int CellSalt = 0x484F4345; // "HOCE"

    private static readonly ushort Stone;
    private static readonly ushort Cobblestone;
    private static readonly ushort MossyCobblestone;
    private static readonly ushort Grass;
    private static readonly ushort Dirt;

    static OutcropShape()
    {
        Stone = ContentRegistry.RequireBlock("stone").Id;
        Cobblestone = ContentRegistry.RequireBlock("cobblestone").Id;
        MossyCobblestone = ContentRegistry.RequireBlock("mossy_cobblestone").Id;
        Grass = ContentRegistry.RequireBlock("grass").Id;
        Dirt = ContentRegistry.RequireBlock("dirt").Id;
    }

    // How far the roughness can push a surface out along any axis: the inside test allows f <= 1 + roughness, and every
    // term of f grows at least with the square of its coordinate's share of the half extent
    private static readonly float RoughScale = MathF.Sqrt(1f + UplandsConfig.HillOutcropRoughness);

    /// <summary>The farthest a cell's column can lie from the center column on either axis (blocks).</summary>
    internal static readonly int MaxReach = (int)MathF.Ceiling(RoughScale * MathF.Max(
        MathF.Sqrt(UplandsConfig.HillOutcropRibMaxLength * UplandsConfig.HillOutcropRibMaxLength
                   + UplandsConfig.HillOutcropRibMaxWidth * UplandsConfig.HillOutcropRibMaxWidth
                   + UplandsConfig.HillOutcropRibMaxThickness * UplandsConfig.HillOutcropRibMaxThickness),
        MathF.Sqrt(2f * UplandsConfig.HillOutcropRoundMaxRadius * UplandsConfig.HillOutcropRoundMaxRadius
                   + UplandsConfig.HillOutcropRoundMaxHalfHeight * UplandsConfig.HillOutcropRoundMaxHalfHeight))) + 1;

    /// <summary>The highest a cell can stand over the center column's ground: higher cells are dropped.</summary>
    internal const int MaxRise = UplandsConfig.HillOutcropRibMaxRise + 1;

    /// <summary>
    /// The outcrop of site hash <paramref name="hash"/> centered on column (<paramref name="centerX"/>,
    /// <paramref name="centerZ"/>) whose ground is <paramref name="groundY"/>, or <see cref="OutcropSite.None"/> when
    /// it would stand in water or show less than two blocks above the ground. A rib's length runs along
    /// <paramref name="uphill"/> (any length; zero picks a hashed heading).
    /// </summary>
    internal static OutcropSite Build(ulong hash, int centerX, int centerZ, int groundY, Vector2 uphill)
    {
        var round = SplitMix64.Unit(hash, 4) < UplandsConfig.HillOutcropRoundShare;
        Orient(hash, round, uphill, out var l, out var w, out var n, out var a, out var b, out var c, out var rise);

        // The center sits so the top reaches about rise blocks over the ground, but never far above the ground surface
        // (HillOutcropMaxLift: a good share of the rock stays buried)
        var halfHeight = MathF.Sqrt(Sq(a * l.Y) + Sq(b * w.Y) + Sq(c * n.Y));
        var centerY = Math.Min(groundY + 1 + rise - halfHeight, groundY + 1 + UplandsConfig.HillOutcropMaxLift * halfHeight);
        var boxHalf = (a * MathF.Abs(l.Y) + b * MathF.Abs(w.Y) + c * MathF.Abs(n.Y)) * RoughScale;

        var reach = MaxReach;
        var size = 2 * reach + 1;
        var ground = new int[size * size];
        var flooded = new bool[size * size];
        var lowestGround = int.MaxValue;
        for (var ox = -reach; ox <= reach; ox++)
        for (var oz = -reach; oz <= reach; oz++)
        {
            int x = centerX + ox, z = centerZ + oz;
            var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            var li = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
            var k = (ox + reach) * size + oz + reach;
            ground[k] = column.Heights[li];
            flooded[k] = column.WaterLevel[li] > column.Bed[li] || column.LavaPool[li];
            lowestGround = Math.Min(lowestGround, ground[k]);
        }

        var minY = Math.Max((int)MathF.Floor(centerY - boxHalf) - 1, lowestGround - UplandsConfig.HillOutcropBurial);
        var maxY = Math.Min((int)MathF.Ceiling(centerY + boxHalf) + 1, groundY + MaxRise);
        if (maxY < minY) return OutcropSite.None;
        var height = maxY - minY + 1;

        // The rock's cells: those the shape holds (1), and under them every column filled with earth (2) from its ground
        // up, so a pitched rib is a stone band stepping up like a staircase over a soil bank and nothing overhangs
        var cells = new byte[size * size * height];
        var top = new int[size * size];
        var p = UplandsConfig.HillOutcropSquareness;
        var above = 0;
        for (var ox = -reach; ox <= reach; ox++)
        for (var oz = -reach; oz <= reach; oz++)
        {
            var k = (ox + reach) * size + oz + reach;
            var g = ground[k];
            var yLow = Math.Max(minY, g - UplandsConfig.HillOutcropBurial);
            top[k] = int.MinValue;
            for (var y = yLow; y <= maxY; y++)
            {
                var pos = new Vector3(ox, y + 0.5f - centerY, oz);
                var f = MathF.Pow(MathF.Abs(Vector3.Dot(pos, l)) / a, p) + MathF.Pow(MathF.Abs(Vector3.Dot(pos, w)) / b, p)
                        + Sq(Vector3.Dot(pos, n) / c);
                var rough = (SplitMix64.Unit(CellHash(centerX + ox, y, centerZ + oz), 0) * 2f - 1f)
                            * UplandsConfig.HillOutcropRoughness;
                if (f > 1f + rough) continue;
                cells[k * height + y - minY] = 1;
                top[k] = y;
            }
            if (top[k] == int.MinValue) continue;
            if (flooded[k]) return OutcropSite.None;
            for (var y = g + 1; y < top[k]; y++)
                if (cells[k * height + y - minY] == 0) cells[k * height + y - minY] = 2;
            above += Math.Max(0, top[k] - g);
        }
        if (above < 2) return OutcropSite.None;

        // Grass caps the tops of the low stretch of a capped rock (up to capHeight over the ground), so its back blends
        // into the hillside while the high end stays bare stone
        var capped = SplitMix64.Unit(hash, 12) < (round ? UplandsConfig.HillOutcropRoundCapChance : UplandsConfig.HillOutcropCapChance);
        var capHeight = round ? MaxRise : 1 + (int)(SplitMix64.Unit(hash, 14) * UplandsConfig.HillOutcropCapShare * rise);
        var mossy = SplitMix64.Unit(hash, 13) < UplandsConfig.HillOutcropMossyChance;
        var xs = new List<int>();
        var ys = new List<int>();
        var zs = new List<int>();
        var blocks = new List<ushort>();
        var aboveGround = new List<bool>();
        var radius = 0f;
        for (var ix = 0; ix < size; ix++)
        for (var iz = 0; iz < size; iz++)
        {
            var k = ix * size + iz;
            if (top[k] == int.MinValue) continue;
            radius = MathF.Max(radius, MathF.Sqrt(Sq(ix - reach) + Sq(iz - reach)));
            int columnX = centerX + ix - reach, columnZ = centerZ + iz - reach;
            var capTop = capped && top[k] > ground[k] && top[k] - ground[k] <= capHeight
                         && SplitMix64.Unit(CellHash(columnX, top[k], columnZ), 3) < UplandsConfig.HillOutcropCapCover;
            for (var iy = 0; iy < height; iy++)
            {
                var cell = cells[k * height + iy];
                if (cell == 0) continue;
                var y = minY + iy;
                var exposedTop = y > ground[k] && y == top[k];
                ushort block;
                if (capTop && y == top[k]) block = Grass;
                else if (cell == 2 || (capTop && y == top[k] - 1 && y > ground[k])) block = Dirt;
                else
                {
                    var roll = SplitMix64.Unit(CellHash(columnX, y, columnZ), 1);
                    block = mossy && exposedTop && roll < UplandsConfig.HillOutcropMossShare ? MossyCobblestone
                        : SplitMix64.Unit(CellHash(columnX, y, columnZ), 2) < UplandsConfig.HillOutcropCobbleShare ? Cobblestone
                        : Stone;
                }
                xs.Add(columnX);
                ys.Add(y);
                zs.Add(columnZ);
                blocks.Add(block);
                aboveGround.Add(y > ground[k]);
            }
        }
        return new OutcropSite(true, centerX, centerZ, groundY, radius, xs.ToArray(), ys.ToArray(), zs.ToArray(),
            blocks.ToArray(), aboveGround.ToArray());
    }

    // The rock's axes (length, width, thickness), half extents along them and the rise it aims for. A rib's length runs
    // up the slope (jittered), pitched up steeper than it so its high end stands out of the hillside
    private static void Orient(ulong hash, bool round, Vector2 uphill, out Vector3 l, out Vector3 w, out Vector3 n,
        out float a, out float b, out float c, out int rise)
    {
        var yaw = uphill.LengthSquared() > 0f
            ? MathF.Atan2(uphill.Y, uphill.X)
              + (SplitMix64.Unit(hash, 5) * 2f - 1f) * UplandsConfig.HillOutcropSlopeYawJitter * (MathF.PI / 180f)
            : SplitMix64.Unit(hash, 5) * MathF.Tau;
        var along = new Vector3(MathF.Cos(yaw), 0f, MathF.Sin(yaw));
        var side = new Vector3(-MathF.Sin(yaw), 0f, MathF.Cos(yaw));
        if (round)
        {
            // A low rounded stone: squat, its width axis upright
            l = along;
            w = Vector3.UnitY;
            n = side;
            a = MathUtils.Lerp(UplandsConfig.HillOutcropRoundMinRadius, UplandsConfig.HillOutcropRoundMaxRadius,
                SplitMix64.Unit(hash, 6));
            c = MathUtils.Lerp(UplandsConfig.HillOutcropRoundMinRadius, UplandsConfig.HillOutcropRoundMaxRadius,
                SplitMix64.Unit(hash, 7)) * UplandsConfig.HillOutcropRoundAspect;
            b = MathUtils.Lerp(UplandsConfig.HillOutcropRoundMinHalfHeight, UplandsConfig.HillOutcropRoundMaxHalfHeight,
                SplitMix64.Unit(hash, 8));
            rise = UplandsConfig.HillOutcropRoundMinRise + (int)(SplitMix64.Unit(hash, 9)
                * (UplandsConfig.HillOutcropRoundMaxRise - UplandsConfig.HillOutcropRoundMinRise + 1));
            return;
        }

        a = MathUtils.Lerp(UplandsConfig.HillOutcropRibMinLength, UplandsConfig.HillOutcropRibMaxLength,
            SplitMix64.Unit(hash, 6));
        b = MathUtils.Lerp(UplandsConfig.HillOutcropRibMinWidth, UplandsConfig.HillOutcropRibMaxWidth,
            SplitMix64.Unit(hash, 7));
        c = MathUtils.Lerp(UplandsConfig.HillOutcropRibMinThickness, UplandsConfig.HillOutcropRibMaxThickness,
            SplitMix64.Unit(hash, 8));
        rise = UplandsConfig.HillOutcropRibMinRise + (int)(SplitMix64.Unit(hash, 9)
            * (UplandsConfig.HillOutcropRibMaxRise - UplandsConfig.HillOutcropRibMinRise + 1));

        // Lean the upright plate a little round its length axis, then pitch its length up inside the leaned plane
        var lean = (SplitMix64.Unit(hash, 10) * 2f - 1f) * UplandsConfig.HillOutcropRibMaxLean * (MathF.PI / 180f);
        var pitch = MathUtils.Lerp(UplandsConfig.HillOutcropRibMinPitch, UplandsConfig.HillOutcropRibMaxPitch,
            SplitMix64.Unit(hash, 11)) * (MathF.PI / 180f);
        var up = MathF.Cos(lean) * Vector3.UnitY + MathF.Sin(lean) * side;
        n = -MathF.Sin(lean) * Vector3.UnitY + MathF.Cos(lean) * side;
        l = MathF.Cos(pitch) * along + MathF.Sin(pitch) * up;
        w = -MathF.Sin(pitch) * along + MathF.Cos(pitch) * up;
    }

    private static ulong CellHash(int x, int y, int z) =>
        SplitMix64.Mix(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ CellSalt) + (ulong)(uint)y * 0x9E3779B97F4A7C15UL);

    private static float Sq(float v) => v * v;
}
