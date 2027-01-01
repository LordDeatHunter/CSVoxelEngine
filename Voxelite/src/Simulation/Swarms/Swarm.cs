using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Swarms;

/// <summary>
/// One swarm where the world is authoritative: a single body that stands for all its insects. It follows its arrow, hunts,
/// feeds and fades (<see cref="SwarmPhase"/>); <see cref="SwarmManager"/> tells it whom and lands its bites. It steers
/// straight at its goal, slides along what is in the way and climbs it, so it needs no path. Main thread only.
/// </summary>
internal sealed class Swarm(int id, SwarmKind kind, PlayerHealth? owner, Vector3 from, Vector3 position, int count)
{
    private Vector3 _velocity;
    private float _age;
    private float _sinceBite;
    private float _owed;
    private int _bitesLeft = count * SwarmConfig.BitesEach;

    internal int Id { get; } = id;
    internal SwarmKind Kind { get; } = kind;

    /// <summary>The player it counts as: its bites, its kills and its share of the cap.</summary>
    internal PlayerHealth? Owner { get; } = owner;

    /// <summary>Where the blow or shot that called it came from: its bites are judged as coming from there, so a swarm gets
    /// no further into a warded body than its caller's own weapon.</summary>
    internal Vector3 From { get; } = from;

    internal SwarmPhase Phase { get; private set; }
    internal int Count { get; private set; } = count;
    internal Vector3 Position { get; private set; } = position;

    /// <summary>The arrow it streams after, until that ends.</summary>
    internal ThrownProjectile? Arrow { get; init; }

    /// <summary>The mob its caller's own weapon hit, which it may bite whatever it is.</summary>
    internal Mob? Struck { get; private set; }

    internal Mob? Prey { get; private set; }

    /// <summary>Seconds since it had something to do: it fades past <see cref="SwarmConfig.IdleSeconds"/>.</summary>
    private float _idle;

    /// <summary>Seconds until it may look for a prey again.</summary>
    internal float HuntIn { get; set; }

    internal bool IsOver => Phase == SwarmPhase.Fade && _idle >= SwarmConfig.FadeSeconds;

    internal SwarmView View => new(Id, Kind, Phase, Count, Position, _velocity,
        Prey?.BodyHalfExtent ?? 0f, Prey?.BodyHalfHeight ?? 0f);

    /// <summary>Gives it its push off the bow.</summary>
    internal void Launch(Vector3 velocity) => _velocity = velocity;

    /// <summary>Its arrow ended here, in <paramref name="struck"/> or in nothing it could bite: from now on it hunts.</summary>
    internal void TurnLoose(Vector3 at, Mob? struck)
    {
        if (Phase != SwarmPhase.Follow) return;
        Phase = SwarmPhase.Hunt;
        _goal = at;
        Struck = struck;
        _idle = 0f;
    }

    // Where the arrow ended, which it makes for before it looks round itself
    private Vector3? _goal;

    /// <summary>Where it looks for a prey from: where its arrow struck until it has been there, then where it is.</summary>
    internal Vector3 SearchFrom => _goal ?? Position;

    internal void Hunt(Mob prey)
    {
        Prey = prey;
        _goal = null;
        _idle = 0f;
        if (Phase == SwarmPhase.Feed) Phase = SwarmPhase.Hunt;
    }

    /// <summary>More of the same come up beside a swarm that is on the same prey already.</summary>
    internal void Join(int more)
    {
        Count += more;
        _bitesLeft += more * SwarmConfig.BitesEach;
        _age = 0f;
    }

    internal void Fade()
    {
        if (Phase == SwarmPhase.Fade) return;
        Phase = SwarmPhase.Fade;
        Prey = null;
        _idle = 0f;
    }

    /// <summary>Loses its prey (it died, or can no longer be bitten).</summary>
    internal void LosePrey()
    {
        Prey = null;
        _idle = 0f;
        HuntIn = 0f;
        if (Phase == SwarmPhase.Feed) Phase = SwarmPhase.Hunt;
    }

