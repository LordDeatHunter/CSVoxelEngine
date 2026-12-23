using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Juice;
using VoxelEngine.Particles.LavaStirs;
using VoxelEngine.Simulation.Caves;

namespace VoxelEngine.Particles.Collapse;

/// <summary>
/// The cosmetic show of a Magma Elemental's fight, played from what the body itself reports, so the authoritative world
/// and a client's mirror show the same with no wire of its own: every mark that struck
/// (<see cref="MagmaElemental.TryTakeStruck"/>) bursts by its kind (molten sparks where fists, a sweep, a bomb or a
/// surge's front land, a column where the ring erupts) with a jolt by the camera's distance (<see cref="ShakeFalloff"/>)
/// and a sound; the moments of its clips (<see cref="MagmaElemental.TryTakeCue"/>: breaking the surface, a roar, its
/// body melting into the lake, the lava closing over it) do likewise; the lava itself shows where it is and what it does
/// (<see cref="Stir"/> into the <see cref="LavaStirSystem"/> the lava shader reads); gliding under the lava it throws
/// sparks along the way; and every boulder
/// (<see cref="VolcanoRockfall"/>, a projectile in the world's draw list on both sides) bursts into chips of its stone
/// where it ends, with a jolt for a camera close by. A boulder is seen to end when it leaves the draw list. Never built
/// on a headless server. Main thread only.
/// </summary>
internal sealed class VolcanoBossEffects(World world, BlockDebrisSystem debris, ChunkManager chunks,
    IReadOnlyList<ThrownProjectile> projectiles, LavaStirSystem stirs)
{
    private readonly ushort _boulderId = ContentRegistry.RequireItem(VolcanoRockfall.BoulderItem).Id;
    private List<ThrownProjectile> _falling = [];
    private List<ThrownProjectile> _stillFalling = [];
    // Time owed to the next sparks of a glide's wake or, dying, the next drip
    private float _wakeDebt;
    private float _stirDebt;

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
            Melt(boss, deltaTime);
            Stir(boss, deltaTime);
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
            case MagmaMarkKind.Lance:
                // The jet's whole line spits sparks, and whoever is near it is jolted
                for (var along = 2f; along < mark.Outer; along += 4f)
                    debris.Splash(mark.Origin + mark.Forward * along + new Vector3(0f, 0.3f, 0f), JuiceConfig.MagmaSparkColor,
                        mark.Inner, 5, 7f, 0.16f);
                Shake(JuiceConfig.MagmaSurgeShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.SwooshGroup, mark.Origin);
                return;
            case MagmaMarkKind.Geyser:
                debris.Splash(at, JuiceConfig.MagmaSparkColor, 1f, 14, 10f, 0.18f);
                debris.Splash(at, JuiceConfig.MagmaHotColor, 0.5f, 5, 12f, 0.14f);
                Shake(JuiceConfig.MagmaBombShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.QuenchGroup, at);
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
                // The bulge it rose under bursts: a mound that settles and a slow ring running out from it
                stirs.Leave(new LavaStir(boss.Feet, JuiceConfig.MagmaStirRadius, Vector2.Zero, 0f,
                    JuiceConfig.MagmaStirWaitHeave, JuiceConfig.MagmaStirWaitHeat), JuiceConfig.MagmaStirBulgeSeconds, 1f);
                Ring(boss.Feet, 1f);
                debris.Splash(feet, JuiceConfig.MagmaSparkColor, boss.BodyHalfExtent, 18, 7f, 0.16f);
                Shake(JuiceConfig.MagmaSurfaceShake, feet, eye);
                world.Sounds.PlayAt(SfxLibrary.SplashGroup, feet);
                return;
            case MagmaCue.Sink:
                // The lava closes over it: the surface sags where it went under and a ring runs in over the spot
                stirs.Leave(new LavaStir(boss.Feet, JuiceConfig.MagmaStirRadius, Vector2.Zero, 0f,
                    -JuiceConfig.MagmaStirSinkDip, JuiceConfig.MagmaStirWaistHeat), JuiceConfig.MagmaStirSinkSeconds, 1f);
                stirs.Leave(new LavaStir(boss.Feet, 0f, Vector2.Zero, 0f, JuiceConfig.MagmaStirGlideHeave,
                        JuiceConfig.MagmaStirBurstHeat, JuiceConfig.MagmaStirRadius * 1.6f, JuiceConfig.MagmaStirBurstWidth),
                    JuiceConfig.MagmaStirSinkSeconds, -JuiceConfig.MagmaStirRadius * 1.5f);
                world.Sounds.PlayAt(SfxLibrary.QuenchGroup, feet);
                return;
            case MagmaCue.Roar:
                Ring(boss.Feet, 0.6f);
                var chest = boss.Feet + new Vector3(0f, MagmaElementalConfig.Height * 0.6f, 0f);
                debris.Spark(chest, JuiceConfig.MagmaHotColor, boss.BodyHalfExtent, 26, 9f, 0.14f);
                Shake(JuiceConfig.MagmaRoarShake, chest, eye);
                world.Sounds.PlayAt(SfxLibrary.ExplosionGroup, chest);
                return;
            case MagmaCue.Melt:
                // A part of it has run down into the lake: a few thick, slow gouts and the surface rolling outward
                Ring(boss.Feet, JuiceConfig.MagmaMeltRing);
                debris.Splash(feet, JuiceConfig.MagmaHotColor, boss.BodyHalfExtent * 1.4f, JuiceConfig.MagmaMeltGouts,
                    JuiceConfig.MagmaMeltGoutSpeed, JuiceConfig.MagmaMeltGoutSize);
                Shake(JuiceConfig.MagmaDeathShake, feet, eye);
                world.Sounds.PlayAt(SfxLibrary.SplashGroup, feet);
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

    // Dying, it drips: heavy drops off the sagging body, and the lava under it swells as the body goes in, then calms
    private void Melt(MagmaElemental boss, float deltaTime)
    {
        if (!boss.IsDying || boss.IsDead) return;
        var going = MathF.Sin(MathF.PI * boss.DeathProgress);
        stirs.Hold(new LavaStir(boss.Feet, JuiceConfig.MagmaStirRadius * (1f + boss.DeathProgress), Vector2.Zero, 0f,
            JuiceConfig.MagmaStirWaitHeave * going, JuiceConfig.MagmaStirWaitHeat * going));
        _wakeDebt += deltaTime;
        if (_wakeDebt < JuiceConfig.MagmaMeltDripSeconds) return;
        _wakeDebt = 0f;
        var height = MagmaElementalConfig.Height * 0.6f * (1f - boss.DeathProgress);
        debris.Splash(boss.Feet + new Vector3(0f, height, 0f), JuiceConfig.MagmaHotColor, boss.BodyHalfExtent * 1.2f, 1,
            0.5f, JuiceConfig.MagmaMeltGoutSize);
    }

    // A slow ring of heaved, torn lava running out from where it stands
    private void Ring(Vector3 at, float strength) =>
        stirs.Leave(new LavaStir(at, 0f, Vector2.Zero, 0f, JuiceConfig.MagmaStirGlideHeave * strength,
                JuiceConfig.MagmaStirBurstHeat * strength, JuiceConfig.MagmaStirRadius * 0.5f, JuiceConfig.MagmaStirBurstWidth),
            JuiceConfig.MagmaStirBurstSeconds, JuiceConfig.MagmaStirBurstRadius);

    /// <summary>
    /// What its body does to the lava this frame. Up, the lava turns round its waist, faster and hotter as a wind-up
    /// runs. Down and gliding, it pushes a mound with the lava dragged along and leaves a wake behind that widens and
    /// settles. Down and waiting under the ring where it will surface, the spot swells and heats as the ring fills.
    /// Down with nothing to do (asleep, between two glides), the lava turns slowly over it, so it can be found.
    /// </summary>
    private void Stir(MagmaElemental boss, float deltaTime)
    {
        if (boss.IsDead || boss.IsDying) return;
        var at = boss.Feet;
        if (!boss.IsSubmerged || boss.Animation.IsActionPlaying)
        {
            var windup = boss.Windup01;
            // A band round its foot, not a disc: under the body nothing would show
            stirs.Hold(new LavaStir(at, 0f, Vector2.Zero,
                JuiceConfig.MagmaStirWaistSwirl + JuiceConfig.MagmaStirSwingSwirl * windup, 0f,
                JuiceConfig.MagmaStirWaistHeat * (1f + windup), boss.BodyHalfExtent + JuiceConfig.MagmaStirWaistWidth * 0.5f,
                JuiceConfig.MagmaStirWaistWidth));
            return;
        }

        var glide = new Vector2(boss.Velocity.X, boss.Velocity.Z);
        var speed = glide.Length();
        if (speed >= 1f)
        {
            var flow = glide / speed;
            stirs.Hold(new LavaStir(at, JuiceConfig.MagmaStirRadius, flow * JuiceConfig.MagmaStirGlideDrag, 0f,
                JuiceConfig.MagmaStirGlideHeave, JuiceConfig.MagmaStirGlideHeat));
            _stirDebt += deltaTime;
            if (_stirDebt < JuiceConfig.MagmaStirWakeGapSeconds) return;
            _stirDebt = 0f;
            stirs.Leave(new LavaStir(at, JuiceConfig.MagmaStirWakeRadius, flow * JuiceConfig.MagmaStirWakeDrag, 0f,
                    JuiceConfig.MagmaStirGlideHeave * 0.5f, JuiceConfig.MagmaStirWakeHeat),
                JuiceConfig.MagmaStirWakeSeconds, JuiceConfig.MagmaStirWakeSpread);
            return;
        }

        var swell = 0f;
        foreach (var mark in boss.Marks)
            if (mark.Kind == MagmaMarkKind.Surfacing) swell = MathF.Max(swell, mark.Fill01);
        stirs.Hold(new LavaStir(at, JuiceConfig.MagmaStirRadius, Vector2.Zero, JuiceConfig.MagmaStirSleepSwirl,
            JuiceConfig.MagmaStirWaitHeave * swell,
            MathUtils.Lerp(JuiceConfig.MagmaStirSleepHeat, JuiceConfig.MagmaStirWaitHeat, swell)));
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
