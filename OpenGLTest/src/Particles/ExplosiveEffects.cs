using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Entities;
using VoxelEngine.Juice;
using VoxelEngine.Simulation.Explosives;

namespace VoxelEngine.Particles;

/// <summary>
/// What explosives look, sound and feel like. A blast (<see cref="Show"/>) booms, throws smoke, flame and sparks and
/// shakes the local camera, all by its radius; a lit fuse sheds sparks and smoke where it burns, and one of a block hisses
/// (<see cref="UpdateFuses"/>).
/// Singleplayer and a client show them; a headless server queues its blasts instead (<see cref="Pending"/>), which
/// <see cref="Networking.BlastCodec"/> sends to the players near enough to feel them. The blocks a blast breaks fall
/// apart on their own (<see cref="Crumble.BlockCrumbles"/>). Main thread only.
/// </summary>
internal sealed class ExplosiveEffects(World world, FireParticleSystem fire, BlockDebrisSystem debris, bool serverMode)
{
    private static readonly Vector3 SparkColor = new(1f, 0.62f, 0.2f);

    private readonly List<Blast> _pending = [];
    private readonly Random _random = new();
    private float _sparkDebt;
    private float _smokeDebt;

    /// <summary>The blasts since the last <see cref="ClearPending"/>; always empty off a server.</summary>
    public IReadOnlyList<Blast> Pending => _pending;

    /// <summary>Forgets the queued blasts once the server has sent them.</summary>
    public void ClearPending() => _pending.Clear();

    /// <summary>How far away a blast of <paramref name="radius"/> is still felt, heard and seen, in blocks.</summary>
    public static float ReachOf(float radius) =>
        MathF.Max(AudioConfig.SfxRangeBlocks, radius * ExplosionConfig.ReachPerRadius);

    /// <summary>Shows a blast to the local player, or queues it on a server.</summary>
    public void Show(in Blast blast)
    {
        if (serverMode)
        {
            if (_pending.Count < NetworkConfig.NetBlastsPerBroadcast) _pending.Add(blast);
            return;
        }

        var distance = Vector3.Distance(world.Camera.Position, blast.Center);
        var reach = ReachOf(blast.Radius);
        if (distance >= reach) return;
        world.Sounds.PlayAt(SfxLibrary.ExplosionGroup, blast.Center, volume: MathF.Min(1f, MathF.Sqrt(blast.Size)),
            pitch: Math.Clamp(MathF.Pow(blast.Size, ExplosionConfig.PitchPower), ExplosionConfig.PitchMin, ExplosionConfig.PitchMax),
            range: reach);
        world.Camera.AddShake(ShakeFalloff.Trauma(ExplosionConfig.ShakeStrength * MathF.Min(1f, blast.Size), blast.Radius,
            reach, distance));
        BurstFrom(blast);
    }

    // Flame at the heart of it, smoke through the rest and sparks out past it, more of each the larger it is
    private void BurstFrom(in Blast blast)
    {
        var puffs = Math.Clamp((int)(ExplosionConfig.SmokePuffs * blast.Size), 6, ExplosionConfig.MaxSmokePuffs);
        var scale = ExplosionConfig.SmokeScale * MathF.Sqrt(blast.Size);
        for (var i = 0; i < puffs; i++)
        {
            fire.Puff(blast.Center + Scatter(blast.Radius * 0.6f), 1, 0.4f, FireParticleKind.Smoke, _random, scale);
            fire.Puff(blast.Center + Scatter(blast.Radius * 0.35f), 1, 0.4f, FireParticleKind.Flame, _random, scale);
        }
        debris.Spark(blast.Center, SparkColor, blast.Radius * 0.4f,
            Math.Clamp((int)(ExplosionConfig.Sparks * blast.Size), 8, ExplosionConfig.MaxSparks),
            ExplosionConfig.SparkSpeed * MathF.Sqrt(blast.Size), ExplosionConfig.SparkSize);
    }

    private Vector3 Scatter(float reach) =>
        new Vector3(_random.NextSingle() - 0.5f, _random.NextSingle() - 0.5f, _random.NextSingle() - 0.5f) * (2f * reach);

    /// <summary>The sparks and smoke the lit fuses near the eye shed this frame, and the hiss of the burning blocks.</summary>
    public void UpdateFuses(float deltaTime, ExplosionManager explosions)
    {
        if (serverMode) return;
        _sparkDebt = MathF.Min(1f, _sparkDebt) + ExplosionConfig.FuseSparksPerSecond * deltaTime;
        _smokeDebt = MathF.Min(1f, _smokeDebt) + ExplosionConfig.FuseSmokePerSecond * deltaTime;
        var sparks = (int)_sparkDebt;
        var smoke = (int)_smokeDebt;
        _sparkDebt -= sparks;
        _smokeDebt -= smoke;
        foreach (var stick in explosions.Sticks) Shed(stick.Spark, sparks, smoke);
        foreach (var block in explosions.Primed)
        {
            var spark = block.Spark;
            Shed(spark, sparks, smoke);
            world.Sounds.Hold(SfxLibrary.FuseHissGroup, spark, range: ExplosionConfig.PrimedHissRangeBlocks);
        }
    }

    private void Shed(Vector3 spark, int sparks, int smoke)
    {
        const float reach = ParticleConfig.FireParticleRadius * ParticleConfig.FireParticleRadius;
        if (Vector3.DistanceSquared(spark, world.Camera.RenderEye) > reach) return;
        fire.Puff(spark, sparks, 0.05f, FireParticleKind.Ember, _random, ExplosionConfig.FuseSparkScale);
        fire.Puff(spark, smoke, 0.05f, FireParticleKind.Smoke, _random, ExplosionConfig.FuseSmokeScale);
    }
}