    /// <summary>Moves it on by one step; ends it when it has outlived its time.</summary>
    internal void Update(float deltaTime, ChunkManager chunks)
    {
        _age += deltaTime;
        HuntIn -= deltaTime;
        if (Prey == null) _idle += deltaTime;
        if (Phase == SwarmPhase.Fade)
        {
            _velocity *= MathF.Max(0f, 1f - 3f * deltaTime);
            Position += _velocity * deltaTime;
            return;
        }
        if (Phase == SwarmPhase.Follow)
        {
            if (Arrow is { } arrow && _idle <= SwarmConfig.FollowSeconds)
            {
                Steer(arrow.Position, SwarmConfig.FollowSpeed, deltaTime, chunks);
                return;
            }
            TurnLoose(Position, null);
        }
        if (_age > SwarmConfig.LifeSeconds || Prey == null && _goal == null && _idle > SwarmConfig.IdleSeconds
            || _idle > SwarmConfig.FollowSeconds && Phase == SwarmPhase.Hunt)
        {
            Fade();
            return;
        }
        Chase(deltaTime, chunks);
    }

    private void Chase(float deltaTime, ChunkManager chunks)
    {
        var speed = Kind == SwarmKind.Locust ? SwarmConfig.LocustSpeed : SwarmConfig.ScarabSpeed;
        if (Prey is not { } prey)
        {
            // On its way to where the arrow struck, or circling on the spot
            Steer(_goal ?? Position, SwarmConfig.FollowSpeed, deltaTime, chunks);
            if (_goal is { } goal && Vector3.DistanceSquared(Position, goal) < 1f) _goal = null;
            return;
        }
        var at = prey.AimPointFrom(Position) ?? prey.Position;
        // Whatever it is on it keeps up with, so nothing outruns the insects that already hold on to it
        var held = Phase == SwarmPhase.Feed;
        if (held) speed = MathF.Max(speed, prey.Velocity.Length() * 1.5f);
        else if (Vector3.DistanceSquared(Position, at) > SwarmConfig.HuntRadius * SwarmConfig.HuntRadius)
            speed = SwarmConfig.FollowSpeed;
        Steer(at, speed, deltaTime, chunks);
        var gap = Position - at;
        var near = MathF.Sqrt(gap.X * gap.X + gap.Z * gap.Z) < prey.BodyHalfExtent + SwarmConfig.BiteReach
                   && MathF.Abs(gap.Y) < prey.BodyHalfHeight + SwarmConfig.BiteReach;
        if (near && !held) _sinceBite = SwarmConfig.BiteGapSeconds * 0.5f;
        Phase = near ? SwarmPhase.Feed : SwarmPhase.Hunt;
        if (near) _sinceBite += deltaTime;
    }

    /// <summary>Whether its insects bite now, and what all of their bites are worth together (0 while the fractions still
    /// add up); those that bit their last are gone after it.</summary>
    internal bool TryBite(out int damage)
    {
        damage = 0;
        if (Phase != SwarmPhase.Feed || _sinceBite < SwarmConfig.BiteGapSeconds) return false;
        _sinceBite = 0f;
        var bites = Math.Min(Count, _bitesLeft);
        _bitesLeft -= bites;
        _owed += bites * SwarmConfig.BiteDamage;
        damage = (int)(_bitesLeft > 0 ? _owed : MathF.Ceiling(_owed));
        _owed -= damage;
        Count = Math.Min(Count, _bitesLeft);
        return true;
    }

    private void Steer(Vector3 goal, float speed, float deltaTime, ChunkManager chunks)
    {
        var away = goal - Position;
        var distance = away.Length();
        // Slower over the last block, so it settles instead of swinging about its goal
        var wanted = distance < 1e-3f ? Vector3.Zero : away / distance * (speed * MathF.Min(1f, distance));
        _velocity = Vector3.Lerp(_velocity, wanted, MathF.Min(1f, SwarmConfig.Steering * deltaTime));
        var before = Position;
        Position = BoxSweep.MoveBody(Position, _velocity * deltaTime, new Vector3(SwarmConfig.HalfExtent), chunks,
            out var hitX, out var hitZ, out var hitY);
        if (hitX) _velocity.X = 0f;
        if (hitZ) _velocity.Z = 0f;
        if (hitY) _velocity.Y = 0f;
        // A wall in the way is climbed
        if (hitX || hitZ)
            Position = BoxSweep.MoveOnAxis(Position, SwarmConfig.ClimbSpeed * deltaTime, 1, new Vector3(SwarmConfig.HalfExtent),
                chunks, out _);
        if (deltaTime > 0f && (hitX || hitZ)) _velocity.Y = MathF.Max(_velocity.Y, (Position.Y - before.Y) / deltaTime);
    }
}
