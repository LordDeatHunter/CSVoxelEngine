using System;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>
/// One desert hollow: the shape of its rock, column by column (<see cref="TryColumn"/>). Every column is a band of 128 rows
/// (<see cref="FunkyColumns"/>) from <see cref="BandBase"/>, with the plain's level (<see cref="Datum"/>) at row
/// <see cref="DatumRow"/>, so the beds lie at the same height in every wall, fin, tower and cleft of it. The
/// walls all share one profile: a pale cap bed that hangs over a softer neck, then beds that stand out and back, broken by
/// upright joints; the clefts are cut last, their middle leaning and their walls bulging with the height.
/// A pure value of the seed and the site.
/// </summary>
internal sealed class DesertHollow
{
    // Farther than this from a rock's face a column is all rock or all air
    private const float FaceReach = 6f;
    // The farthest a hanging run of rock lies from rock that stands on the ground, in columns
    private const int CarrySteps = 4;
    // The band's highest row a column may fill
    private const int TopRow = 126;
    // The farthest spilled sand reaches into the basin
    private const float FanBlocks = DesertHollowConfig.MaxDepth / DesertHollowConfig.SpillSlope;
    // A range is bare rock from about this height up, over the sand and rubble at its foot
    private const float RockyFrom = 4f;
    // The share of a range's width past which it stands on the untouched land
    private const float LandShare = 0.7f;
    // This far outside the rim the plain's own plants grow again
    private const float PlainFrom = 7f;

    // A power of two past a chunk's side and its neighbors on both sides
    private const int NeighborSide = 32;
    [ThreadStatic] private static Neighbor[]? t_neighbors;

    private static readonly int[] SideX = [1, -1, 0, 0];
    private static readonly int[] SideZ = [0, 0, 1, -1];

    private readonly HollowRim _rim;
    private readonly HollowEdge _edge;
    private readonly HollowPath _way;
    private readonly HollowPath[] _clefts, _gullies;
    private readonly HollowSpot[] _pillars, _slabs, _rooms;
    private readonly float _depth;

    internal DesertHollow(int x, int z, in HollowRim rim, float radius, int datum, ulong hash, bool isRaised)
    {
        (X, Z, Datum, _rim) = (x, z, datum, rim);
        DatumRow = isRaised ? DesertHollowConfig.RangeDatumRow : DesertHollowConfig.DatumRow;
        _depth = MathUtils.Lerp(DesertHollowConfig.MinDepth, DesertHollowConfig.MaxDepth, SplitMix64.Unit(hash, 40));
        var plan = new HollowPlan(hash, rim, radius, _depth, DatumRow - DesertHollowConfig.RowsUnderClefts);
        (_way, _clefts, _gullies) = (plan.Way, plan.Clefts, plan.Gullies);
        (_pillars, _slabs, _rooms) = (plan.Pillars, plan.Slabs, plan.Rooms);
        _edge = new HollowEdge(hash, rim, _depth, isRaised ? new HollowRange(hash, plan.WayAngle) : null);
        Reach = (int)(rim.Farthest + _edge.Width) + 2;
    }

    /// <summary>The middle, and the level of the plain round it.</summary>
    internal int X { get; }
    internal int Z { get; }
    internal int Datum { get; }

    /// <summary>The farthest a changed column lies from the middle.</summary>
    internal int Reach { get; }

    /// <summary>The row of every column's band the datum lies at.</summary>
    internal int DatumRow { get; }

    /// <summary>Whether the rim is a range that stands over the plain.</summary>
    internal bool IsRaised => _edge.Range != null;

    /// <summary>The lowest row of every column's band: no cave, ore or room lies between it and the ground.</summary>
    internal int BandBase => Datum - DatumRow;

    /// <summary>The depth of the basin's floor and of the clefts' under the datum.</summary>
    internal float Depth => _depth;
    internal float CleftFloor => _clefts[0].Points[^1].Depth;

    /// <summary>Whether ground at world y <paramref name="height"/> is the floor of a cleft.</summary>
    internal bool IsCleftFloor(int height) => height <= Datum - CleftFloor + 2f;

    internal ReadOnlySpan<HollowSpot> Rooms => _rooms;

