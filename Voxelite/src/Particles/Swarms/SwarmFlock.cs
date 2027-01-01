using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Particles.Sprites;
using VoxelEngine.Simulation.Swarms;

namespace VoxelEngine.Particles.Swarms;

/// <summary>
/// The insects of every swarm there is, made up from the little that is known of each (<see cref="SwarmView"/>), so
/// singleplayer and a client show the same with nothing more on the wire: locusts strung out after an arrow, circling and
/// all over their prey, scarabs digging themselves out of the ground in a spray of sand, running along it and up what they
/// bite. Also their sounds, which follow them. Cosmetic: never built on a headless server, and
/// <see cref="Rendering.Actors.SwarmPass"/> draws it. Main thread only.
/// </summary>
internal sealed class SwarmFlock(World world, ChunkManager chunks, SpriteParticleSystem sprites)
{
    // How far down a scarab looks for the ground it runs on, from a block above where it is, in blocks
    private const int GroundProbe = 4;

    private readonly List<SwarmCloud> _clouds = [];
    private float _clock;

    private static float Roll => Random.Shared.NextSingle() * 2f - 1f;

    internal IReadOnlyList<SwarmCloud> Clouds => _clouds;

    /// <summary>One frame of every swarm near <paramref name="eye"/>.</summary>
    internal void Update(float deltaTime, Vector3 eye)
    {
        _clock += deltaTime;
        foreach (var cloud in _clouds) cloud.Listed = false;
        foreach (var view in world.Swarms.Board.Views)
        {
            if (Vector3.DistanceSquared(view.Position, eye) > SwarmConfig.ShowRangeBlocks * SwarmConfig.ShowRangeBlocks) continue;
            var cloud = Find(view.Id);
            if (cloud == null) _clouds.Add(cloud = new SwarmCloud(view));
            cloud.View = view;
            cloud.Listed = true;
            Sound(cloud, deltaTime);
        }
        for (var i = _clouds.Count - 1; i >= 0; i--)
        {
            var cloud = _clouds[i];
            Muster(cloud, cloud.Listed && cloud.View.Phase != SwarmPhase.Fade ? cloud.View.Count : 0);
            for (var n = cloud.Insects.Count - 1; n >= 0; n--)
            {
                Move(cloud, cloud.Insects[n], n, deltaTime);
                if (cloud.Insects[n].IsGone) cloud.Insects.RemoveAt(n);
            }
            if (!cloud.Listed && cloud.Insects.Count == 0) _clouds.RemoveAt(i);
        }
    }

    private SwarmCloud? Find(int id)
    {
        foreach (var cloud in _clouds)
            if (cloud.View.Id == id) return cloud;
        return null;
    }

    // Brings the shown ones to the swarm's count: new ones come up, spent ones go
    private void Muster(SwarmCloud cloud, int count)
    {
        var there = 0;
        foreach (var insect in cloud.Insects)
        {
            if (insect.IsGoing) continue;
            if (there < count) there++;
            else insect.Go();
        }
        for (; there < count; there++) cloud.Insects.Add(Come(cloud.View));
    }

    private SwarmInsect Come(in SwarmView view)
    {
        var phase = Random.Shared.NextSingle();
        var aside = new Vector3(Roll, Roll, Roll);
        if (view.Kind == SwarmKind.Locust)
            return new SwarmInsect(view.Position + aside * 0.25f, view.Velocity + aside * 4f, phase);

        // Out of the ground beside the prey, or out of the blade's spray when it is up in the air
        var (sin, cos) = MathF.SinCos(phase * MathF.Tau);
        // A swarm that feeds is up on its prey, one that hunts runs along the ground
        var feeding = view.Phase == SwarmPhase.Feed;
        var at = view.Position + new Vector3(cos, 0f, sin) * (feeding ? view.Radius + 0.5f : 0.4f);
        at.Y = GroundUnder(at) ?? at.Y;
        for (var i = 0; i < SwarmConfig.ScarabSandPuffs; i++)
            sprites.Throw("sand_puff", at + new Vector3(Roll * 0.12f, 0.08f, Roll * 0.12f),
                new Vector3(Roll * 0.8f, 1.2f + Roll * 0.5f, Roll * 0.8f), size: SwarmConfig.ScarabSandSize, opacity: 0.8f);
        return new SwarmInsect(at, new Vector3(cos, 0f, sin), phase);
    }

