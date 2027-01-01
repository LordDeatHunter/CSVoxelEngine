using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Particles.Heave;

namespace VoxelEngine.Particles.Collapse;

/// <summary>The shockwaves of the <see cref="GardenBoss"/>es (<see cref="GardenMarkKind.Shockwave"/>), shown as the ground's own
/// blocks rising along the running crest (<see cref="GroundWave"/>). Cosmetic, main thread only.</summary>
internal sealed class BossWaves(ChunkManager chunks, GroundHeave heave, FloorChips floor)
{
    // The waves it has met, each with its boss and mark; Wave is null while the ground only trembles
    private readonly List<(GardenBoss Boss, int Mark, GroundWave? Wave)> _waves = [];
    private readonly List<Vector3> _trembling = [];

    /// <summary>One frame of the wave <paramref name="mark"/> of <paramref name="boss"/>, seen from <paramref name="eye"/>: the
    /// ground trembles from when the mark is first seen, then its blocks follow the mark's own crest, throwing chips in a frame
    /// with <paramref name="dust"/>.</summary>
    internal void Run(GardenBoss boss, in GardenMark mark, Vector3 eye, bool dust)
    {
        var known = IndexOfWave(boss, mark.Id);
        if (known < 0)
        {
            // Only one that begins too far off is left out: one under way is always seen to its end
            if (Vector3.Distance(mark.Origin, eye) > JuiceConfig.SlamHeaveEffectRangeBlocks) return;
            known = _waves.Count;
            _waves.Add((boss, mark.Id, null));
            if (!mark.IsRunning) Tremble(mark);
        }
        if (!mark.IsRunning) return;

        var wave = _waves[known].Wave;
        if (wave == null)
        {
            wave = GroundHeave.StartWave(chunks, mark.Origin, mark.Outer, mark.Yaw, mark.HalfAngle);
            _waves[known] = (boss, mark.Id, wave);
        }
        heave.MoveWave(wave, mark.WaveRadius);
        if (!dust) return;
        // As thick along a sector's crest as along a whole ring's
        var chips = (int)MathF.Ceiling(JuiceConfig.GardenCrestChips * mark.HalfAngle / MathF.PI);
        for (var chip = 0; chip < chips; chip++)
        {
            var (sin, cos) = MathF.SinCos(mark.Yaw + (Random.Shared.NextSingle() * 2f - 1f) * mark.HalfAngle);
            var at = mark.Origin + new Vector3(cos, 0f, sin) * mark.WaveRadius;
            if (!wave.HasReached(at)) continue;
            // Off the top of the risen block: a small chip, and every other time a slow clod of dust
            floor.Throw(at, 1, chip % 2 == 0 ? 2.6f : 0.8f, JuiceConfig.GardenWaveHeight);
        }
    }

    private int IndexOfWave(GardenBoss boss, int mark)
    {
        for (var i = 0; i < _waves.Count; i++)
            if (_waves[i].Mark == mark && ReferenceEquals(_waves[i].Boss, boss)) return i;
        return -1;
    }

    // The first blocks a wave will run over
    private void Tremble(in GardenMark mark)
    {
        var radius = mark.Inner + JuiceConfig.GardenWaveTrembleRadius;
        var reach = (int)radius + 1;
        _trembling.Clear();
        for (var x = -reach; x <= reach; x++)
        for (var z = -reach; z <= reach; z++)
        {
            var at = mark.Origin + new Vector3(x, 0.01f, z);
            if (x * x + z * z <= radius * radius && mark.Covers(at)) _trembling.Add(at);
        }
        heave.Tremble(chunks, _trembling, mark.Left - mark.Run);
    }

    /// <summary>Lays still every wave whose mark is gone: run out, called off, or its boss no longer among
    /// <paramref name="bosses"/>.</summary>
    internal void End(IReadOnlyList<GardenBoss> bosses)
    {
        for (var i = _waves.Count - 1; i >= 0; i--)
        {
            var (boss, mark, wave) = _waves[i];
            if (IsLive(bosses, boss, mark)) continue;
            wave?.End();
            _waves.RemoveAt(i);
        }
    }

    private static bool IsLive(IReadOnlyList<GardenBoss> bosses, GardenBoss boss, int id)
    {
        var present = false;
        for (var i = 0; i < bosses.Count; i++) present |= ReferenceEquals(bosses[i], boss);
        if (!present) return false;
        for (var i = 0; i < boss.Marks.Count; i++)
            if (boss.Marks[i].Id == id) return true;
        return false;
    }
}
