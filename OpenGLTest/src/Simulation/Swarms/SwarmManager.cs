using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Swarms;

/// <summary>
/// The insects weapons call, owned by <see cref="World"/>: the locusts that stream after a locust bow's arrow
/// (<see cref="Follow"/>) and the scarabs that rise by what the khopesh hits (<see cref="RiseAt"/>). They are no mobs: they
/// count for no spawn cap, drop nothing, cannot be hit and are not saved. No player is ever bitten and neither is a pet
/// (<see cref="SwarmPrey"/>), and <see cref="SwarmConfig.MaxPerPlayer"/> and <see cref="SwarmConfig.MaxInWorld"/> hold
/// whatever is called. A client only shows its server's (<see cref="Board"/>). Main thread only.
/// </summary>
internal sealed class SwarmManager(World world, ChunkManager chunks, bool clientMode)
{
    private readonly List<Swarm> _swarms = [];
    // When each bitten mob may cry out again
    private readonly Dictionary<Mob, double> _nextCry = [];
    private int _nextId = 1;

    /// <summary>The swarms as they are shown and sent.</summary>
    internal SwarmBoard Board { get; } = new();

    /// <summary>How many insects <paramref name="owner"/> has about.</summary>
    internal int CountOf(PlayerHealth? owner)
    {
        var count = 0;
        foreach (var swarm in _swarms)
            if (ReferenceEquals(swarm.Owner, owner)) count += swarm.Count;
        return count;
    }

    // How many of the wanted may come under both caps
    private int Room(int wanted, PlayerHealth? owner)
    {
        var all = 0;
        foreach (var swarm in _swarms) all += swarm.Count;
        return Math.Clamp(Math.Min(SwarmConfig.MaxPerPlayer - CountOf(owner), SwarmConfig.MaxInWorld - all), 0, wanted);
    }

    /// <summary>A cloud bursts off a bow drawn to <paramref name="draw"/> and streams after <paramref name="arrow"/>, until
    /// <see cref="TurnLoose"/>.</summary>
    internal void Follow(ThrownProjectile arrow, SwarmCall call, float draw, PlayerHealth? owner)
    {
        if (clientMode) return;
        var count = Room(call.CountFor(draw), owner);
        if (count == 0) return;
        var swarm = new Swarm(_nextId++, call.Kind, owner, arrow.Origin, arrow.Origin, count) { Arrow = arrow };
        swarm.Launch(arrow.Heading * SwarmConfig.LocustSpeed);
        _swarms.Add(swarm);
    }

    /// <summary><paramref name="arrow"/> ended where it is, in <paramref name="struck"/> or in no mob: the swarm after it
    /// goes for the nearest prey there.</summary>
    internal void TurnLoose(ThrownProjectile arrow, Mob? struck)
    {
        foreach (var swarm in _swarms)
            if (ReferenceEquals(swarm.Arrow, arrow)) swarm.TurnLoose(arrow.Position, struck);
    }

    /// <summary>A blow from <paramref name="from"/> landed on <paramref name="struck"/>: scarabs dig themselves out beside
    /// it and go for it. They join the owner's that are on it already.</summary>
    internal void RiseAt(Mob struck, SwarmCall call, PlayerHealth? owner, Vector3 from)
    {
        if (clientMode || !SwarmPrey.Allows(struck, struck)) return;
        var count = Room(call.CountFor(Random.Shared.NextSingle()), owner);
        if (count == 0) return;
        foreach (var swarm in _swarms)
            if (swarm.Kind == call.Kind && swarm.Phase != SwarmPhase.Fade && ReferenceEquals(swarm.Owner, owner)
                && ReferenceEquals(swarm.Prey, struck))
            {
                swarm.Join(count);
                return;
            }
        var (sin, cos) = MathF.SinCos(Random.Shared.NextSingle() * MathF.Tau);
        var side = new Vector3(cos, 0f, sin) * (struck.BodyHalfExtent + SwarmConfig.ScarabRise);
        var ground = struck.FootingAt(struck.Position) + SwarmConfig.HalfExtent + 0.02f;
        var at = struck.Position with { Y = ground } + side;
        // A wall beside the body: they come up under it instead
        if (BoxSweep.IsColliding(at, new Vector3(SwarmConfig.HalfExtent), chunks)) at -= side;
        var risen = new Swarm(_nextId++, call.Kind, owner, from, at, count);
        risen.TurnLoose(at, struck);
        risen.Hunt(struck);
        _swarms.Add(risen);
    }

    /// <summary>One step of every swarm: it flies on, finds or keeps its prey and bites.</summary>
    internal void Update(float deltaTime)
    {
        if (clientMode || !world.IsPlaying) return;
        var mobs = world.Mobs;
        for (var i = _swarms.Count - 1; i >= 0; i--)
        {
            var swarm = _swarms[i];
            if (swarm.Prey is { } prey && !IsStillPrey(prey, swarm, mobs)) swarm.LosePrey();
            if (swarm is { Prey: null, Phase: SwarmPhase.Hunt, HuntIn: <= 0f }) Seek(swarm, mobs);
            swarm.Update(deltaTime, chunks);
            if (swarm.TryBite(out var damage) && damage > 0) Bite(swarm, swarm.Prey!, damage);
            if (swarm.Count == 0) swarm.Fade();
            if (swarm.IsOver) _swarms.RemoveAt(i);
        }
        if (_swarms.Count == 0) _nextCry.Clear();
        Board.Post(_swarms, deltaTime);
    }

    private static bool IsStillPrey(Mob prey, Swarm swarm, IReadOnlyList<Mob> mobs)
    {
        if (!SwarmPrey.Allows(prey, swarm.Struck) || prey.AimPointFrom(swarm.Position) == null) return false;
        foreach (var mob in mobs)
            if (ReferenceEquals(mob, prey)) return true;
        return false;
    }

    private void Seek(Swarm swarm, IReadOnlyList<Mob> mobs)
    {
        swarm.HuntIn = SwarmConfig.HuntGapSeconds;
        // What the arrow itself struck comes first
        var prey = swarm.Struck is { } struck && IsStillPrey(struck, swarm, mobs)
            ? struck
            : SwarmPrey.Nearest(mobs, swarm.SearchFrom, swarm.Struck, chunks);
        if (prey != null) swarm.Hunt(prey);
    }

    private void Bite(Swarm swarm, Mob prey, int damage)
    {
        var cries = !_nextCry.TryGetValue(prey, out var next) || world.Clock.Now >= next;
        if (cries) _nextCry[prey] = world.Clock.Now + SwarmConfig.BiteSoundGapSeconds;
        world.Strikes.Bite(prey, damage, swarm.From, swarm.Owner, cries);
    }
}
