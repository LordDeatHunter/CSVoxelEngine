using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Juice;
using VoxelEngine.Particles.Heave;
using VoxelEngine.Particles.Sprites;

namespace VoxelEngine.Particles.Collapse;

/// <summary>
/// The cosmetic show of the forest ents (<see cref="ForestEnt"/>), played from what a body itself reports, so the
/// authoritative world and a client's mirror show the same with no wire of its own: now and then one asleep creaks, for
/// whoever stands close enough to wonder; it wakes in torn soil and bark, every block of its oak's crown bursting into leaves as
/// it comes off (<see cref="ForestEnt.Crown"/>); leaves trickle down where an acorn will
/// land; and every blow bursts by its kind, with a jolt by the camera's distance and a sound. The roots and acorns
/// themselves are parts of its rig (<see cref="GardenProps"/>). Never built on a headless server. Main thread only.
/// </summary>
internal sealed class EntEffects(World world, BlockDebrisSystem debris, ChunkManager chunks, GroundHeave heave,
    SpriteParticleSystem sprites)
{
    private readonly GardenBossDeaths _deaths = new(world, chunks, sprites);
    private readonly BossWaves _waves = new(chunks, heave, new FloorChips(debris, chunks));
    // How far the crown of each one had come off last frame: not at all asleep, wholly awake
    private readonly Dictionary<ForestEnt, int> _shed = [];
    private readonly ushort _soilId = ContentRegistry.RequireBlock("dirt").Id;
    private readonly ushort _barkId = ContentRegistry.RequireBlock("oak_log").Id;
    private readonly ushort _leavesId = ContentRegistry.RequireBlock("oak_leaves").Id;
    private float _leafDebt;
    private float _untilCreak = JuiceConfig.EntCreakMinSeconds;

    /// <summary>One frame of the show, seen from <paramref name="eye"/>.</summary>
    internal void Update(Vector3 eye, float deltaTime)
    {
        var ents = world.Populations.ForestEnts;
        _waves.End(ents);
        _deaths.Forget(ents);
        if (ents.Count == 0)
        {
            _shed.Clear();
            return;
        }
        Creak(ents, eye, deltaTime);
        _leafDebt += deltaTime;
        var leaves = _leafDebt >= JuiceConfig.EntLeafSeconds;
        if (leaves) _leafDebt = 0f;
        for (var i = 0; i < ents.Count; i++)
        {
            var ent = ents[i];
            while (ent.TryTakeStruck(out var mark)) Burst(mark, eye);
            _deaths.Update(ent, eye, deltaTime);
            while (ent.TryTakeCue(out var cue)) Play(cue, ent, eye);
            Shed(ent);
            for (var m = 0; m < ent.Marks.Count; m++)
            {
                if (ent.Marks[m].Kind == GardenMarkKind.Shockwave) _waves.Run(ent, ent.Marks[m], eye, leaves);
                else if (leaves) Trickle(ent.Marks[m]);
            }
            if (leaves && ent.Sprouting) Grow(ent);
        }
    }

    // Every block of the oak's crown that came off since the last frame goes in chips of itself; one that closes again only
    // rustles into place, and one slain asleep loses all of it at once
    private void Shed(ForestEnt ent)
    {
        var now = ent.ShedStage;
        var before = _shed.GetValueOrDefault(ent, now);
        _shed[ent] = now;
        if (now == before) return;
        var crown = ent.Crown;
        var (from, to) = (EntOak.ShedBy(Math.Min(before, now), crown.Count), EntOak.ShedBy(Math.Max(before, now), crown.Count));
        var chips = now > before ? JuiceConfig.EntShedChips : 1;
        for (var i = from; i < to; i++)
        {
            var cell = new Vector3(crown[i].X, crown[i].Y, crown[i].Z);
            debris.Puff(cell + new Vector3(0.5f), cell, crown[i].Block, chips, 1.6f, JuiceConfig.EntShedChipSize, Random.Shared,
                chunks.ColumnSource);
        }
    }

    // One tree among many that creaks with no wind in it, while somebody is near one asleep
    private void Creak(IReadOnlyList<ForestEnt> ents, Vector3 eye, float deltaTime)
    {
        const float range = JuiceConfig.EntCreakRangeBlocks;
        for (var i = 0; i < ents.Count; i++)
        {
            if (!ents[i].Dormant || Vector3.DistanceSquared(ents[i].Position, eye) > range * range) continue;
            _untilCreak -= deltaTime;
            if (_untilCreak > 0f) return;
            _untilCreak = MathUtils.Lerp(JuiceConfig.EntCreakMinSeconds, JuiceConfig.EntCreakMaxSeconds, Random.Shared.NextSingle());
            world.Sounds.PlayAt(SfxLibrary.EntCreakGroup, ents[i].Position);
            return;
        }
    }

    // Soil worked loose round the foot of one that is growing, and leaves shaken out of its rising crown
    private void Grow(ForestEnt ent)
    {
        Ground(ent.Feet + new Vector3(Spread(1f), 0f, Spread(1f)), 2, 2.4f);
        var crown = ent.Grown * ForestEntConfig.CrownTop * 0.6f;
        Chips(ent.Feet + new Vector3(Spread(ent.Grown * 4f), crown, Spread(ent.Grown * 4f)), _leavesId, 2, 1.4f);
    }

    // A few leaves out of the air over an acorn's mark until it is on its way
    private void Trickle(in GardenMark mark)
    {
        if (mark is not { Kind: GardenMarkKind.Boulder, BoulderHeight: null }) return;
        Chips(mark.Origin + new Vector3(Spread(mark.Outer), mark.Inner * 0.6f, Spread(mark.Outer)), _leavesId, 1, 0.5f);
    }

    private static float Spread(float radius) => (Random.Shared.NextSingle() * 2f - 1f) * radius * 0.7f;

    // Chips of a block flying apart at a point
    private void Chips(Vector3 at, ushort block, int count, float speed) =>
        debris.Puff(at, at, block, count, speed, JuiceConfig.GardenChipSize, Random.Shared, chunks.ColumnSource);

    // Chips of whatever the ground is made of at a point, thrown up
    private void Ground(Vector3 at, int count, float speed)
    {
        var (x, y, z) = (at - new Vector3(0f, 0.5f, 0f)).BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var id, out _) || id == BlockType.Air) id = _soilId;
        debris.Puff(at + new Vector3(0f, 0.15f, 0f), new Vector3(x, y, z), id, count, speed, JuiceConfig.GardenChipSize,
            Random.Shared, chunks.ColumnSource, new Vector3(0f, speed, 0f));
    }

    // A struck mark's burst, by its kind
    private void Burst(in GardenMark mark, Vector3 eye)
    {
        var at = mark.Center;
        switch (mark.Kind)
        {
            case GardenMarkKind.Slam:
                Ground(at, 26, 5f);
                heave.Raise(chunks, at);
                Shake(JuiceConfig.GardenSlamShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.GardenSlamGroup, at);
                return;
            // The whole trunk
            case GardenMarkKind.Topple:
                for (var along = 1f; along < mark.Outer; along += 1.5f) Ground(mark.Origin + mark.Forward * along, 12, 4.5f);
                heave.Raise(chunks, at);
                Shake(JuiceConfig.GardenLandShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.EntToppleGroup, at);
                return;
            case GardenMarkKind.AntlerSweep:
                Ground(at, 8, 3f);
                Shake(JuiceConfig.GardenSwingShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.AntlerSweepGroup, at);
                return;
            case GardenMarkKind.RootWhip or GardenMarkKind.RootSpoke:
                Ground(at, 9, 3.2f);
                Shake(JuiceConfig.GardenRootShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.RootBurstGroup, at);
                return;
            case GardenMarkKind.Boulder:
                Ground(at, 6, 3f);
                Chips(at + new Vector3(0f, 0.5f, 0f), _barkId, 10, 4f);
                Shake(JuiceConfig.GardenRootShake, at, eye);
                world.Sounds.PlayAt(SfxLibrary.WoodGroup, at);
                return;
        }
    }

    // A moment of its clips
    private void Play(GardenBossCue cue, ForestEnt ent, Vector3 eye)
    {
        var face = ent.Position + ent.Heading * ent.BodyHalfExtent;
        var crown = ent.Feet + new Vector3(0f, ent.BodyHalfHeight * 2.4f, 0f);
        switch (cue)
        {
            // The acorn bursts and the trunk shoots out of the ground
            case GardenBossCue.Sprout:
                Ground(ent.Feet, 18, 3.6f);
                Shake(JuiceConfig.GardenRootShake, ent.Feet, eye);
                world.Sounds.PlayAt(SfxLibrary.EntSproutGroup, ent.Feet);
                return;
            // The bark splits over its face
            case GardenBossCue.Peel:
                Chips(face, _barkId, 16, 2.6f);
                Chips(crown, _leavesId, 14, 3f);
                Shake(JuiceConfig.GardenSwingShake, face, eye);
                world.Sounds.PlayAt(SfxLibrary.EntSplitGroup, face);
                return;
            // Its roots tear out of the ground
            case GardenBossCue.Burst:
                Ground(ent.Feet, 40, 5f);
                Chips(crown, _leavesId, 24, 4f);
                heave.Raise(chunks, ent.Feet);
                Shake(JuiceConfig.GardenRoarShake, ent.Feet, eye);
                world.Sounds.PlayAt(SfxLibrary.EntUprootGroup, ent.Feet);
                return;
            case GardenBossCue.Roar:
                Chips(crown, _leavesId, 18, 5f);
                Shake(JuiceConfig.GardenRoarShake, face, eye);
                world.Sounds.PlayAt(SfxLibrary.EntRoarGroup, face);
                return;
            case GardenBossCue.Lash:
                world.Sounds.PlayAt(SfxLibrary.VineLashGroup, face);
                return;
            // Its crown is shaken
            case GardenBossCue.Hoof:
                Chips(crown, _leavesId, 30, 4.5f);
                world.Sounds.PlayAt(SfxLibrary.EntRustleGroup, crown);
                return;
            // Dying, it catches itself on a hand
            case GardenBossCue.Ram:
                Ground(ent.Feet + ent.Heading * 1.4f, 20, 3.6f);
                Chips(face, _barkId, 14, 3f);
                Shake(JuiceConfig.GardenSwingShake, ent.Feet, eye);
                world.Sounds.PlayAt(SfxLibrary.EntSplitGroup, face, volume: 0.7f);
                return;
            case GardenBossCue.Wilt:
                Chips(crown, _leavesId, 22, 2.2f);
                world.Sounds.PlayAt(SfxLibrary.EntRustleGroup, crown);
                return;
            case GardenBossCue.Fall:
                Ground(ent.Feet, 24, 4f);
                Chips(ent.Feet + new Vector3(0f, 0.6f, 0f), _leavesId, 30, 4.5f);
                Chips(ent.Feet + new Vector3(0f, 0.6f, 0f), _barkId, 16, 4f);
                Shake(JuiceConfig.GardenSlamShake, ent.Feet, eye);
                world.Sounds.PlayAt(SfxLibrary.EntToppleGroup, ent.Feet);
                return;
        }
    }

    private void Shake(float strength, Vector3 at, Vector3 eye) =>
        world.Camera.AddShake(ShakeFalloff.Trauma(strength, JuiceConfig.GardenShakeNearBlocks,
            JuiceConfig.GardenShakeRangeBlocks, Vector3.Distance(at, eye)));
}
