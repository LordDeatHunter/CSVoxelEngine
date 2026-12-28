using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Simulation.Fire;

namespace VoxelEngine.Particles;

/// <summary>
/// What the blocks on fire throw into the air and onto the world around them, read from the burning set alone so a
/// client's mirror shows the same: embers and smoke off the burning cells near the eye (a fixed budget a second,
/// shared out among however many burn), a last collapse into sparks, ash and smoke where a block burnt through, steam
/// where one was doused, and a few warm, flickering point lights, one for each cluster of burning cells nearest the
/// eye (<see cref="AppendLights"/>), which crackle too. Cosmetic only; main thread.
/// </summary>
internal sealed class BlockFireEffects(FireParticleSystem fire, BlockFireManager fires, WorldSounds sounds)
{
    private readonly List<Vector3> _near = [];
    private readonly List<(float DistanceSquared, Vector3 Cell)> _lit = [];
    private readonly List<Vector3> _lights = [];
    private readonly List<(Vector3 Cell, FireEnd End, bool Spark)> _ends = [];
    private int _seenVersion = -1;
    private Vector3 _seenEye;
    private float _emberDebt;
    private float _smokeDebt;

    /// <summary>
    /// How many particles a second <paramref name="cells"/> burning cells in reach get at <paramref name="perCell"/>
    /// each: theirs, until all of them together would pass <see cref="FireConfig.MaxParticlesPerSecond"/>.
    /// </summary>
    public static float Rate(int cells, float perCell) => MathF.Min(cells * perCell, FireConfig.MaxParticlesPerSecond);

    /// <summary>One frame: the embers and smoke of the cells near <paramref name="eye"/> and the ends since the last.</summary>
    public void Update(float deltaTime, Vector3 eye)
    {
        fires.TakeEnds(_ends);
        const float reach = ParticleConfig.FireParticleRadius * ParticleConfig.FireParticleRadius;
        foreach (var (cell, end, spark) in _ends)
        {
            var center = cell + new Vector3(0.5f);
            if (spark || Vector3.DistanceSquared(center, eye) > reach) continue;
            switch (end)
            {
                case FireEnd.Burnt:
                    fire.Puff(center, 7, 0.8f, FireParticleKind.Ember);
                    fire.Puff(center, 4, 0.8f, FireParticleKind.Ash);
                    fire.Puff(center, 2, 0.6f);
                    break;
                case FireEnd.Doused:
                    fire.Puff(center + Vector3.UnitY * 0.5f, 3, 0.7f, FireParticleKind.Steam);
                    break;
                default:
                    fire.Puff(center + Vector3.UnitY * 0.5f, 1, 0.5f);
                    break;
            }
        }
        if (fires.Count == 0 || deltaTime <= 0f) return;

        Gather(eye);
        foreach (var cell in _lights)
            sounds.Hold(SfxLibrary.FireCrackleGroup, cell + new Vector3(0.5f), AudioConfig.FireCrackleVolume,
                AudioConfig.FireCrackleRangeBlocks);
        if (_near.Count == 0) return;
        _emberDebt += Rate(_near.Count, FireConfig.EmbersPerCellSecond) * deltaTime;
        _smokeDebt += Rate(_near.Count, FireConfig.SmokePerCellSecond) * deltaTime;
        for (; _emberDebt >= 1f; _emberDebt -= 1f)
            fire.Puff(Pick() + new Vector3(0.5f, 0.9f, 0.5f), 1, 0.9f, FireParticleKind.Ember);
        for (; _smokeDebt >= 1f; _smokeDebt -= 1f)
            fire.Puff(Pick() + new Vector3(0.5f, 1.5f, 0.5f), 1, 0.7f);
    }

    /// <summary>Adds a warm light over each of the at most <see cref="FireConfig.MaxLights"/> clusters of burning
    /// cells nearest the eye last gathered (cells within <see cref="FireConfig.LightClusterBlocks"/> share one).</summary>
    public void AppendLights(List<FireLight> into)
    {
        if (fires.Count == 0) return;
        foreach (var cell in _lights) into.Add(FireLight.Warm(cell));
    }

    private Vector3 Pick() => _near[Random.Shared.Next(_near.Count)];

    // The burning blocks within the particles' reach, and the light clusters among them, redone when the set changed
    // or the eye moved on
    private void Gather(Vector3 eye)
    {
        if (_seenVersion == fires.Version && Vector3.DistanceSquared(eye, _seenEye) < 9f) return;
        _seenVersion = fires.Version;
        _seenEye = eye;
        _near.Clear();
        _lit.Clear();
        _lights.Clear();
        const float reach = ParticleConfig.FireParticleRadius * ParticleConfig.FireParticleRadius;
        foreach (var (key, cell) in fires.Cells)
        {
            CellKey.Unpack(key, out var x, out var y, out var z);
            var at = new Vector3(x, y, z);
            var distance = Vector3.DistanceSquared(at + new Vector3(0.5f), eye);
            if (distance > FireConfig.DrawDistance * FireConfig.DrawDistance) continue;
            _lit.Add((distance, at));
            if (!cell.IsSpark && distance <= reach) _near.Add(at);
        }
        _lit.Sort(static (a, b) => a.DistanceSquared.CompareTo(b.DistanceSquared));
        const float cluster = FireConfig.LightClusterBlocks * FireConfig.LightClusterBlocks;
        foreach (var (_, cell) in _lit)
        {
            if (_lights.Count >= FireConfig.MaxLights) break;
            var taken = false;
            foreach (var light in _lights) taken |= Vector3.DistanceSquared(light, cell) < cluster;
            if (!taken) _lights.Add(cell);
        }
    }
}
