using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Juice;
using VoxelEngine.Particles.Heave;
using VoxelEngine.Particles.Sprites;

namespace VoxelEngine.Particles.Collapse;

/// <summary>
/// The cosmetic show of the garden bosses' fights, played from what a body itself reports, so the authoritative world and
/// a client's mirror show the same with no wire of its own: dust trickles from the ceiling over every disc a boulder will
/// fall on, the floor trembles where a wave will start and its blocks rise along the running crest
/// (<see cref="GroundWave"/>) in dust and chips, every mark that struck bursts by its kind (torn floor where a root
/// comes up, splinters of stone where a boulder shatters) with a jolt by the camera's distance and a sound, and the moments
/// of its clips and its state (<see cref="GardenBossCue"/>) do likewise. The roots, boulders and thorns themselves are parts
/// of the body's rig (<see cref="GardenProps"/>); what becomes of a dead one is <see cref="GardenBossDeaths"/>'. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class GardenBossEffects(World world, BlockDebrisSystem debris, ChunkManager chunks, GroundHeave heave,
    SpriteParticleSystem sprites)
{
    private readonly FloorChips _floor = new(debris, chunks);
    private readonly BossWaves _waves = new(chunks, heave, new FloorChips(debris, chunks));
    private readonly GardenBossDeaths _deaths = new(world, chunks, sprites);
    private readonly ushort _stoneId = ContentRegistry.RequireBlock("stone").Id;
    private float _dustDebt;
    private float _rumbleDebt;
    // Where each stag stood last frame and how far it has come since its last hoof
    private readonly Dictionary<AntleredOne, (Vector3 At, float Walked)> _strides = [];

    /// <summary>One frame of the show, seen from <paramref name="eye"/>.</summary>
    internal void Update(Vector3 eye, float deltaTime)
    {
        var bosses = world.Populations.GardenBosses;
        _waves.End(bosses);
        _deaths.Forget(bosses);
        if (bosses.Count == 0)
        {
            _strides.Clear();
            return;
        }
        _dustDebt += deltaTime;
        var dust = _dustDebt >= JuiceConfig.GardenDustSeconds;
        if (dust) _dustDebt = 0f;
        for (var i = 0; i < bosses.Count; i++)
        {
            var boss = bosses[i];
            while (boss.TryTakeStruck(out var mark)) Burst(mark, eye);
            _deaths.Update(boss, eye, deltaTime);
            while (boss.TryTakeCue(out var cue)) Play(cue, boss, eye);
            if (boss is AntleredOne stag) Tread(stag);
            if (boss is OldBloom bloom)
            {
                while (bloom.Leaves.TryTakeStruck(out var leaf)) Rustle(bloom, leaf);
                if (bloom is { Recovering: true, IsDying: false }) Rumble(bloom.Position, eye, deltaTime);
            }
            for (var m = 0; m < boss.Marks.Count; m++)
            {
                var mark = boss.Marks[m];
                if (mark.Kind == GardenMarkKind.Shockwave) _waves.Run(boss, mark, eye, dust);
                else if (dust) Trickle(mark);
            }
        }
    }

    /// <summary>Adds the light of a dead boss's show to <paramref name="lights"/>.</summary>
    internal void AppendLights(List<FireLight> lights) => _deaths.AppendLights(lights);

    // A leaf of the Old Bloom's cover shrugged off a blow: no jolt, a few shreds of it and its own dull sound
    private void Rustle(OldBloom bloom, int leaf)
    {
        var at = bloom.Feet + BloomLeaves.SideOf(leaf) * JuiceConfig.GardenLeafOut + new Vector3(0f, JuiceConfig.GardenLeafUp, 0f);
        debris.Spark(at, JuiceConfig.GardenLeafColor, 0.5f, 6, 2.6f, 0.12f);
        world.Sounds.PlayAt(SfxLibrary.BloomShrugGroup, at);
    }

    // A hoof every so far it has come: its fight places it, so it walks no stride of its own (Mob.FootfallSfx), and a client's
    // mirror is told by the same
    private void Tread(AntleredOne stag)
    {
        var (at, walked) = _strides.GetValueOrDefault(stag, (stag.Feet, 0f));
        var leaping = stag.Move == AntlerMove.Leap && stag.Animation.IsActionPlaying;
        if (!stag.IsDying && !leaping) walked += Vector3.Distance(at, stag.Feet);
        if (walked >= (stag.Charging ? JuiceConfig.StagGallopStride : JuiceConfig.StagWalkStride))
        {
            walked = 0f;
            world.Sounds.PlayAt(SfxLibrary.AntleredStepGroup, stag.Feet, volume: stag.Charging ? 1f : 0.7f);
        }
        _strides[stag] = (stag.Feet, walked);
    }

    // The hall keeps shaking while its ceiling comes down
    private void Rumble(Vector3 at, Vector3 eye, float deltaTime)
    {
        _rumbleDebt += deltaTime;
        if (_rumbleDebt < JuiceConfig.GardenRumbleSeconds) return;
        _rumbleDebt = 0f;
        Shake(JuiceConfig.GardenRumbleShake, at, eye);
    }

    // The ceiling dust over a boulder's disc until it comes loose
    private void Trickle(in GardenMark mark)
    {
        if (mark is not { Kind: GardenMarkKind.Boulder, BoulderHeight: null }) return;
        var spot = mark.Origin + new Vector3(Spread(mark.Outer), mark.Inner - 0.2f, Spread(mark.Outer));
        var (x, y, z) = (spot + new Vector3(0f, 0.7f, 0f)).BlockCell();
        var rock = chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsSolid(id) ? id : _stoneId;
        debris.Puff(spot, new Vector3(x, y, z), rock, 1, 0.4f, JuiceConfig.GardenDustSize, Random.Shared, chunks.ColumnSource);
    }

    private static float Spread(float radius) => (Random.Shared.NextSingle() * 2f - 1f) * radius * 0.7f;

    // A struck mark's burst, by its kind
    private void Burst(in GardenMark mark, Vector3 eye)
    {
        var at = mark.Center;
        switch (mark.Kind)
        {
            case GardenMarkKind.RootWhip or GardenMarkKind.RootSpoke or GardenMarkKind.RootBarrage:
                _floor.Throw(at, 9, 3.2f);
                Shake(JuiceConfig.GardenRootShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.RootBurstGroup, at);
                return;
            case GardenMarkKind.ThornSeed:
                debris.Splash(at + new Vector3(0f, 0.2f, 0f), JuiceConfig.GardenLeafColor, 0.8f, 8, 4f, 0.13f);
                world.Sounds.PlayAt(SfxLibrary.BloomSeedGroup, at);
                return;
            case GardenMarkKind.Slam:
                _floor.Throw(at, 34, 5.5f);
                Shake(JuiceConfig.GardenSlamShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.GardenSlamGroup, at);
                return;
            case GardenMarkKind.Leap:
                _floor.Throw(at, 46, 6.5f);
                Shake(JuiceConfig.GardenLandShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.GardenSlamGroup, at);
                return;
            case GardenMarkKind.Boulder:
                debris.Puff(at + new Vector3(0f, 0.6f, 0f), at, _stoneId, JuiceConfig.BoulderBurstChips,
                    JuiceConfig.BoulderBurstSpeed, JuiceConfig.BoulderBurstChipSize, Random.Shared, chunks.ColumnSource);
                Shake(JuiceConfig.GardenBoulderShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.BoulderBurstGroup, at);
                return;
            case GardenMarkKind.AntlerSweep:
                _floor.Throw(at, 8, 3f);
                Shake(JuiceConfig.GardenSwingShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.AntlerSweepGroup, at);
                return;
            case GardenMarkKind.HindKick:
                _floor.Throw(at, 12, 4f);
                Shake(JuiceConfig.GardenSwingShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.AntleredKickGroup, at);
                return;
        }
    }

    // A moment of its clips or its state
    private void Play(GardenBossCue cue, GardenBoss boss, Vector3 eye)
    {
        var chest = boss.Position + new Vector3(0f, boss.BodyHalfHeight * 0.4f, 0f);
        switch (cue)
        {
            case GardenBossCue.Roar:
                debris.Spark(chest, JuiceConfig.GardenLeafColor, boss.BodyHalfExtent, 22, 7f, 0.15f);
                Shake(JuiceConfig.GardenRoarShake, chest, eye);
                world.Sounds.PlayAt(boss is AntleredOne ? SfxLibrary.AntleredRoarGroup : SfxLibrary.BloomCryGroup, chest);
                return;
            case GardenBossCue.Peel:
                world.Sounds.PlayAt(SfxLibrary.BloomPeelGroup, chest);
                return;
            case GardenBossCue.Burst:
                debris.Spark(chest, JuiceConfig.GardenPollenColor, boss.BodyHalfExtent, 34, 9f, 0.13f);
                debris.Spark(chest, JuiceConfig.GardenLeafColor, boss.BodyHalfExtent, 14, 6f, 0.15f);
                Shake(JuiceConfig.GardenSwingShake, chest, eye);
                world.Sounds.PlayAt(SfxLibrary.SporeShootGroup, chest);
                return;
            case GardenBossCue.Lash:
                world.Sounds.PlayAt(SfxLibrary.VineLashGroup, chest);
                return;
            case GardenBossCue.HeartLost:
                debris.Spark(chest, JuiceConfig.GardenHeartColor, boss.BodyHalfExtent, 30, 8f, 0.17f);
                Shake(JuiceConfig.GardenRoarShake, chest, eye);
                world.Sounds.PlayAt(SfxLibrary.HeartBurstGroup, chest);
                return;
            case GardenBossCue.BackHit:
                var rump = boss.Position - boss.Heading * boss.BodyHalfExtent * 1.3f;
                debris.Spark(rump, JuiceConfig.GardenHeartColor, 0.4f, 10, 6f, 0.14f);
                debris.Spark(rump, JuiceConfig.GardenLeafColor, 0.6f, 8, 5f, 0.13f);
                world.Sounds.PlayAt(SfxLibrary.AntleredWeakGroup, rump);
                return;
            case GardenBossCue.Hoof:
                _floor.Throw(boss.Feet + boss.Heading * boss.BodyHalfExtent, 6, 2.6f);
                Shake(JuiceConfig.GardenRootShake, boss.Feet, eye);
                world.Sounds.PlayAt(SfxLibrary.AntleredHoofGroup, boss.Feet);
                return;
            case GardenBossCue.Ram:
                var brow = boss.Position + boss.Heading * GardenBossConfig.AntleredClearance;
                debris.Puff(brow, brow, _stoneId, 26, 6f, JuiceConfig.GardenChipSize, Random.Shared, chunks.ColumnSource);
                Shake(JuiceConfig.GardenSlamShake, brow, eye);
                world.Sounds.PlayAt(SfxLibrary.AntlerRamGroup, brow);
                return;
            case GardenBossCue.Spring:
                _floor.Throw(boss.Feet - boss.Heading * boss.BodyHalfExtent, 16, 3.6f);
                Shake(JuiceConfig.GardenSwingShake, boss.Feet, eye);
                world.Sounds.PlayAt(SfxLibrary.AntleredLeapGroup, chest);
                return;
            case GardenBossCue.Wilt:
                debris.Splat(boss.Feet + new Vector3(0f, 1f, 0f), JuiceConfig.GardenLeafColor, boss.BodyHalfExtent, 14, 3f, 0.16f);
                world.Sounds.PlayAt(SfxLibrary.GardenRustleGroup, boss.Feet);
                return;
            case GardenBossCue.Fall:
                _floor.Throw(boss.Feet, 24, 4f);
                debris.Splat(boss.Feet + new Vector3(0f, 0.6f, 0f), JuiceConfig.GardenLeafColor, boss.BodyHalfExtent, 26, 4.5f, 0.18f);
                Shake(JuiceConfig.GardenSlamShake, boss.Feet, eye);
                world.Sounds.PlayAt(SfxLibrary.GardenFallGroup, boss.Feet);
                return;
        }
    }

    private void Shake(float strength, Vector3 at, Vector3 eye) =>
        world.Camera.AddShake(ShakeFalloff.Trauma(strength, JuiceConfig.GardenShakeNearBlocks,
            JuiceConfig.GardenShakeRangeBlocks, Vector3.Distance(at, eye)));
}