    /// <summary>The most <see cref="Reach"/> of any hollow of a nominal radius.</summary>
    internal static int ReachOf(float radius, bool isRaised) => (int)(HollowRim.FarthestOf(radius)
        + (isRaised ? HollowRange.MaxWidth : DesertHollowConfig.ApronBlocks)) + 2;

    /// <summary>Whether column (x, z) is part of the hollow, its rim's outer slope included.</summary>
    internal bool Holds(int x, int z) => _rim.Inside(x - X, z - Z) >= -_edge.Width;

    internal bool Meets(int minX, int minZ, int maxX, int maxZ) =>
        minX <= X + Reach && maxX >= X - Reach && minZ <= Z + Reach && maxZ >= Z - Reach;

    // Blocks from (x, z), inside the smooth outline by outline blocks, out to the scalloped rim. The alcoves are round and the
    // headlands between them sharp, and they only ever bite inward from the outline
    private static float InsideRim(int x, int z, float outline, out float headland)
    {
        headland = 0f;
        if (outline < -DesertHollowConfig.ApronBlocks || outline > 2f * DesertHollowConfig.ScallopBlocks) return outline;
        headland = Headland(x, z, DesertHollowConfig.ScallopSpacing);
        return outline
               - DesertHollowConfig.ScallopBlocks * headland
               - DesertHollowConfig.NotchBlocks * Headland(x, z, DesertHollowConfig.NotchSpacing);
    }

    private static float Headland(int x, int z, float spacing) =>
        0.55f - MathF.Min(0.55f, MathF.Abs(2f * ValueLattice.Sample(x, 0f, z, spacing, DesertHollowConfig.ScallopSalt) - 1f));

    /// <summary>What may grow at (x, z): <see cref="HollowGround.Cleft"/> on the floor of a cleft's room,
    /// <see cref="HollowGround.Basin"/> on the open basin, <see cref="HollowGround.Bare"/> on and close round everything else
    /// of the hollow and <see cref="HollowGround.None"/> out on the plain.</summary>
    internal HollowGround GroundAt(int x, int z)
    {
        var (dx, dz) = ((float)(x - X), (float)(z - Z));
        var outline = _rim.Inside(dx, dz);
        var inside = InsideRim(x, z, outline, out _);
        if (inside < -PlainFrom)
            return _edge.Range?.HeightAt(x, z, dx, dz, -outline) > RockyFrom ? HollowGround.Basin : HollowGround.None;
        foreach (var room in _rooms)
            if (room.DistanceTo(dx, dz) < -0.6f) return HollowGround.Cleft;
        if (inside < FaceReach || _way.TryNearest(dx, dz, 5f, out _)) return HollowGround.Bare;
        foreach (var cleft in _clefts)
            if (cleft.TryNearest(dx, dz, DesertHollowConfig.CleftReach, out _)) return HollowGround.Bare;
        foreach (var pillar in _pillars)
            if (pillar.DistanceTo(dx, dz) < 3f) return HollowGround.Bare;
        return HollowGround.Basin;
    }

    /// <summary>The rock of column (x, z), whose untouched ground stands at <paramref name="land"/>: its band's rows from
    /// <see cref="BandBase"/> and what its lowest surface wears; false off the hollow.</summary>
    internal bool TryColumn(int x, int z, int land, out UInt128 rock, out BandCover cover)
    {
        if (!TryShape(x, z, land, out rock, out cover)) return false;
        DropLooseSlabs(x, z, ref rock);
        return true;
    }

    // A run of rock hanging out of the column, a piece of the cap as a rule, stays only where rock that stands on the ground is
    // a few columns off. One reach for every run: whatever carries a run is nearer to that rock, so it stays too
    private void DropLooseSlabs(int x, int z, ref UInt128 rock)
    {
        var rows = rock;
        // The run that stands on the ground first, then every run over it
        rows &= ~Ones(GroundTop(rows) + 1);
        while (rows != UInt128.Zero)
        {
            var from = (int)UInt128.TrailingZeroCount(rows);
            var count = (int)UInt128.TrailingZeroCount(~(rows >> from));
            var slab = Ones(count) << from;
            rows &= ~slab;
            if (!IsCarried(x, z, slab, CarrySteps)) rock &= ~slab;
        }
    }

