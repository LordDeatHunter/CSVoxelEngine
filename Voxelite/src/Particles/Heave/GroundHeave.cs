using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Particles.Heave;

/// <summary>
/// The bosses' blows made visible on the ground (cosmetic: singleplayer and a client, never a server): the
/// surface blocks around where the club struck pop up out of the ground and settle back, in a ring that ripples outward
/// from the Skeleton King's strike, highest near it (<see cref="Raise"/>); a garden boss's shockwave runs out through the
/// floor with its crest where it strikes (<see cref="StartWave"/>); a block rise's burst throws one column up high
/// (<see cref="Spike"/>); a mound runs along over a sandworm's head (<see cref="Swell"/>); and the ground an attack is winding up to hit shivers, harder until the blow lands
/// (<see cref="Tremble"/>). A copy of each block is drawn raised over the real one, which never changes: no cell, body,
/// save or wire ever sees the heave (<see cref="LiftOf"/>, drawn by <c>ObjectPasses.RenderGroundHeave</c>). Tuning in
/// <see cref="JuiceConfig"/> (<c>SlamHeave*</c>, <c>RiseSpike*</c>, <c>Telegraph*</c>, <c>GardenWave*</c>). Main thread only.
/// </summary>
public sealed class GroundHeave
{
    private readonly List<HeavedBlock> _blocks = [];
    private readonly Predicate<HeavedBlock> _hasSettled;
    private float _clock;

    public GroundHeave() =>
        _hasSettled = block => block.Wave is { } wave ? wave.IsPast(block) : _clock >= block.Start + block.Seconds;

    /// <summary>The blocks of every heave still under way; empty once each has settled.</summary>
    public IReadOnlyList<HeavedBlock> Blocks => _blocks;

    /// <summary>
    /// Heaves the ground round <paramref name="impact"/> (the club's strike, at the feet's level): every column within
    /// <see cref="JuiceConfig.SlamHeaveRadiusBlocks"/> whose ground (found from that level down
    /// <see cref="JuiceConfig.SlamHeaveSearchDepth"/> cells) is a full cube with no full cube over it rises, starting
    /// later the farther it stands (<see cref="JuiceConfig.SlamHeaveWaveSpeed"/>) and rising less. A column of anything
    /// else (a plant, a slab, a wall face, an unloaded cell) stays still.
    /// </summary>
    public void Raise(ChunkManager chunks, Vector3 impact)
    {
        const float radius = JuiceConfig.SlamHeaveRadiusBlocks;
        var reach = (int)MathF.Ceiling(radius);
        var cx = (int)MathF.Floor(impact.X);
        var cz = (int)MathF.Floor(impact.Z);
        var level = (int)MathF.Floor(impact.Y);
        for (var x = cx - reach; x <= cx + reach; x++)
        for (var z = cz - reach; z <= cz + reach; z++)
        {
            var dx = x + 0.5f - impact.X;
            var dz = z + 0.5f - impact.Z;
            var distance = MathF.Sqrt(dx * dx + dz * dz);
            if (distance > radius || !TryFindGround(chunks, x, z, level, out var y, out var id)) continue;

            var nearness = 1f - distance / radius;
            var center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
            _blocks.Add(new HeavedBlock(center, id, BlockDebrisSystem.TintAt(center, id, chunks.ColumnSource),
                _clock + distance / JuiceConfig.SlamHeaveWaveSpeed,
                JuiceConfig.SlamHeaveHeight * (JuiceConfig.SlamHeaveEdgeShare + (1f - JuiceConfig.SlamHeaveEdgeShare) * nearness),
                JuiceConfig.SlamHeaveSeconds));
        }
    }

    /// <summary>A block rise bursting at <paramref name="point"/>: the ground column there (found like
    /// <see cref="Raise"/>'s) shoots up <see cref="JuiceConfig.RiseSpikeHeight"/> and sinks back over
    /// <see cref="JuiceConfig.RiseSpikeSeconds"/>. Nothing for a column with no ground.</summary>
    public void Spike(ChunkManager chunks, Vector3 point)
    {
        var x = (int)MathF.Floor(point.X);
        var z = (int)MathF.Floor(point.Z);
        if (!TryFindGround(chunks, x, z, (int)MathF.Floor(point.Y), out var y, out var id)) return;
        var center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
        _blocks.Add(new HeavedBlock(center, id, BlockDebrisSystem.TintAt(center, id, chunks.ColumnSource), _clock,
            JuiceConfig.RiseSpikeHeight, JuiceConfig.RiseSpikeSeconds));
    }

