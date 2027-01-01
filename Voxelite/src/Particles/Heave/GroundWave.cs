using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Particles.Heave;

/// <summary>
/// A shockwave running out through the floor as the floor's own blocks: a ring of them rises and settles as the crest goes
/// by, highest exactly at the radius its caller says (<see cref="Advance"/>), so whoever draws a blow with it shows where
/// that blow strikes. It spreads from block to block over open ground, round pillars but not through them, and stops at a
/// wall. One with a direction keeps to its sector. It hands each block it comes to over to its <see cref="GroundHeave"/> once and takes it back behind the crest, so
/// only the ring's own blocks are ever held. Cosmetic: no cell changes. Main thread only.
/// </summary>
public sealed class GroundWave
{
    private enum Column : byte { Unseen, Waiting, Reached, Shut }

    // How far behind the crest's trailing foot a block is still kept: a client's crest can be set back a little
    private const float KeepBehind = 0.5f;

    private readonly ChunkManager _chunks;
    private readonly Vector3 _origin;
    private readonly Vector2 _forward;
    private readonly float _halfAngle;
    private readonly int _west;
    private readonly int _north;
    private readonly int _side;
    private readonly Column[] _columns;
    private readonly List<HeavedBlock> _waiting = [];
    private float _seen;
    private float _radius;
    private bool _started;

    /// <param name="origin">Where it starts, at the level of the feet that stand there.</param>
    /// <param name="reach">How far it runs, in blocks.</param>
    /// <param name="yaw">The ground-plane angle (atan2 of z over x) its sector is centered on.</param>
    /// <param name="halfAngle">The sector's half angle in radians, pi for a whole ring.</param>
    internal GroundWave(ChunkManager chunks, Vector3 origin, float reach, float yaw = 0f, float halfAngle = MathF.PI)
    {
        _chunks = chunks;
        _origin = origin;
        _forward = new Vector2(MathF.Cos(yaw), MathF.Sin(yaw));
        _halfAngle = halfAngle;
        var half = (int)MathF.Ceiling(reach + JuiceConfig.GardenWaveHalfWidth) + 1;
        _west = (int)MathF.Floor(origin.X) - half;
        _north = (int)MathF.Floor(origin.Z) - half;
        _side = half * 2 + 1;
        _columns = new Column[_side * _side];
    }

    /// <summary>Whether it is over: its blocks lie still.</summary>
    internal bool Over { get; private set; }

    /// <summary>How high a block <paramref name="distance"/> from the origin stands with the crest at
    /// <paramref name="radius"/>: all of <see cref="JuiceConfig.GardenWaveHeight"/> at the crest, falling off smoothly to
    /// nothing <see cref="JuiceConfig.GardenWaveHalfWidth"/> to either side.</summary>
    public static float LiftAt(float distance, float radius)
    {
        var off = MathF.Abs(distance - radius) / JuiceConfig.GardenWaveHalfWidth;
        if (off >= 1f) return 0f;
        var rise = MathF.Cos(off * MathF.PI * 0.5f);
        return JuiceConfig.GardenWaveHeight * rise * rise;
    }

    /// <summary>How high <paramref name="block"/> of it stands now.</summary>
    internal float LiftOf(in HeavedBlock block) => Over ? 0f : LiftAt(DistanceTo(block.Center.X, block.Center.Z), _radius);

    /// <summary>Whether the crest is past <paramref name="block"/> for good.</summary>
    internal bool IsPast(in HeavedBlock block) =>
        Over || DistanceTo(block.Center.X, block.Center.Z) < _radius - JuiceConfig.GardenWaveHalfWidth - KeepBehind;

    /// <summary>Whether it has spread to the ground at a point: open floor on this side of every wall.</summary>
    internal bool HasReached(Vector3 point) => At((int)MathF.Floor(point.X), (int)MathF.Floor(point.Z)) == Column.Reached;