    // Whether a neighbor of (x, z) holds any of the slab's rows in rock that stands on the ground, or is carried itself by one
    // fewer steps
    private bool IsCarried(int x, int z, UInt128 slab, int steps)
    {
        Span<UInt128> onward = stackalloc UInt128[4];
        for (var side = 0; side < 4; side++)
        {
            var (nx, nz) = (x + SideX[side], z + SideZ[side]);
            var rock = NeighborRock(nx, nz);
            var shared = rock & slab;
            if (shared == UInt128.Zero) continue;
            if ((shared & Ones(GroundTop(rock) + 1)) != UInt128.Zero) return true;
            onward[side] = shared;
        }
        if (steps <= 1) return false;
        for (var side = 0; side < 4; side++)
            if (onward[side] != UInt128.Zero && IsCarried(x + SideX[side], z + SideZ[side], onward[side], steps - 1)) return true;
        return false;
    }

    // The shape of a column near the one being built, before its own loose slabs drop: asked over and over from all sides, so the
    // last ones are kept (a chunk and the few columns round it never share a slot)
    private UInt128 NeighborRock(int x, int z)
    {
        var kept = t_neighbors ??= new Neighbor[NeighborSide * NeighborSide];
        ref var slot = ref kept[(x & (NeighborSide - 1)) * NeighborSide + (z & (NeighborSide - 1))];
        if (slot.Hollow == this && slot.X == x && slot.Z == z) return slot.Rock;
        TryShape(x, z, Datum, out var rock, out _);
        slot = new Neighbor(this, x, z, rock);
        return rock;
    }

    private readonly record struct Neighbor(DesertHollow Hollow, int X, int Z, UInt128 Rock);

    private bool TryShape(int x, int z, int land, out UInt128 rock, out BandCover cover)
    {
        (rock, cover) = (UInt128.Zero, BandCover.HollowRock);
        var (dx, dz) = ((float)(x - X), (float)(z - Z));
        var outline = _rim.Inside(dx, dz);
        if (outline < -_edge.Width) return false;
        var inside = InsideRim(x, z, outline, out var headland);
        var joint = HollowJoint.At(x, z);

        // The rim's rock: the plain, evened out toward the hollow, or the range, then the wall
        var sand = ValueLattice.Sample(x, 0f, z, 11f, DesertHollowConfig.SandSalt);
        var spill = inside < FanBlocks ? _edge.SpillAt(x, z, dx, dz) : 0f;
        var isCapped = inside < FaceReach && _edge.IsCapped(x, z, spill, headland);
        var rise = inside < FaceReach ? _edge.RiseAt(x, z, dx, dz, -outline, spill, isCapped, joint) : 0f;
        // Between the feet of a range the land is its own, its ground and plants too
        if (IsRaised && rise < 0.5f && -outline >= LandShare * _edge.Width) return false;
        var plain = PlainRow(land, -outline, inside, sand, rise);
        var air = inside;
        if (inside < -FaceReach)
        {
            rock = Ones(plain + 1);
            cover = PlainCover(-inside, sand, spill, rise, isCapped);
        }
        else if (inside < FaceReach) rock = Wall(inside, -(int)MathF.Round(rise), joint, 1f, isCapped);

        // The bench, a lower ledge in places
        var feet = 2f * ValueLattice.Sample(x, 0f, z, 37f, DesertHollowConfig.FeetSalt) - 1f;
        var bench = MathF.Min(DesertHollowConfig.MaxBench, (feet - 0.12f) * 42f);
        if (bench > 2f && inside - bench < FaceReach)
        {
            var row = DesertHollowConfig.BenchDepth - MathF.Max(0f, 3f - 0.7f * MathF.Max(0f, inside - 1f));
            rock |= Wall(inside - bench, (int)row, joint, 1f, false);
            air = MathF.Min(air, inside - bench);
        }
        var talus = MathUtils.Lerp(DesertHollowConfig.MinTalus, DesertHollowConfig.MaxTalus, 0.5f - 0.9f * feet)
                    - DesertHollowConfig.TalusSlope * MathF.Max(0f, air - 1f);

        foreach (var pillar in _pillars)
        {
            var off = pillar.DistanceTo(dx, dz);
            // On the plain a fin's root is the plain itself
            if (off > FaceReach + 2f || inside < -FaceReach) continue;
            rock |= Wall(off, (int)pillar.Rows, joint, 0.45f, IsCapped(pillar));
            talus = MathF.Max(talus, DesertHollowConfig.PillarTalus - DesertHollowConfig.TalusSlope * MathF.Max(0f, off - 0.5f));
            air = MathF.Min(air, off);
        }
        if (inside < -FaceReach)
        {
            CutWay(dx, dz, plain, plain, TopRow, ref rock, ref cover);
            return true;
        }

        var ground = Ground(dx, dz, inside, air, talus, sand, joint, out var kind);
        // Sand that spills over the rim lies in a slope down to the floor, over the wall it buried
        var fan = DatumRow + (int)MathF.Round(-DesertHollowConfig.SpillDrop * _depth - DesertHollowConfig.SpillSlope * MathF.Max(0f, inside)
                                              - (1f - spill) * 1.5f * _depth);
        if (spill > 0f && fan > ground) (ground, kind) = (fan, sand > 0.7f ? BandCover.HollowRubble : BandCover.HollowSand);
        var bowl = RampBowl(dx, dz);
        ground = Math.Min(ground, bowl);
        rock |= Ones(ground + 1);
        // Sand and rubble lie on the floor, never on the rock that stands on it, unless they ran over it
        cover = GroundTop(rock) <= ground ? kind : spill > 0.6f ? BandCover.HollowSand : BandCover.HollowRock;
        CutWay(dx, dz, plain, ground, bowl, ref rock, ref cover);
        var ramp = RampRow(dx, dz);
        foreach (var cleft in _clefts) CutCleft(cleft, x, z, ground, cleft == _clefts[0] ? 0 : ramp, ref rock, ref cover);
        return true;
    }

