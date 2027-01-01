using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.GardenMobs.Deaths;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Particles.Sprites;
using VoxelEngine.Player;
using VoxelEngine.Rendering;

namespace VoxelEngine.Particles.Collapse;

/// <summary>
/// The cosmetic show of what becomes of a dead garden boss, beside what its body shows of itself
/// (<see cref="RiggedMob.DecayOf"/>). The Old Bloom sheds dry flakes while it withers and blows off as dust of its own faded
/// colors, each grain from the very rim the dissolve has reached, winding slowly outward. The Antlered One is planted with
/// grass and flowers, light gathers in its antlers, the spirit that gets up (<see cref="StagAfterlife"/>) sheds motes and
/// lights the hall, and the body comes apart into leaves and petals. The forest ent, out in the open, sheds its autumn leaves,
/// is grown over with moss and falls to crumbs and leaves. All of it follows from how long the body has been dead,
/// so the authoritative world and a mirror show the same. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class GardenBossDeaths(World world, ChunkManager chunks, SpriteParticleSystem sprites)
{
    private const string Dust = "wither_dust";
    private const string Leaf = "verdant_leaf";
    private const string Petal = "garden_petal";
    private const string Mote = "sun_mote";

    // How far to either side of the dissolve's front, as a share of the height, the dust comes off
    private const float FrontBand = 0.05f;
    private const int PickTries = 24;
    // The headings the spirit may leave along, and how far along each it looks for room
    private const int Headings = 12;

    private sealed class State(RigSurface surface)
    {
        public readonly RigSurface Surface = surface;
        // The middle of its antlers, once it is planted
        public Vector3 Antlers;
        public float Shown;
        public float Debt;
        // What each of its streams of particles still owes
        public readonly float[] Owed = new float[4];
    }

    private readonly Dictionary<EntityType, RigSurface> _surfaces = [];
    private readonly Dictionary<GardenBoss, State> _dying = [];
    private readonly List<GardenBoss> _gone = [];

    private static float Roll => Random.Shared.NextSingle();

    /// <summary>One frame of <paramref name="boss"/>'s end, seen from <paramref name="eye"/>; nothing while it lives.</summary>
    internal void Update(GardenBoss boss, Vector3 eye, float deltaTime)
    {
        if (!boss.IsDying) return;
        if (!_dying.TryGetValue(boss, out var state)) _dying[boss] = state = new State(SurfaceOf(boss.Type));
        var (before, age) = (state.Shown, boss.DeathAge);
        state.Shown = age;
        var near = Vector3.Distance(boss.Position, eye) <= GardenDeathConfig.ShowRangeBlocks;
        state.Debt = near ? state.Debt + deltaTime : 0f;
        var steps = Math.Min(3, (int)(state.Debt / GardenDeathConfig.StepSeconds));
        state.Debt -= steps * GardenDeathConfig.StepSeconds;

        if (boss is OldBloom) WitherAway(boss, state, before, age, steps);
        else if (boss is AntleredOne stag) Overgrow(stag, state, eye, before, age, steps);
        else if (boss is ForestEnt ent) ReturnToForest(ent, state, before, age, steps);
    }

    /// <summary>Forgets the bodies that are no longer among <paramref name="bosses"/>.</summary>
    internal void Forget(IReadOnlyList<GardenBoss> bosses)
    {
        if (_dying.Count == 0) return;
        _gone.Clear();
        foreach (var boss in _dying.Keys)
        {
            var present = false;
            for (var i = 0; i < bosses.Count; i++) present |= ReferenceEquals(bosses[i], boss);
            if (!present) _gone.Add(boss);
        }
        foreach (var boss in _gone) _dying.Remove(boss);
    }

    /// <summary>Adds the light in the antlers and of the spirit to <paramref name="lights"/>.</summary>
    internal void AppendLights(List<FireLight> lights)
    {
        foreach (var (boss, state) in _dying)
        {
            if (boss is not AntleredOne { Afterlife: { } after }) continue;
            var gathered = Gathered(boss.DeathAge) * (1f - MathUtils.SmoothStep(GardenDeathConfig.StagDissolveFrom,
                GardenDeathConfig.StagDissolveTo, boss.DeathAge));
            if (after.Sprigs.Count > 0) AddLight(lights, state.Antlers, gathered * 0.5f);
            AddLight(lights, after.SpiritFeet + new Vector3(0f, boss.BodyHalfHeight, 0f), after.Presence);
        }
    }

    private static void AddLight(List<FireLight> lights, Vector3 at, float strength)
    {
        if (strength > 0.02f)
            lights.Add(new FireLight(at - FrameLighting.FireLightOffset, GardenDeathConfig.SpiritLinear, strength * GardenDeathConfig.SpiritLight));
    }

    // How much light has gathered in the antlers
    private static float Gathered(float age) =>
        MathUtils.SmoothStep(GardenDeathConfig.GatherFrom, GardenDeathConfig.GatherTo, age);

    // --- The Old Bloom ---

    private void WitherAway(GardenBoss boss, State state, float before, float age, int steps)
    {
        var chest = boss.Position;
        for (var heart = 0; heart < GardenDeathConfig.BloomHeartsOut.Length; heart++)
            if (Passed(GardenDeathConfig.BloomHeartsOut[heart], before, age))
                world.Sounds.PlayAt(SfxLibrary.HeartBurstGroup, chest, volume: 0.45f - 0.1f * heart);
        if (Passed(GardenDeathConfig.BloomDissolveFrom, before, age)) world.Sounds.PlayAt(SfxLibrary.SandDissolveGroup, chest);
        // Once more, fainter, as the last of it goes off the floor
        if (Passed((GardenDeathConfig.BloomDissolveFrom + GardenDeathConfig.BloomDissolveTo) * 0.5f, before, age))
            world.Sounds.PlayAt(SfxLibrary.SandDissolveGroup, boss.Feet, volume: 0.6f);

        for (var step = 0; step < steps; step++)
        {
            if (age >= GardenDeathConfig.BloomWitherFrom && age < GardenDeathConfig.BloomDissolveFrom)
                for (var n = Due(state, 0, GardenDeathConfig.BloomFlakesPerSecond); n > 0; n--) Flake(boss, state);
            if (age < GardenDeathConfig.BloomDissolveFrom) continue;
            for (var n = Due(state, 1, GardenDeathConfig.BloomDustPerSecond); n > 0; n--)
                if (TryPickRim(boss, state, out var point, out var decay)) Drift(boss, point, decay.Withered(point.Linear));
        }
    }

    // A dry crumb that comes loose and falls
    private void Flake(GardenBoss boss, State state)
    {
        if (!state.Surface.TryPick(Random.Shared, boss.LastPose, out var point)) return;
        var color = boss.DecayOf(state.Surface.Skeleton.Names[point.Part]).Withered(point.Linear);
        sprites.Throw(Dust, point.At + point.Normal * 0.05f, point.Normal * 0.3f - new Vector3(0f, 0.7f, 0f), ColorSpace.LinearToSrgb(color), size: 1.2f);
    }

    // A grain that leaves the rim it was part of and winds outward round the body, all of them the same way round
    private void Drift(GardenBoss boss, in SurfacePoint point, Vector3 linear)
    {
        var axis = boss.Feet;
        var from = point.At - axis;
        var radius = MathF.Sqrt(from.X * from.X + from.Z * from.Z);
        var path = new SpiralPath(axis, radius, radius + GardenDeathConfig.DustOutBlocks * (0.4f + 0.9f * Roll), from.Y,
            from.Y + GardenDeathConfig.DustUpBlocks * (0.25f + Roll), MathF.Atan2(from.Z, from.X),
            GardenDeathConfig.DustTurns * (0.6f + 0.8f * Roll));
        sprites.Draw(Dust, path, tint: ColorSpace.LinearToSrgb(linear), size: 0.75f + 0.6f * Roll);
    }

    // --- The Antlered One ---

    private void Overgrow(AntleredOne stag, State state, Vector3 eye, float before, float age, int steps)
    {
        stag.Afterlife ??= new StagAfterlife(stag) { RunYaw = OpenHeading(stag) };
        var after = stag.Afterlife;
        after.Viewer = eye;
        // Planted once it lies still, from the pose it was last drawn in
        if (after.Sprigs.Count == 0 && age >= GardenDeathConfig.StagMossFrom)
            (after.Sprigs, state.Antlers) = SprigBed.Plant(state.Surface, stag.LastPose, stag.Feet);

        if (Passed(GardenDeathConfig.StagStoneFrom + 0.4f, before, age)) world.Sounds.PlayAt(SfxLibrary.EntRustleGroup, stag.Feet, volume: 0.6f);
        if (Passed(GardenDeathConfig.StagMossFrom + 0.3f, before, age)) world.Sounds.PlayAt(SfxLibrary.GardenRustleGroup, stag.Feet);
        if (Passed(GardenDeathConfig.GatherFrom, before, age)) world.Sounds.PlayAt(SfxLibrary.GardenBloomGroup, stag.Feet);
        if (Passed(GardenDeathConfig.SpiritFrom, before, age)) world.Sounds.PlayAt(SfxLibrary.GardenChordGroup, stag.Position, volume: 0.7f);
        if (Passed(GardenDeathConfig.StagDissolveFrom, before, age)) world.Sounds.PlayAt(SfxLibrary.GardenRustleGroup, stag.Feet);

        for (var step = 0; step < steps; step++)
        {
            if (age >= GardenDeathConfig.GatherFrom && age < GardenDeathConfig.GatherTo)
                for (var n = Due(state, 0, GardenDeathConfig.GatherMotesPerSecond); n > 0; n--) Gather(stag, state);
            if (after.SpiritShows)
                for (var n = Due(state, 1, after.Runs ? GardenDeathConfig.SpiritRunMotesPerSecond : GardenDeathConfig.SpiritMotesPerSecond); n > 0; n--)
                    if (state.Surface.TryPick(Random.Shared, after.PoseSpirit(state.Surface.Skeleton), out var flake))
                        sprites.Throw(Mote, flake.At, flake.Normal * 0.35f, size: 0.6f + 0.5f * Roll, opacity: 0.4f + 0.5f * after.Presence);
            if (age < GardenDeathConfig.StagDissolveFrom) continue;
            for (var n = Due(state, 2, GardenDeathConfig.StagLeavesPerSecond); n > 0; n--)
                if (TryPickRim(stag, state, out var point, out _)) Shed(point);
        }
    }

    // Light that rises off the floor round the body and winds into the antlers
    private void Gather(AntleredOne stag, State state)
    {
        var down = stag.Feet.Y - state.Antlers.Y;
        sprites.Draw(Mote, new SpiralPath(state.Antlers, 2.4f + 2f * Roll, 0.25f, down + 0.6f * Roll, 0.3f * Roll, Roll * MathF.Tau, 0.55f),
            size: 0.8f);
    }

    // A leaf or a petal off the rim of the body: up and out a little, then down on the air
    private void Shed(in SurfacePoint point)
    {
        var away = point.Normal * (0.5f + 0.7f * Roll) + new Vector3(0f, 0.9f + 0.8f * Roll, 0f);
        if (Roll < 0.55f) sprites.Throw(Leaf, point.At, away, size: 0.8f + 0.4f * Roll);
        else sprites.Throw(Petal, point.At, away, GardenDeathConfig.PetalColors[Random.Shared.Next(GardenDeathConfig.PetalColors.Length)]);
    }

    // The way with the most room for a stag, the nearest to the one it faces among equals
    private float OpenHeading(AntleredOne stag)
    {
        var (best, most) = (stag.Facing, -1f);
        for (var n = 0; n < Headings; n++)
        {
            // 0, 1, -1, 2, -2...: from straight on outward
            var yaw = stag.Facing + (n % 2 == 0 ? -n / 2 : (n + 1) / 2) * MathF.Tau / Headings;
            var way = new Vector3(-MathF.Sin(yaw), 0f, -MathF.Cos(yaw));
            var room = 0f;
            for (var along = 1.5f; along <= GardenDeathConfig.SpiritRunBlocks; along += 0.8f)
            {
                var (x, y, z) = (stag.Position + way * along).BlockCell();
                if (chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsSolid(id)) break;
                room = along;
            }
            if (room > most + 1f) (best, most) = (yaw, room);
        }
        return best;
    }

    // --- The forest ent ---

    private void ReturnToForest(ForestEnt ent, State state, float before, float age, int steps)
    {
        if (Passed(EntDeathConfig.LeafFallFrom + 1.4f, before, age)) world.Sounds.PlayAt(SfxLibrary.EntRustleGroup, ent.Position, volume: 0.6f);
        if (Passed(EntDeathConfig.EyesOutFrom, before, age)) world.Sounds.PlayAt(SfxLibrary.EntCreakGroup, ent.Feet);
        if (Passed(EntDeathConfig.MossFrom + 0.3f, before, age)) world.Sounds.PlayAt(SfxLibrary.GardenRustleGroup, ent.Feet);
        if (Passed(EntDeathConfig.DissolveFrom, before, age)) world.Sounds.PlayAt(SfxLibrary.SandDissolveGroup, ent.Feet, volume: 0.7f);

        for (var step = 0; step < steps; step++)
        {
            if (age >= EntDeathConfig.LeafFallFrom && age < EntDeathConfig.LeafFallTo)
                for (var n = Due(state, 0, EntDeathConfig.LeavesPerSecond); n > 0; n--) LetGo(ent, state);
            if (age < EntDeathConfig.DissolveFrom) continue;
            for (var n = Due(state, 1, EntDeathConfig.CrumbsPerSecond); n > 0; n--)
            {
                if (!TryPickRim(ent, state, out var point, out var decay)) continue;
                if (Roll < 0.3f) Shed(point);
                else sprites.Throw(Dust, point.At, point.Normal * 0.4f + new Vector3(0f, 0.3f, 0f),
                    ColorSpace.LinearToSrgb(decay.Withered(point.Linear)), size: 0.8f + 0.6f * Roll);
            }
        }
    }

    // One of the leaves its crown has left sails off
    private void LetGo(ForestEnt ent, State state)
    {
        for (var tries = 0; tries < PickTries; tries++)
        {
            if (!state.Surface.TryPick(Random.Shared, ent.LastPose, out var point)
                || !EntDecay.IsLeaves(state.Surface.Skeleton.Names[point.Part])) continue;
            sprites.Throw(Petal, point.At, point.Normal * 0.6f + new Vector3(0f, 0.3f, 0f),
                EntDeathConfig.LeafColors[Random.Shared.Next(EntDeathConfig.LeafColors.Length)], size: 1.3f + 0.5f * Roll);
            return;
        }
    }

    // --- Helpers ---

    // A point of the body right where the dissolve has got to
    private static bool TryPickRim(GardenBoss boss, State state, out SurfacePoint point, out BodyDecay decay)
    {
        for (var tries = 0; tries < PickTries; tries++)
        {
            if (!state.Surface.TryPick(Random.Shared, boss.LastPose, out point)) continue;
            decay = boss.DecayOf(state.Surface.Skeleton.Names[point.Part]);
            if (MathF.Abs(decay.DepthAt(point.At.Y, Roll)) < FrontBand) return true;
        }
        (point, decay) = (default, default);
        return false;
    }

    private RigSurface SurfaceOf(EntityType type)
    {
        if (!_surfaces.TryGetValue(type, out var surface))
            _surfaces[type] = surface = new RigSurface(new RigSkeleton(PlayerRig.FromBbmodel(type.Model)), GardenProps.IsOfTheBody);
        return surface;
    }

    // How many particles stream owes this step at perSecond
    private static int Due(State state, int stream, float perSecond)
    {
        state.Owed[stream] += perSecond * GardenDeathConfig.StepSeconds;
        var due = (int)state.Owed[stream];
        state.Owed[stream] -= due;
        return due;
    }

    private static bool Passed(float moment, float before, float age) => before < moment && age >= moment;
}