    /// <summary>Moves the crest to <paramref name="radius"/> and adds the blocks that begin to rise to
    /// <paramref name="blocks"/>.</summary>
    internal void Advance(float radius, List<HeavedBlock> blocks)
    {
        _radius = radius;
        var front = radius + JuiceConfig.GardenWaveHalfWidth;
        if (front > _seen) See(front);
        if (!_started) Start(blocks);
        Spread(blocks);
    }

    /// <summary>Ends it where it is.</summary>
    internal void End() => Over = true;

    // Looks up the ground of every column the front came over since the last frame, each once
    private void See(float front)
    {
        var reach = (int)MathF.Ceiling(front);
        var (cx, cz) = ((int)MathF.Floor(_origin.X), (int)MathF.Floor(_origin.Z));
        // The feet stand on the floor's very top, which rounding could put under it
        var level = (int)MathF.Floor(_origin.Y + 0.01f);
        for (var x = Math.Max(_west, cx - reach); x <= Math.Min(_west + _side - 1, cx + reach); x++)
        for (var z = Math.Max(_north, cz - reach); z <= Math.Min(_north + _side - 1, cz + reach); z++)
        {
            ref var column = ref _columns[IndexOf(x, z)];
            if (column != Column.Unseen || DistanceTo(x + 0.5f, z + 0.5f) > front) continue;
            if (!InSector(x + 0.5f, z + 0.5f) || !GroundHeave.TryFindGround(_chunks, x, z, level, out var y, out var id))
            {
                column = Column.Shut;
                continue;
            }
            column = Column.Waiting;
            var center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
            _waiting.Add(new HeavedBlock(center, id, BlockDebrisSystem.TintAt(center, id, _chunks.ColumnSource), 0f,
                JuiceConfig.GardenWaveHeight, 0f, Wave: this));
        }
        _seen = front;
    }

    // From the ground nearest its origin, which may itself lie in the pillar or wall that was struck
    private void Start(List<HeavedBlock> blocks)
    {
        var nearest = -1;
        for (var i = 0; i < _waiting.Count; i++)
            if (nearest < 0 || DistanceTo(_waiting[i].Center.X, _waiting[i].Center.Z)
                < DistanceTo(_waiting[nearest].Center.X, _waiting[nearest].Center.Z)) nearest = i;
        if (nearest < 0) return;
        _started = true;
        Reach(nearest, blocks);
    }

    // Over to every waiting block beside one it has reached, until there is none left
    private void Spread(List<HeavedBlock> blocks)
    {
        for (var spread = true; spread;)
        {
            spread = false;
            for (var i = _waiting.Count - 1; i >= 0; i--)
            {
                var (x, z) = ((int)MathF.Floor(_waiting[i].Center.X), (int)MathF.Floor(_waiting[i].Center.Z));
                if (At(x - 1, z) != Column.Reached && At(x + 1, z) != Column.Reached
                    && At(x, z - 1) != Column.Reached && At(x, z + 1) != Column.Reached) continue;
                Reach(i, blocks);
                spread = true;
            }
        }
    }

    private void Reach(int waiting, List<HeavedBlock> blocks)
    {
        var block = _waiting[waiting];
        _columns[IndexOf((int)MathF.Floor(block.Center.X), (int)MathF.Floor(block.Center.Z))] = Column.Reached;
        blocks.Add(block);
        _waiting[waiting] = _waiting[^1];
        _waiting.RemoveAt(_waiting.Count - 1);
    }

    private bool InSector(float x, float z) =>
        _halfAngle >= MathF.PI || Vector2.Dot(new Vector2(x - _origin.X, z - _origin.Z), _forward)
        >= MathF.Cos(_halfAngle) * DistanceTo(x, z);

    private float DistanceTo(float x, float z)
    {
        var (dx, dz) = (x - _origin.X, z - _origin.Z);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private int IndexOf(int x, int z) => (x - _west) * _side + (z - _north);

    private Column At(int x, int z) =>
        x < _west || z < _north || x >= _west + _side || z >= _north + _side ? Column.Shut : _columns[IndexOf(x, z)];
}