    /// <summary>Something passes under <paramref name="at"/>: the ground columns within <paramref name="radius"/> (found like
    /// <see cref="Raise"/>'s) swell up to <paramref name="height"/>, less toward the rim, and settle over
    /// <paramref name="seconds"/>. Called every frame along its way it makes one running mound: a column already up is left
    /// alone unless it now rises higher.</summary>
    public void Swell(ChunkManager chunks, Vector3 at, float radius, float height, float seconds)
    {
        for (var x = MathUtils.FloorToInt(at.X - radius); x <= MathUtils.FloorToInt(at.X + radius); x++)
        for (var z = MathUtils.FloorToInt(at.Z - radius); z <= MathUtils.FloorToInt(at.Z + radius); z++)
        {
            var distance = Vector2.Distance(new Vector2(x + 0.5f, z + 0.5f), new Vector2(at.X, at.Z));
            if (distance > radius) continue;
            var rise = height * (1f - 0.6f * distance / radius);
            // A tenth more is no higher: the crest passing over a column would start it again and again
            if (_swollen.TryGetValue((x, z), out var up) && _clock < up.Until && rise <= up.Height * 1.1f + 0.1f) continue;
            if (!TryFindGround(chunks, x, z, MathUtils.FloorToInt(at.Y), out var y, out var id)) continue;
            _swollen[(x, z)] = (_clock + seconds, rise);
            var center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
            _blocks.Add(new HeavedBlock(center, id, BlockDebrisSystem.TintAt(center, id, chunks.ColumnSource), _clock, rise, seconds));
        }
    }

    // The columns Swell raised: until when, and how high. The settled ones are forgotten past so many
    private const int SwollenKept = 256;
    private readonly Dictionary<(int, int), (float Until, float Height)> _swollen = [];

    /// <summary>
    /// An attack winding up to hit <paramref name="points"/> for <paramref name="seconds"/>: each ground column under
    /// them (once, however many points share it) shivers in place, up to <see cref="JuiceConfig.TelegraphTrembleHeight"/>
    /// and harder as the blow nears, then stops. Nothing for a column with no ground.
    /// </summary>
    public void Tremble(ChunkManager chunks, IReadOnlyList<Vector3> points, float seconds)
    {
        if (seconds <= 0f) return;
        _trembled.Clear();
        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            var x = (int)MathF.Floor(point.X);
            var z = (int)MathF.Floor(point.Z);
            if (!_trembled.Add((x, z))) continue;
            if (!TryFindGround(chunks, x, z, (int)MathF.Floor(point.Y), out var y, out var id)) continue;
            var center = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
            _blocks.Add(new HeavedBlock(center, id, BlockDebrisSystem.TintAt(center, id, chunks.ColumnSource), _clock,
                JuiceConfig.TelegraphTrembleHeight, seconds, Trembles: true));
        }
    }

    /// <summary>Starts a wave through the ground from <paramref name="origin"/> (at the feet's level) out to
    /// <paramref name="reach"/>, <paramref name="halfAngle"/> radians either side of <paramref name="yaw"/>; its caller moves the crest (<see cref="MoveWave"/>) and ends it
    /// (<see cref="GroundWave.End"/>).</summary>
    internal static GroundWave StartWave(ChunkManager chunks, Vector3 origin, float reach, float yaw = 0f,
        float halfAngle = MathF.PI) => new(chunks, origin, reach, yaw, halfAngle);

    /// <summary>Moves the crest of <paramref name="wave"/> to <paramref name="radius"/> from its origin.</summary>
    internal void MoveWave(GroundWave wave, float radius) => wave.Advance(radius, _blocks);

    // The columns one Tremble call already shook
    private readonly HashSet<(int, int)> _trembled = [];

    /// <summary>How far <paramref name="block"/> stands raised now, 0 before its start and after its seconds: a pop goes
    /// up and back down once; a tremble shivers at <see cref="JuiceConfig.TelegraphTrembleHertz"/> (each column out of
    /// step with its neighbors), growing from <see cref="JuiceConfig.TelegraphTrembleStartShare"/> of its height to all
    /// of it.</summary>
    public float LiftOf(in HeavedBlock block)
    {
        if (block.Wave is { } wave) return wave.LiftOf(block);
        var phase = (_clock - block.Start) / block.Seconds;
        if (phase is <= 0f or >= 1f) return 0f;
        if (!block.Trembles) return block.Height * MathF.Sin(MathF.PI * phase);
        var offset = (MathF.Floor(block.Center.X) * 0.37f + MathF.Floor(block.Center.Z) * 0.61f) * MathF.Tau;
        var shiver = 0.5f + 0.5f * MathF.Sin(MathF.Tau * JuiceConfig.TelegraphTrembleHertz * (_clock - block.Start) + offset);
        var grow = MathUtils.Lerp(JuiceConfig.TelegraphTrembleStartShare, 1f, phase);
        return block.Height * grow * shiver;
    }

    /// <summary>Advances every heave and drops the blocks that have settled.</summary>
    public void Update(float deltaTime)
    {
        if (_blocks.Count == 0)
        {
            _clock = 0f;
            _swollen.Clear();
            return;
        }
        _clock += deltaTime;
        _blocks.RemoveAll(_hasSettled);
        if (_swollen.Count <= SwollenKept) return;
        foreach (var (column, up) in _swollen)
            if (_clock >= up.Until) _swollen.Remove(column);
    }

    // The ground of column (x, z) at or a few cells under level: a full cube under no full cube (a wall's face is no ground)
    internal static bool TryFindGround(ChunkManager chunks, int x, int z, int level, out int y, out ushort id)
    {
        id = 0;
        for (y = level; y >= level - JuiceConfig.SlamHeaveSearchDepth; y--)
        {
            if (!chunks.TryGetCell(x, y, z, out id, out var state)) return false;
            if (!BlockType.HoldsFullFace(id, state)) continue;
            return !(chunks.TryGetCell(x, y + 1, z, out var above, out var aboveState) && BlockType.HoldsFullFace(above, aboveState));
        }
        return false;
    }
}