    private void Move(SwarmCloud cloud, SwarmInsect insect, int index, float deltaTime)
    {
        var view = cloud.View;
        var up = Vector3.UnitY;
        Vector3 goal;
        if (view.Kind == SwarmKind.Scarab) goal = Crawl(view, insect, ref up);
        else if (insect.IsGoing) goal = insect.Position + new Vector3(Roll * 2f, 1.5f, Roll * 2f);
        else goal = Fly(view, insect, index);

        var most = view.Kind == SwarmKind.Locust ? SwarmConfig.InsectSpeed : SwarmConfig.ScarabSpeed * 1.4f;
        var wanted = (goal - insect.Position) * SwarmConfig.InsectPull;
        var speed = wanted.Length();
        if (speed > most) wanted *= most / speed;
        insect.Velocity = Vector3.Lerp(insect.Velocity, wanted, MathF.Min(1f, 11f * deltaTime));
        insect.Advance(deltaTime, up);
    }

    // Where a locust is off to: its place in the stream behind the arrow, on its round of the cloud, or about the prey
    private Vector3 Fly(in SwarmView view, SwarmInsect insect, int index)
    {
        var turn = insect.Phase * MathF.Tau + _clock * insect.Way * (3f + 3f * (insect.Phase * 5f % 1f));
        var (sin, cos) = MathF.SinCos(turn);
        var bob = MathF.Sin(_clock * (2.2f + insect.Phase) + insect.Phase * 40f);
        switch (view.Phase)
        {
            case SwarmPhase.Follow:
                var behind = view.Velocity.NormalizeSafe() * (index * SwarmConfig.StreamSpacing);
                return view.Position - behind + new Vector3(cos, bob, sin) * (SwarmConfig.CloudRadius * 0.4f);
            case SwarmPhase.Feed:
                var round = view.Radius + 0.12f + 0.25f * (0.5f + 0.5f * bob);
                return view.Position + new Vector3(cos * round, view.HalfHeight * MathF.Sin(_clock * 1.3f + insect.Phase * 25f), sin * round);
            default:
                return view.Position + new Vector3(cos, 0.6f * bob, sin) * (SwarmConfig.CloudRadius * (0.4f + 0.6f * insect.Phase));
        }
    }

    // Where a scarab is off to: along the ground beside its fellows, or up and round the body it bites, back outward
    private Vector3 Crawl(in SwarmView view, SwarmInsect insect, ref Vector3 up)
    {
        if (insect.IsGoing) return insect.Position - new Vector3(0f, 0.1f, 0f);
        if (view.Phase == SwarmPhase.Feed)
        {
            var (side, front) = MathF.SinCos(insect.Phase * MathF.Tau + _clock * insect.Way * 0.8f);
            up = new Vector3(front, 0f, side);
            var height = view.HalfHeight * 0.8f * MathF.Sin(_clock * 1.1f + insect.Phase * 30f);
            return view.Position + up * view.Radius + new Vector3(0f, height, 0f);
        }
        var (sin, cos) = MathF.SinCos(insect.Phase * MathF.Tau + _clock * insect.Way);
        var goal = view.Position + new Vector3(cos, 0f, sin) * 0.35f;
        goal.Y = GroundUnder(insect.Position with { Y = goal.Y }) ?? goal.Y;
        return goal;
    }

    // The top of the first solid cell below a point, from a block above it down
    private float? GroundUnder(Vector3 at)
    {
        var (x, top, z) = (at + Vector3.UnitY).BlockCell();
        for (var y = top; y > top - GroundProbe; y--)
            if (BlockType.IsSolid(chunks.GetBlockGlobal(x, y - 1, z)) && !BlockType.IsSolid(chunks.GetBlockGlobal(x, y, z)))
                return y;
        return null;
    }

    private void Sound(SwarmCloud cloud, float deltaTime)
    {
        cloud.SoundIn -= deltaTime;
        if (cloud.SoundIn > 0f || cloud.View.Phase == SwarmPhase.Fade) return;
        cloud.SoundIn = SwarmConfig.BuzzGapSeconds;
        if (cloud.View.Kind == SwarmKind.Locust)
            world.Sounds.PlayAt(SfxLibrary.LocustBuzzGroup, cloud.View.Position, volume: MathUtils.Lerp(SwarmConfig.BuzzVolumeLeast,
                SwarmConfig.BuzzVolumeMost, MathUtils.Clamp01(cloud.View.Count / (float)SwarmConfig.BuzzFullCount)));
        else if (cloud.Insects.Count == 0)
            world.Sounds.PlayAt(SfxLibrary.ScarabSwarmGroup, cloud.View.Position, volume: SwarmConfig.ScuttleVolume);
    }
}
