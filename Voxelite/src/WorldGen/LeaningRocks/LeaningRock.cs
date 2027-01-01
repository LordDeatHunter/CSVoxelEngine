using System;
using System.Collections.Generic;
using System.Threading;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.LeaningRocks;

/// <summary>
/// One giant leaning rock (<see cref="LeaningRockSites"/>): a wedge like a shark's fin. Along its heading the back climbs
/// from the ground at the tail (<see cref="TailX"/>, <see cref="TailZ"/>) in one even ramp, never steeper than a block per
/// block, to a sharp tip <see cref="Height"/> over <see cref="BaseY"/>; a narrow level crest runs up it and the sides fall
/// steeply from the crest, so the plan is a teardrop that widens toward the front. The front leans out: its foot stands
/// <see cref="Overhang"/> behind the tip and draws back at the sides into a prow. The sides are a height per column, so they
/// step in tall vertical columns; a lattice field swells them, and in patches squares them off into flat plates.
/// <para>A pure value: every cell is a function of the fields and the world seed, so any chunk evaluates the rock the same
/// way. Every column holds one run of cells; they are worked out together on the first read, so a chip at the tip or the
/// front's edge that touches nothing is dropped. Under <see cref="BaseY"/> the rock runs straight down, so it meets any
/// ground without a gap.</para>
/// </summary>
internal sealed class LeaningRock
{
    private const int BulgeSalt = 0x4C454131; // "LEA1"
    private const int FrontSalt = 0x4C454132; // "LEA2"
    private const int PlateSalt = 0x4C454133; // "LEA3"
    private const int ColumnSalt = 0x4C454134; // "LEA4"
    private const int FluteSalt = 0x4C454136; // "LEA6"

    internal readonly float TailX, TailZ, AxisX, AxisZ, Length, Height, Overhang;
    internal readonly int BaseY;

    /// <summary>The inclusive world box of the columns the rock can cover.</summary>
    internal readonly (int MinX, int MinZ, int MaxX, int MaxZ) Box;

    // Each column of the box' lowest and highest cell (x major), lowest over highest where it has none
    private readonly Lazy<(short From, short Top)[]> _runs;

    private readonly float _crest, _leftSide, _rightSide, _sidePower, _frontPower, _prow, _bend, _bow;