    // The plain's row: the untouched land far out, level near the rim, a drift of sand on it here and there, and the rim's own
    // rise over it
    private int PlainRow(int land, float outside, float inside, float sand, float rise)
    {
        var share = MathUtils.SmoothStep(DesertHollowConfig.LevelBlocks, IsRaised ? LandShare * _edge.Width : DesertHollowConfig.ApronBlocks,
            outside);
        var drift = !IsRaised && sand > 0.62f && inside < -FaceReach ? 1f : 0f;
        return Math.Clamp(DatumRow + (int)MathF.Round(MathUtils.Lerp(drift, land - Datum, share) + rise), 1, TopRow);
    }

    // What the ground outside the rim wears: sand up to the bare rock of the edge, a range's rock down to its foot
    private BandCover PlainCover(float outside, float sand, float spill, float rise, bool isCapped)
    {
        if (IsRaised)
            return rise < RockyFrom + 6f * sand - 3f ? BandCover.HollowSand
                : rise < 14f && sand > 0.6f ? BandCover.HollowRubble : BandCover.HollowRock;
        return spill > 0.5f || outside > (isCapped ? 7f : 3f) + 7f * sand ? BandCover.HollowSand : BandCover.HollowRock;
    }

    private static bool IsCapped(in HollowSpot pillar) =>
        pillar.Rows < DesertHollowConfig.CapRows + DesertHollowConfig.NeckRows;

    /// <summary>Whether rock at (x, z) as high as the rim wears the pale cap.</summary>
    internal bool WearsCap(int x, int z)
    {
        var (dx, dz) = ((float)(x - X), (float)(z - Z));
        foreach (var pillar in _pillars)
            if (IsCapped(pillar) && pillar.DistanceTo(dx, dz) < DesertHollowConfig.MaxCapOverhang + 1f) return true;
        var inside = InsideRim(x, z, _rim.Inside(dx, dz), out var headland);
        return inside is < FaceReach and > -DesertHollowConfig.ApronBlocks
               && _edge.IsCapped(x, z, _edge.SpillAt(x, z, dx, dz), headland);
    }

