using System;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>
/// What a desert hollow's rim is like from place to place: how far it stands over or under the plain, where a pale cap is
/// left on it, where sand spills over it into the basin and the side that opens out into the desert, if one does. A raised rim
/// (<see cref="HollowRange"/>) has no caps and no spills. A pure value of the seed and the site.
/// </summary>
internal sealed class HollowEdge
{
    private readonly float _depth, _tilt, _tiltCos, _tiltSin, _openCos, _openSin;
    private readonly bool _isOpen;
    private readonly HollowRim _rim;

    internal HollowEdge(ulong hash, in HollowRim rim, float depth, HollowRange? range)
    {
        (_rim, _depth, Range) = (rim, depth, range);
        _tilt = MathUtils.Lerp(DesertHollowConfig.MinTilt, DesertHollowConfig.MaxTilt, SplitMix64.Unit(hash, 41));
        (_tiltSin, _tiltCos) = MathF.SinCos(SplitMix64.Unit(hash, 42) * MathF.Tau);
        // A long side opens, never an end, where the clefts come close
        _isOpen = range == null && SplitMix64.Unit(hash, 43) < DesertHollowConfig.OpenSideChance;
        (_openSin, _openCos) = MathF.SinCos(rim.Heading + (SplitMix64.Unit(hash, 44) < 0.5f ? 0.5f : -0.5f) * MathF.PI
                                            + 0.6f * (SplitMix64.Unit(hash, 45) - 0.5f));
    }

    /// <summary>The raised rim, or null where the rim lies level with the plain.</summary>
    internal HollowRange? Range { get; }

    /// <summary>Blocks from the outline to where the land is its own again.</summary>
    internal float Width => MathF.Max(DesertHollowConfig.ApronBlocks, Range?.Width ?? 0f);

    /// <summary>How far sand has buried the rim's wall near (x, z): 0 a clean wall, 1 a slope of sand and no wall.</summary>
    internal float SpillAt(int x, int z, float dx, float dz)
    {
        if (Range != null) return 0f;
        var spill = MathUtils.SmoothStep(DesertHollowConfig.SpillFrom, DesertHollowConfig.SpillFrom + 0.2f,
            ValueLattice.Sample(x, 0f, z, DesertHollowConfig.SpillSpacing, DesertHollowConfig.SpillSalt));
        if (!_isOpen) return spill;
        var distance = MathF.Max(1f, MathF.Sqrt(dx * dx + dz * dz));
        var toward = (dx * _openCos + dz * _openSin) / distance;
        return MathF.Max(spill, MathUtils.SmoothStep(0.72f, 0.92f, toward));
    }

    /// <summary>Whether the pale cap is left on the rim at (x, z): mostly on its noses, in patches with wide gaps.</summary>
    internal bool IsCapped(int x, int z, float spill, float headland)
    {
        if (Range != null || spill > 0.15f) return false;
        return ValueLattice.Sample(x, 0f, z, DesertHollowConfig.CapSpacing, DesertHollowConfig.CapSalt)
               + DesertHollowConfig.NoseCaps * headland > DesertHollowConfig.CapFrom;
    }

    /// <summary>Rows the rock's top at (x, z) stands over the plain's level, <paramref name="outside"/> blocks out from the
    /// outline: under it where the rim is low, worn or buried.</summary>
    internal float RiseAt(int x, int z, float dx, float dz, float outside, float spill, bool isCapped, in HollowJoint joint)
    {
        if (Range != null) return Range.HeightAt(x, z, dx, dz, outside);
        var near = 1f - MathUtils.SmoothStep(DesertHollowConfig.LevelBlocks, DesertHollowConfig.ApronBlocks, outside);
        if (near <= 0f) return 0f;
        var reach = MathF.Max(1f, _rim.Farthest);
        var rise = _tilt * Math.Clamp(1.3f * (dx * _tiltCos + dz * _tiltSin) / reach, -1f, 1f) * near
                   - DesertHollowConfig.SpillDrop * _depth * spill * near;
        if (isCapped || spill > 0.5f) return rise;
        // Without its cap the rock wears down into uneven blocks
        var worn = DesertHollowConfig.WornRows * ValueLattice.Sample(x, 0f, z, 15f, DesertHollowConfig.CapSalt ^ 1)
                   + DesertHollowConfig.WornBlocks * SplitMix64.Unit(joint.Block, 6);
        return rise - worn * (1f - MathUtils.SmoothStep(2f, 12f, outside)) * (1f - 2f * spill);
    }
}