    /// <summary>A rock whose middle stands at (<paramref name="x"/>, <paramref name="z"/>) heading along
    /// <paramref name="angle"/>, <paramref name="scale"/> times its rolled size, over <paramref name="baseY"/>.</summary>
    internal LeaningRock(float x, float z, float angle, float scale, int baseY, ulong hash)
    {
        float Roll(int index, float min, float max) => MathUtils.Lerp(min, max, SplitMix64.Unit(hash, index));
        BaseY = baseY;
        Height = scale * Roll(10, LeaningRockConfig.MinHeight, LeaningRockConfig.MaxHeight);
        var slope = Roll(11, LeaningRockConfig.MinSlope, LeaningRockConfig.MaxSlope);
        Length = Height / slope;
        // Bowed up, but never past the step a player walks (the bow is steepest at the tail)
        var bow = MathF.Min(LeaningRockConfig.MaxBow, (LeaningRockConfig.MaxStep / slope - 1f) / MathF.PI);
        _bow = bow * Roll(12, 0.2f, 1f);
        _crest = MathF.Sqrt(scale) * Roll(13, LeaningRockConfig.MinCrest, LeaningRockConfig.MaxCrest);
        _leftSide = Height * Roll(14, LeaningRockConfig.MinSide, LeaningRockConfig.MaxSide);
        _rightSide = Height * Roll(15, LeaningRockConfig.MinSide, LeaningRockConfig.MaxSide);
        _sidePower = Roll(16, LeaningRockConfig.MinSidePower, LeaningRockConfig.MaxSidePower);
        Overhang = Height * Roll(17, LeaningRockConfig.MinOverhang, LeaningRockConfig.MaxOverhang);
        _frontPower = Roll(18, LeaningRockConfig.MinFrontPower, LeaningRockConfig.MaxFrontPower);
        _prow = Roll(19, LeaningRockConfig.MinProw, LeaningRockConfig.MaxProw);
        _bend = Length * Roll(20, -LeaningRockConfig.MaxBend, LeaningRockConfig.MaxBend);
        (AxisZ, AxisX) = MathF.SinCos(angle);
        TailX = x - AxisX * Length * 0.5f;
        TailZ = z - AxisZ * Length * 0.5f;

        const float swells = LeaningRockConfig.SideBulge + LeaningRockConfig.FluteDepth
                             + LeaningRockConfig.PlateBlocks * 0.5f + 1f;
        var left = _crest + _leftSide + MathF.Max(0f, _bend) + swells;
        var right = _crest + _rightSide + MathF.Max(0f, -_bend) + swells;
        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        foreach (var u in (ReadOnlySpan<float>)[0f, Length])
        foreach (var v in (ReadOnlySpan<float>)[-right, left])
        {
            var cx = TailX + AxisX * u - AxisZ * v;
            var cz = TailZ + AxisZ * u + AxisX * v;
            (minX, maxX) = (MathF.Min(minX, cx), MathF.Max(maxX, cx));
            (minZ, maxZ) = (MathF.Min(minZ, cz), MathF.Max(maxZ, cz));
        }
        Box = ((int)MathF.Floor(minX), (int)MathF.Floor(minZ), (int)MathF.Ceiling(maxX), (int)MathF.Ceiling(maxZ));
        _runs = new Lazy<(short From, short Top)[]>(Carve, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>The tip's highest cell.</summary>
    internal int Top => BaseY + (int)MathF.Ceiling(Height);

    /// <summary>The wider side's reach from the crest line at the front.</summary>
    internal float HalfWidth => _crest + MathF.Max(_leftSide, _rightSide);

    /// <summary>Whether column (x, z) lies within <paramref name="margin"/> blocks of the rock's plan (its overhang
    /// included).</summary>
    internal bool IsNear(float x, float z, float margin)
    {
        Local(x, z, out var u, out var off, out var side);
        if (u < -margin || u > Length + margin) return false;
        var rise = Ramp(Math.Clamp(u + margin, 0f, Length));
        return MathF.Abs(off) <= _crest + side * MathF.Pow(rise / Height, 1f / _sidePower)
            + LeaningRockConfig.SideBulge + margin;
    }

    /// <summary>
    /// The solid cells of the rock in column (x, z) as a band mask whose bit k is the cell at <paramref name="bandBase"/>
    /// + k (<see cref="Funky.FunkyColumns"/>' layout), from the cell above the base up: one run, standing on the ground or,
    /// under the leaning front, hanging.
    /// </summary>
    internal UInt128 Bits(int x, int z, int bandBase)
    {
        if (x < Box.MinX || x > Box.MaxX || z < Box.MinZ || z > Box.MaxZ) return UInt128.Zero;
        var run = _runs.Value[(x - Box.MinX) * (Box.MaxZ - Box.MinZ + 1) + z - Box.MinZ];
        // A run that starts at the base stands on whatever ground is under it
        var from = run.From <= BaseY ? bandBase + 1 : Math.Max(run.From, bandBase + 1);
        var top = Math.Min((int)run.Top, bandBase + 127);
        return from > top ? UInt128.Zero : ((UInt128.One << (top - from + 1)) - UInt128.One) << (from - bandBase);
    }

    // Every column's run, keeping of the hanging ones only those that join a standing one side by side
    private (short From, short Top)[] Carve()
    {
        const short none = short.MaxValue;
        var depth = Box.MaxZ - Box.MinZ + 1;
        var loose = new (short From, short Top)[(Box.MaxX - Box.MinX + 1) * depth];
        var kept = new (short From, short Top)[loose.Length];
        var open = new Queue<int>();
        for (var i = 0; i < loose.Length; i++)
        {
            loose[i] = RunAt(Box.MinX + i / depth, Box.MinZ + i % depth);
            kept[i] = (none, 0);
            if (loose[i].From <= BaseY) Keep(i);
        }
        while (open.TryDequeue(out var i))
        {
            if (i >= depth) Join(i, i - depth);
            if (i + depth < loose.Length) Join(i, i + depth);
            if (i % depth > 0) Join(i, i - 1);
            if (i % depth < depth - 1) Join(i, i + 1);
        }
        return kept;

        void Keep(int i)
        {
            kept[i] = loose[i];
            loose[i] = (none, 0);
            open.Enqueue(i);
        }

        void Join(int from, int to)
        {
            if (loose[to].From <= kept[from].Top && loose[to].Top >= kept[from].From) Keep(to);
        }
    }

    // The shape's cells in a column: from the base (standing) or the lowest cell behind the leaning front, up to its top
    private (short From, short Top) RunAt(int x, int z)
    {
        var none = (short.MaxValue, (short)0);
        var px = x + 0.5f;
        var pz = z + 0.5f;
        Local(px, pz, out var u, out var off, out var side);
        if (u <= 0f || u > Length) return none;
        var top = TopAt(x, z, u, off, side);
        if (top <= BaseY) return none;
        // The front draws back at the sides
        var across = MathF.Max(0f, MathF.Abs(off) - _crest) / side;
        var reach = u + _prow * side * across * across;
        var from = BaseY;
        while (from <= top && !BehindFront(px, from, pz, reach)) from++;
        return from > BaseY && top - from + 1 < LeaningRockConfig.MinRun ? none : ((short)from, (short)top);
    }

    // The column's place in the rock: u along the heading from the tail, off across it from the (bent) crest line, and that
    // side's reach at the full height
    private void Local(float x, float z, out float u, out float off, out float side)
    {
        var dx = x - TailX;
        var dz = z - TailZ;
        u = dx * AxisX + dz * AxisZ;
        var t = u / Length;
        off = dz * AxisX - dx * AxisZ - _bend * t * t;
        side = off > 0f ? _leftSide : _rightSide;
    }

    // The crest's rise over the base at u along the heading: an even ramp with a slight bow
    private float Ramp(float u)
    {
        var t = u / Length;
        return Height * (t + _bow * MathF.Sin(MathF.PI * t));
    }

    // The highest cell of a column: the ramp on the crest, falling steeply past it, swelled, jittered and, inside a plate,
    // read at its step's own line so the face stands flat along a world axis
    private int TopAt(int x, int z, float u, float off, float side)
    {
        var across = MathF.Abs(off);
        var face = MathUtils.SmoothStep(_crest, _crest + 4f, across);
        if (face <= 0f) return BaseY + (int)MathF.Floor(Ramp(u));

        var plate = across > _crest + LeaningRockConfig.PlateBlocks
                    && ValueLattice.Sample(x, 0f, z, LeaningRockConfig.PlateSpacing, PlateSalt) > LeaningRockConfig.PlateShare;
        float px = x + 0.5f, pz = z + 0.5f;
        if (plate)
        {
            // The side looks along the heading's normal; its nearer world axis is the one the plate squares off
            if (MathF.Abs(AxisZ) > MathF.Abs(AxisX)) px = Snap(x);
            else pz = Snap(z);
            Local(px, pz, out u, out off, out side);
            across = MathF.Abs(off);
        }
        var bulge = (ValueLattice.Sample(px, 0f, pz, LeaningRockConfig.SideBulgeSpacing, BulgeSalt) - 0.5f) * 2f
                    * LeaningRockConfig.SideBulge * face;
        var jitter = plate ? 0f
            : (SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ ColumnSalt), 0) - 0.5f) * 2f
              * LeaningRockConfig.ColumnJitter * face;
        var flute = plate ? 0f : Flute(x, z) * face;
        var past = MathF.Max(0f, across - _crest + bulge + flute) / side;
        return BaseY + (int)MathF.Floor(Ramp(Math.Clamp(u, 0f, Length)) - Height * MathF.Pow(past, _sidePower) + jitter);
    }

