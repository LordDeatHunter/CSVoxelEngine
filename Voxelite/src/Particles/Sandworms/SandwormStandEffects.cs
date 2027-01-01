using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.Sandworms.Moves;
using VoxelEngine.Particles.Heave;
using VoxelEngine.Particles.Sprites;

namespace VoxelEngine.Particles.Sandworms;

/// <summary>
/// The show and the sounds of a sandworm's stand (<see cref="SandwormColumn"/>): the burst it comes up in, the sand that runs
/// off the column and round its root, the hiss and the fumes before it spews, the heave of every glob and scarab, the strip of
/// sand its bow throws up, the roar of its reel, the shudder it leaves with, and the bubbles in the pools of its venom. Reads
/// only what a mirror has too. Main thread only.
/// </summary>
internal sealed class SandwormStandEffects(World world, ChunkManager chunks, GroundHeave heave, SandSpray sand, SpriteParticleSystem sprites)
{
    private const string Drip = "venom_drip";
    private const string Bubble = "venom_bubble";
    private const string Fume = "curse_wisp";

    private float _chips;
    private float _drips;
    private float _bubbles;
    private float _untilSound;

    private static float Roll => Random.Shared.NextSingle();

    /// <summary>The worm goes from the phase <paramref name="from"/> to the beat of the stand it is in now.</summary>
    public void Begin(Sandworm worm, SandwormPhase from)
    {
        _untilSound = 0f;
        var lips = Lips(worm);
        switch (worm.Phase)
        {
            case SandwormPhase.Spew or SandwormPhase.Lob:
                world.Sounds.PlayAt(SfxLibrary.WormHissGroup, lips);
                break;
            case SandwormPhase.Bow:
                world.Sounds.PlayAt(SfxLibrary.WormRearGroup, worm.SurfacePoint);
                break;
            case SandwormPhase.Brood:
                world.Sounds.PlayAt(SfxLibrary.WormGulpGroup, lips);
                break;
            case SandwormPhase.Dazed when from == SandwormPhase.Bow:
                Crash(worm);
                break;
            case SandwormPhase.Reel:
                SandwormEffects.Shake(world, SandwormConfig.RoarShake, worm.Position);
                world.Sounds.PlayAt(SfxLibrary.WormRoarGroup, worm.Position);
                sprites.Puff(Drip, lips, 14, 1.6f);
                break;
        }
    }

    /// <summary>One frame of a beat whose clock was at <paramref name="before"/> the last one.</summary>
    public void Step(Sandworm worm, float before, float dt)
    {
        var t = worm.PhaseSeconds;
        var root = worm.SurfacePoint;
        bool Passed(float moment) => before < moment && t >= moment;
        if (SandwormColumn.IsOpen(worm.Phase, t)) Trickle(worm, dt);
        switch (worm.Phase)
        {
            case SandwormPhase.Rise when t < SandwormStandConfig.ChurnSeconds:
                sand.Churn(ref _chips, root, t / SandwormStandConfig.ChurnSeconds, dt);
                Rumble(root, 0.5f + 0.5f * t / SandwormStandConfig.ChurnSeconds, dt);
                break;
            case SandwormPhase.Rise when Passed(SandwormStandConfig.ChurnSeconds):
                SandwormEffects.BreakOut(world, chunks, heave, sand, root);
                break;
            case SandwormPhase.Spew:
                Spew(worm, t, dt);
                break;
            case SandwormPhase.Lob:
                if (t < SandwormStandConfig.LobWindupSeconds) Fumes(worm, dt);
                for (var i = 0; i < StandMove.GlobsOf(worm.IsEnraged); i++)
                    if (Passed(SandwormStandConfig.LobWindupSeconds + i * SandwormStandConfig.LobEverySeconds)) Heave(worm, 1f);
                break;
            case SandwormPhase.Brood:
                if (t < SandwormStandConfig.BroodWindupSeconds) Rumble(root, 0.6f, dt);
                for (var i = 0; i < SandwormStandConfig.BroodScarabs; i++)
                    if (Passed(SandwormStandConfig.BroodWindupSeconds + i * SandwormStandConfig.BroodEverySeconds)) Heave(worm, 0.8f);
                break;
            case SandwormPhase.Bow when t < SandwormStandConfig.BowWindupSeconds:
                // The sand trembles along the strip it will come down on
                var share = t / SandwormStandConfig.BowWindupSeconds;
                sand.Throw(root + Ahead(worm) * (Roll * SandwormStandConfig.BowLength), SandSpray.Whole(ref _chips, 30f * share, dt),
                    SandwormConfig.TelegraphSpeedMin, SandwormStandConfig.BowHalfWidth);
                break;
            case SandwormPhase.Sink when t < SandwormStandConfig.ShudderSeconds:
                sand.Churn(ref _chips, root, 0.7f, dt);
                Rumble(root, 0.9f, dt);
                break;
            case SandwormPhase.Sink when Passed(SandwormStandConfig.ShudderSeconds):
                sand.Throw(root, SandwormConfig.BreachChips, SandwormConfig.TelegraphSpeedMax, SandwormConfig.TelegraphRadiusMax);
                heave.Raise(chunks, root);
                SandwormEffects.Shake(world, SandwormConfig.LandShake * 0.6f, root);
                world.Sounds.PlayAt(SfxLibrary.WormDiveGroup, root);
                break;
        }
    }