    // The rows of a rock whose face lies off blocks away (negative inside), its top drop rows under the datum
    private UInt128 Wall(float off, int drop, in HollowJoint joint, float roughness, bool isCapped)
    {
        if (off > FaceReach) return UInt128.Zero;
        off += (SplitMix64.Unit(joint.Block, 2) - 0.5f) * DesertHollowConfig.BlockRelief * roughness;
        if (joint.IsGap) off += DesertHollowConfig.JointCut * roughness;
        var overhang = SplitMix64.Unit(joint.Block, 3) < DesertHollowConfig.LostCapShare ? -1.5f
            : MathUtils.Lerp(DesertHollowConfig.MinCapOverhang, DesertHollowConfig.MaxCapOverhang, SplitMix64.Unit(joint.Block, 4));
        var rows = UInt128.Zero;
        for (var under = Math.Max(0, DatumRow - drop - TopRow); under <= DatumRow - drop; under++)
        {
            float face;
            if (isCapped && under < DesertHollowConfig.CapRows)
                // The slabs' upper edges are worn round, and a joint parts them on top
                face = under > 0 ? overhang : joint.IsGap ? -5f : overhang - 1.1f;
            else if (isCapped && under < DesertHollowConfig.CapRows + DesertHollowConfig.NeckRows) face = -DesertHollowConfig.NeckCut;
            else
            {
                face = BedFace(drop + under) + DesertHollowConfig.Batter * under - DesertHollowConfig.NeckCut;
                if (under == 0) face -= 1f;
            }
            if (off < face) rows |= UInt128.One << (DatumRow - drop - under);
        }
        return rows;
    }

    // How far the bed at a depth under the datum stands out: the same all round the hollow
    private static float BedFace(int depth) => DesertHollowConfig.BedRelief
        * SplitMix64.Unit(SplitMix64.Hash(depth * 2 / 5, 0, DesertHollowConfig.BedSalt), 0);

    // The basin's floor: rubble at the feet of the rocks, gullies between them, slabs fallen off the caps
    private int Ground(float dx, float dz, float inside, float air, float talus, float sand, in HollowJoint joint,
        out BandCover kind)
    {
        var floor = -_depth + DesertHollowConfig.FloorDish * (1f - MathUtils.SmoothStep(0f, 34f, inside))
                    + 1.6f * (sand - 0.5f);
        kind = talus > 0.6f ? BandCover.HollowRubble : sand > 0.52f ? BandCover.HollowSand : BandCover.HollowRock;
        floor += MathF.Max(0f, talus);
        if (air > 2f)
            foreach (var gully in _gullies)
            {
                if (!gully.TryNearest(dx, dz, 4f, out var at)) continue;
                var cut = 2.4f - 0.75f * MathF.Abs(at.Side);
                // It runs out before the cleft's ramp, which starts at the floor
                cut *= MathUtils.SmoothStep(0f, 12f, gully.Length - at.Along) * MathUtils.SmoothStep(0f, 8f, at.Along);
                if (cut <= 0f) continue;
                floor -= cut;
                if (cut > 1.2f) kind = BandCover.HollowSand;
            }
        foreach (var slab in _slabs)
            if (slab.DistanceTo(dx, dz) < 0.35f * (SplitMix64.Unit(joint.Block, 5) - 0.5f))
            {
                floor += slab.Rows;
                kind = BandCover.HollowSlab;
                break;
            }
        return DatumRow + (int)MathF.Round(floor);
    }

    // The highest loose ground may lie at (dx, dz): round the head of the clefts' ramp it slopes down to the basin's floor, where
    // the ramp starts, so neither the walls' rubble nor the way's leaves a step too high to climb
    private int RampBowl(float dx, float dz)
    {
        var head = _clefts[0].Points[0];
        var distance = MathF.Sqrt((dx - head.X) * (dx - head.X) + (dz - head.Z) * (dz - head.Z));
        return Math.Min(TopRow, DatumRow - (int)MathF.Round(_depth)
                                + (int)(DesertHollowConfig.RampBowlSlope * MathF.Max(0f, distance - DesertHollowConfig.RampHalf)));
    }