    // Whether a cell whose place along the heading (its prow setback added) is reach lies behind the leaning front
    private bool BehindFront(float px, int y, float pz, float reach)
    {
        var under = 1f - Math.Clamp((y - BaseY) / Height, 0f, 1f);
        var front = Length - Overhang * MathF.Pow(under, _frontPower);
        if (reach <= front - LeaningRockConfig.FrontBulge) return true;
        if (reach > front + LeaningRockConfig.FrontBulge) return false;
        // Longer than wide, so the front is streaked top to bottom; the tip keeps its clean edge
        var bulge = (ValueLattice.Sample(px, y * 0.4f, pz, LeaningRockConfig.FrontBulgeSpacing, FrontSalt) - 0.5f) * 2f
                    * LeaningRockConfig.FrontBulge * MathF.Min(1f, under * 5f);
        return reach <= front + bulge;
    }

    // An upright strip's own offset: one roll per FluteBlocks along the heading's world axis, so a strip runs down the face
    private float Flute(int x, int z)
    {
        var along = MathF.Abs(AxisX) > MathF.Abs(AxisZ) ? x : z;
        var strip = (int)MathF.Floor(along / (float)LeaningRockConfig.FluteBlocks);
        return (SplitMix64.Unit(SplitMix64.Hash(strip, BaseY, WorldGenerationConfig.Seed ^ FluteSalt), 0) - 0.5f) * 2f
               * LeaningRockConfig.FluteDepth;
    }

    private static float Snap(int v) =>
        MathF.Floor(v / (float)LeaningRockConfig.PlateBlocks) * LeaningRockConfig.PlateBlocks
        + LeaningRockConfig.PlateBlocks * 0.5f;
}