    /// <summary>A pool of venom never lies quite still either.</summary>
    public void Simmer(IReadOnlyList<QuicksandPool> pools, float dt)
    {
        for (var i = 0; i < pools.Count; i++)
        {
            if (pools[i].Kind != SandwormPoolKind.Venom) continue;
            for (var count = SandSpray.Whole(ref _bubbles, 5f, dt); count > 0; count--)
            {
                var angle = Roll * MathF.Tau;
                var reach = MathF.Sqrt(Roll) * pools[i].Radius * pools[i].Strength;
                var at = pools[i].Center + new Vector3(MathF.Cos(angle) * reach, 0.12f, MathF.Sin(angle) * reach);
                sprites.Puff(Bubble, at, 1, 0f, size: 0.5f + 0.5f * Roll);
                if (Roll < 0.2f) sprites.Puff(Fume, at, 1, 0.2f, size: 0.8f, opacity: 0.3f);
            }
        }
    }

    // Sand runs off the column where it leaves the ground, and the open mouth drips
    private void Trickle(Sandworm worm, float dt)
    {
        var chips = SandSpray.Whole(ref _chips, 14f, dt);
        if (chips > 0) sand.Throw(worm.SurfacePoint, chips, SandwormConfig.TelegraphSpeedMin, Sandworm.SegmentHalfExtent(3) * 1.5f);
        if (SandSpray.Whole(ref _drips, 3.5f, dt) > 0) sprites.Puff(Drip, Lips(worm), 1, 1.4f, size: 0.8f);
    }

    private void Spew(Sandworm worm, float t, float dt)
    {
        if (t < SandwormStandConfig.SpewWindupSeconds)
        {
            Fumes(worm, dt);
            return;
        }
        if (t >= SandwormStandConfig.SpewWindupSeconds + SandwormStandConfig.SpewSeconds) return;
        var lips = Lips(worm);
        var way = SandwormPose.Direction(worm.Chain, 0);
        for (var count = SandSpray.Whole(ref _drips, 40f, dt); count > 0; count--)
            sprites.Throw(Drip, lips, way * (6f + 6f * Roll) + new Vector3(Roll - 0.5f, Roll - 0.3f, Roll - 0.5f) * 3f);
        if ((_untilSound -= dt) > 0f) return;
        _untilSound = 0.28f;
        world.Sounds.PlayAt(SfxLibrary.WormSpewGroup, lips);
    }

    // What it is about to spew steams between its petals
    private void Fumes(Sandworm worm, float dt)
    {
        var count = SandSpray.Whole(ref _drips, 16f, dt);
        if (count > 0) sprites.Puff(Fume, Lips(worm), count, 1.8f, size: 1.2f, opacity: 0.45f);
    }

    private void Heave(Sandworm worm, float volume)
    {
        var lips = Lips(worm);
        sprites.Puff(Drip, lips, 7, 1.2f);
        world.Sounds.PlayAt(SfxLibrary.WormHeaveGroup, lips, volume: volume);
    }

    // The whole length of it hits the sand
    private void Crash(Sandworm worm)
    {
        var (root, ahead) = (worm.SurfacePoint, Ahead(worm));
        for (var along = 1.5f; along <= SandwormStandConfig.BowLength; along += 1.8f)
            sand.Throw(root + ahead * along, 16, SandwormConfig.TelegraphSpeedMax, SandwormStandConfig.BowHalfWidth);
        var tip = sand.Ground(root.X + ahead.X * SandwormStandConfig.BowLength * 0.8f, root.Z + ahead.Z * SandwormStandConfig.BowLength * 0.8f);
        heave.Raise(chunks, tip);
        SandwormEffects.Shake(world, SandwormConfig.LandShake, tip);
        world.Sounds.PlayAt(SfxLibrary.WormSlamGroup, tip);
    }

    private void Rumble(Vector3 at, float volume, float dt)
    {
        if ((_untilSound -= dt) > 0f) return;
        _untilSound = SandwormConfig.ThumpPulseSeconds * 0.5f;
        SandwormEffects.Shake(world, SandwormConfig.ThumpShake * volume, at);
        world.Sounds.PlayAt(SfxLibrary.WormRumbleGroup, at, volume: volume);
    }

    private static Vector3 Lips(Sandworm worm) =>
        worm.Position + SandwormPose.Direction(worm.Chain, 0) * SandwormConfig.HeadReachBlocks;

    private static Vector3 Ahead(Sandworm worm) => new(MathF.Sin(worm.SurfaceYaw), 0f, MathF.Cos(worm.SurfaceYaw));
}