    // The way out: a notch through the rim and a fan of rubble under it, one step at a time from the plain to the basin
    private void CutWay(float dx, float dz, int plain, int ground, int highest, ref UInt128 rock, ref BandCover cover)
    {
        if (!_way.TryNearest(dx, dz, 26f, out var at)) return;
        var side = MathF.Max(0f, MathF.Abs(at.Side) - at.Half);
        // Both ends run out level with what they lead to
        var row = MathUtils.Lerp(plain, DatumRow - at.Depth, MathUtils.SmoothStep(0f, 9f, at.Along));
        if (at.Along > 6f)
            row = MathUtils.Lerp(ground, row, MathUtils.SmoothStep(0f, 9f, _way.Length - at.Along));
        var fan = (int)MathF.Round(row - 0.85f * side);
        // Where it runs by the ramp's head only its sides give way, the walk on it does not
        if (fan > highest) fan = Math.Max(highest, (int)MathF.Round(row - 2.4f * side));
        if (fan > ground)
        {
            rock |= Ones(fan + 1);
            cover = BandCover.HollowRubble;
        }
        var open = (int)MathF.Round(row + 2.4f * side);
        if (open >= TopRow || side > 12f) return;
        if (FunkyColumns.TopOf(0, rock) <= open) return;
        rock &= Ones(open + 1);
        cover = side <= 0f ? BandCover.HollowRubble : BandCover.HollowRock;
    }

    // The row of the main cleft's ramp at (dx, dz), which no other cleft may cut away, or 0 off the ramp
    private int RampRow(float dx, float dz) =>
        _clefts[0].TryNearest(dx, dz, DesertHollowConfig.RampHalf, out var at) && at.Depth < CleftFloor - 0.5f
            ? DatumRow - (int)MathF.Round(at.Depth) : 0;

    private void CutCleft(HollowPath cleft, int x, int z, int ground, int keep, ref UInt128 rock, ref BandCover cover)
    {
        if (!cleft.TryNearest(x - X, z - Z, DesertHollowConfig.CleftReach, out var at) || at.Half <= 0.4f) return;
        var floor = Math.Min(ground, DatumRow - (int)MathF.Round(at.Depth));
        var height = ground - floor;
        if (height <= 0) return;
        // A shallow stretch of the ramp is a plain gully: nothing leans or bulges over it
        var deep = MathUtils.SmoothStep(8f, 26f, height);
        var steady = 1f - 0.6f * MathUtils.SmoothStep(DesertHollowConfig.SlitTopHalf, DesertHollowConfig.RoomTopHalf, at.TopHalf);
        for (var up = 1; up <= height; up++)
        {
            var y = Datum - DatumRow + floor + up;
            var share = up / (float)height;
            var half = share < 0.3f ? at.Half * (1f + 0.5f * share)
                : MathUtils.Lerp(1.15f * at.Half, at.TopHalf, MathUtils.SmoothStep(0.3f, 0.82f, share));
            half += 0.9f * MathUtils.SmoothStep(0.86f, 1f, share);
            // The lowest rows keep the floor's width, so there is always room to walk
            var free = deep * MathUtils.SmoothStep(2f, 8f, up);
            var side = at.Side;
            if (free > 0f)
            {
                var flute = 2f * ValueLattice.Sample(x, y * (DesertHollowConfig.FluteSpacing / DesertHollowConfig.FluteRows), z,
                    DesertHollowConfig.FluteSpacing, DesertHollowConfig.FluteSalt) - 1f;
                var lean = 2f * ValueLattice.Sample(x, y * (DesertHollowConfig.LeanSpacing / DesertHollowConfig.LeanRows), z,
                    DesertHollowConfig.LeanSpacing, DesertHollowConfig.LeanSalt) - 1f;
                half += free * DesertHollowConfig.FluteBlocks * flute * (0.4f + 0.6f * steady);
                side -= free * DesertHollowConfig.LeanBlocks * lean * steady;
            }
            if (MathF.Abs(side) < half && floor + up > keep) rock &= ~(UInt128.One << (floor + up));
        }
        var top = GroundTop(rock);
        if (top <= floor) cover = BandCover.HollowSand;
        // A ledge of the wall is bare
        else if (top < ground) cover = BandCover.HollowRock;
    }

    // The top row of the rock that stands on the ground, under anything that hangs over it
    private static int GroundTop(UInt128 rock) => (int)UInt128.TrailingZeroCount(~rock) - 1;

    private static UInt128 Ones(int rows) => rows >= 128 ? UInt128.MaxValue : (UInt128.One << rows) - UInt128.One;
}
