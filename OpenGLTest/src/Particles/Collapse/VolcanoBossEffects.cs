using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Juice;
using VoxelEngine.Simulation.Caves;

namespace VoxelEngine.Particles.Collapse;

/// <summary>
/// The cosmetic show of a Magma Elemental's fight, played from what the body itself reports, so the authoritative world
/// and a client's mirror show the same with no wire of its own: every mark that struck
/// (<see cref="MagmaElemental.TryTakeStruck"/>) bursts by its kind (molten sparks where fists, a sweep, a bomb or a
/// surge's front land, a column where the ring erupts) with a jolt by the camera's distance (<see cref="ShakeFalloff"/>)
/// and a sound; the moments of its clips (<see cref="MagmaElemental.TryTakeCue"/>: breaking the surface, a roar, its
/// core bursting) do likewise; while it glides under the lava its wake throws sparks along the way; and every boulder
/// (<see cref="VolcanoRockfall"/>, a projectile in the world's draw list on both sides) bursts into chips of its stone
/// where it ends, with a jolt for a camera close by. A boulder is seen to end when it leaves the draw list. Never built
/// on a headless server. Main thread only.
/// </summary>
internal sealed class VolcanoBossEffects(World world, BlockDebrisSystem debris, ChunkManager chunks,
    IReadOnlyList<ThrownProjectile> projectiles)
{
    private readonly ushort _boulderId = ContentRegistry.RequireItem(VolcanoRockfall.BoulderItem).Id;
    private List<ThrownProjectile> _falling = [];
    private List<ThrownProjectile> _stillFalling = [];
    private float _wakeDebt;

    /// <summary>One frame of the show, seen from <paramref name="eye"/>.</summary>
    internal void Update(Vector3 eye, float deltaTime)
    {
        var mobs = world.CaveMobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            if (mobs[i] is not MagmaElemental boss) continue;
            while (boss.TryTakeStruck(out var mark)) Burst(mark, eye);
            while (boss.TryTakeCue(out var cue)) Play(cue, boss, eye);
            Wake(boss, deltaTime);
        }

        _stillFalling.Clear();
        for (var i = 0; i < projectiles.Count; i++)
            if (projectiles[i].ItemId == _boulderId) _stillFalling.Add(projectiles[i]);
        for (var i = 0; i < _falling.Count; i++)
            if (!_stillFalling.Contains(_falling[i])) Burst(_falling[i], eye);
        (_falling, _stillFalling) = (_stillFalling, _falling);
    }

    // A struck mark's burst, by its kind
    private void Burst(in MagmaMark mark, Vector3 eye)
    {
        var at = mark.Center + new Vector3(0f, 0.3f, 0f);
        switch (mark.Kind)
        {
            case MagmaMarkKind.Slam:
                Sparks(at, mark.Outer * 0.5f, 14, 6f, JuiceConfig.MagmaSlamShake, eye, SfxLibrary.StoneGroup);
                return;
            case MagmaMarkKind.Crush:
                Sparks(at, mark.Outer * 0.5f, 20, 7f, JuiceConfig.MagmaCrushShake, eye, SfxLibrary.StoneGroup);
                return;
            case MagmaMarkKind.Smash:
                Sparks(at, mark.Outer * 0.5f, 28, 8f, JuiceConfig.MagmaSmashShake, eye, SfxLibrary.ExplosionGroup);
                return;
            case MagmaMarkKind.Sweep:
                Sparks(at, mark.Outer * 0.4f, 10, 5f, JuiceConfig.MagmaSweepShake, eye, SfxLibrary.SwooshGroup);
                return;
            case MagmaMarkKind.Bomb:
                Sparks(at, mark.Outer * 0.5f, 12, 5f, JuiceConfig.MagmaBombShake, eye, SfxLibrary.QuenchGroup);
                return;
            case MagmaMarkKind.Surge:
                debris.Splash(at, JuiceConfig.MagmaSparkColor, mark.Inner, 10, 6f, 0.16f);
                Shake(JuiceConfig.MagmaSurgeShake, at, eye);
                return;
            case MagmaMarkKind.Eruption:
                debris.Splash(at, JuiceConfig.MagmaSparkColor, 1.2f, 16, 9f, 0.18f);
                debris.Splash(at, JuiceConfig.MagmaHotColor, 0.6f, 6, 11f, 0.14f);
                Shake(JuiceConfig.MagmaEruptShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.QuenchGroup, at);
                return;
        }
    }

    // A moment of its clips
    private void Play(MagmaCue cue, MagmaElemental boss, Vector3 eye)
    {
        var feet = boss.Feet + new Vector3(0f, 0.3f, 0f);
        switch (cue)
        {
            case MagmaCue.Surface:
                debris.Splash(feet, JuiceConfig.MagmaSparkColor, boss.BodyHalfExtent, 18, 7f, 0.16f);
                Shake(JuiceConfig.MagmaSurfaceShake, feet, eye);
                world.Sounds.PlayAt(SfxLibrary.SplashGroup, feet);
                return;
            case MagmaCue.Roar:
                var chest = boss.Feet + new Vector3(0f, MagmaElementalConfig.Height * 0.6f, 0f);
                debris.Spark(chest, JuiceConfig.MagmaHotColor, boss.BodyHalfExtent, 26, 9f, 0.14f);
                Shake(JuiceConfig.MagmaRoarShake, chest, eye);
                world.Sounds.PlayAt(SfxLibrary.ExplosionGroup, chest);
                return;
            case MagmaCue.DeathBurst:
                var core = boss.Feet + new Vector3(0f, MagmaElementalConfig.Height * 0.55f, 0f);
                debris.Spark(core, JuiceConfig.MagmaHotColor, boss.BodyHalfExtent, 30, 10f, 0.16f);
                debris.Splash(feet, JuiceConfig.MagmaSparkColor, boss.BodyHalfExtent * 1.5f, 30, 8f, 0.18f);
                Shake(JuiceConfig.MagmaDeathShake, core, eye);
                world.Sounds.PlayAt(SfxLibrary.ExplosionGroup, core);
                return;
        }
    }

    // Down and gliding, its wake throws sparks off the lava over it
    private void Wake(MagmaElemental boss, float deltaTime)
    {
        if (!boss.IsSubmerged || boss.IsDying || boss.Velocity.LengthSquared() < 1f) return;
        _wakeDebt += deltaTime;
        if (_wakeDebt < JuiceConfig.MagmaWakeSeconds) return;
        _wakeDebt = 0f;
        debris.Splash(boss.Feet + new Vector3(0f, 0.2f, 0f), JuiceConfig.MagmaHotColor, 1f, JuiceConfig.MagmaWakeSparks,
            3f, 0.13f);
    }

    private void Sparks(Vector3 at, float radius, int count, float speed, float shake, Vector3 eye, string sound)
    {
        debris.Spark(at, JuiceConfig.MagmaSparkColor, radius, count, speed, 0.14f);
        Shake(shake, at, eye);
        world.Sounds.PlayAt(sound, at);
    }

    private void Shake(float strength, Vector3 at, Vector3 eye) =>
        world.Camera.AddShake(ShakeFalloff.Trauma(strength, JuiceConfig.MagmaShakeNearBlocks,
            JuiceConfig.MagmaShakeRangeBlocks, Vector3.Distance(at, eye)));

    // A boulder at its end: chips of its stone where it lies, and a jolt for a camera close by
    private void Burst(ThrownProjectile boulder, Vector3 eye)
    {
        var at = boulder.Position;
        var (x, y, z) = at.BlockCell();
        debris.Puff(at, new Vector3(x, y, z), boulder.RenderId, JuiceConfig.BoulderBurstChips, JuiceConfig.BoulderBurstSpeed,
            JuiceConfig.BoulderBurstChipSize, Random.Shared, chunks.ColumnSource);
        world.Camera.AddShake(ShakeFalloff.Trauma(JuiceConfig.BoulderBurstShake, JuiceConfig.BoulderBurstShakeNearBlocks,
            JuiceConfig.BoulderBurstShakeRangeBlocks, Vector3.Distance(at, eye)));
        world.Sounds.PlayAt(SfxLibrary.StoneGroup, at);
    }
}
