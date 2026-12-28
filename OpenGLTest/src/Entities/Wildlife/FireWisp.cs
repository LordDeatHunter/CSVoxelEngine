using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The fire wisp: a small flame spirit that keeps to the lava it rose from (<see cref="Home"/>). It drifts between
/// points within <see cref="WildlifeConfig.WispRoamRadiusBlocks"/> of it, low over the surface, and never flies
/// farther from it than <see cref="WildlifeConfig.WispLeashRadiusBlocks"/> (<see cref="Leash"/>), whatever it is
/// after. A player who steps within <see cref="WildlifeConfig.WispGuardRangeBlocks"/> of its home is an intruder: it
/// floats toward them as far as its leash lets it and, within <see cref="WildlifeConfig.WispBoltRangeBlocks"/> with
/// a clear line, casts a firebolt (its <c>cast</c> clip; the manager launches it at the clip's
/// <see cref="ReleaseEvent"/>, <see cref="TryTakeBolt"/>) every <see cref="WildlifeConfig.WispCastCooldownSeconds"/>.
/// A player the wisps take for one of their own (<see cref="IMobTarget.IsWispFriend"/>, the wisp charm) is left
/// alone, until a wisp is hurt: for <see cref="WildlifeConfig.WispAngerSeconds"/> after a blow it minds everybody
/// within <see cref="WildlifeConfig.WispAngerRangeBlocks"/> of itself. Fire and lava never hurt it (its entity
/// file). Main thread only.
/// </summary>
public sealed class FireWisp : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/fire_wisp.json</c>).</summary>
    public const string EntityName = "fire_wisp";

    /// <summary>The item its firebolt flies as (<c>assets/data/items/weapons/firebolt.json</c>).</summary>
    public const string BoltItemName = "firebolt";

    public const string CastClip = "cast";

    /// <summary>Timeline event on the cast clip at which the firebolt leaves.</summary>
    public const string ReleaseEvent = "release";

    /// <summary>How the fire wisp flies: slowly, low over the surface under it.</summary>
    public static readonly FlightTuning Tuning = new(
        WildlifeConfig.WispCruiseSpeed, WildlifeConfig.WispVerticalSpeed, WildlifeConfig.WispAcceleration,
        WildlifeConfig.WispHoverMinBlocks, WildlifeConfig.WispHoverMaxBlocks, WildlifeConfig.WispMinClearanceBlocks,
        WildlifeConfig.WispBobBlocks, WildlifeConfig.WispBobHz);

    private float _castCooldown = WildlifeConfig.WispFirstCastDelaySeconds;
    private float _anger;
    private Vector3 _aim;
    private Vector3 _roamGoal;
    private float _roamTimer;

    public FireWisp(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, Tuning.CruiseSpeed, spawnIn, Tuning)
    {
        Home = position;
        _roamGoal = position;
    }

    /// <summary>Where it spawned, over its lava: the center of the ground it keeps to and guards. A save restore
    /// and a client's mirror take the spot they are built at, which is never farther from the true one than the
    /// leash.</summary>
    public Vector3 Home { get; }

    /// <summary>Whether it was hurt a moment ago: it then minds friends too.</summary>
    public bool IsProvoked => _anger > 0f;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.FireWisp;

    /// <inheritdoc />
    protected override float BaseBodyHeight => WildlifeConfig.WispHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => WildlifeConfig.WispHalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => WildlifeConfig.WispShoveSpeed;

    // A flyer's walk slots only fill the walker's contract: it never walks anywhere
    /// <inheritdoc />
    protected override float WalkSpeed => Tuning.CruiseSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    // A guard worth reading: its bar always shows
    /// <inheritdoc />
    public override bool ShowsHealthbar => true;

    /// <inheritdoc />
    public override string AttackClip => CastClip;

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with idle and fly clips and a cast
    /// clip carrying the release event.</summary>
    public static void ValidateContent(EntityType type) =>
        EntityContract.RequireFlyer(type, "FireWisp", CastClip, ReleaseEvent);

    /// <summary>
    /// <paramref name="point"/> pulled back to within <paramref name="radius"/> blocks of <paramref name="home"/>
    /// horizontally (its height is kept): the farthest a wisp whose home that is goes toward it.
    /// </summary>
    public static Vector3 Leash(Vector3 home, Vector3 point, float radius)
    {
        var offset = new Vector2(point.X - home.X, point.Z - home.Z);
        var distance = offset.Length();
        if (distance <= radius) return point;
        offset *= radius / distance;
        return new Vector3(home.X + offset.X, point.Y, home.Z + offset.Y);
    }

    /// <summary>Whether <paramref name="target"/> is somebody this wisp turns on: anyone a hit could hurt who trespasses
    /// (<see cref="Trespasses"/>), except a friend of the wisps while it is calm.</summary>
    public bool Minds(IMobTarget target) =>
        !target.IsImmune && !target.IsDead && (IsProvoked || !target.IsWispFriend) && Trespasses(target.Eye);

    // Calm, its ground is the guard range around its home; hurt, anybody near the wisp itself
    private bool Trespasses(Vector3 eye)
    {
        var (center, range) = IsProvoked
            ? (Position, WildlifeConfig.WispAngerRangeBlocks)
            : (Home, WildlifeConfig.WispGuardRangeBlocks);
        var dx = eye.X - center.X;
        var dz = eye.Z - center.Z;
        return dx * dx + dz * dz <= range * range;
    }

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < targets.Count; i++)
            if (Minds(targets[i])) return true;
        return false;
    }

    /// <inheritdoc />
    public override bool Ignores(IMobTarget target) => !Minds(target);

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) _anger = WildlifeConfig.WispAngerSeconds;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _castCooldown = MathF.Max(0f, _castCooldown - scaledDelta);
        _anger = MathF.Max(0f, _anger - scaledDelta);
    }

    /// <summary>Whether a wisp centered at <paramref name="center"/> can cast at a player whose eye is at
    /// <paramref name="eye"/>: its chest within <see cref="WildlifeConfig.WispBoltRangeBlocks"/> in 3D.</summary>
    public static bool InBoltRange(Vector3 center, Vector3 eye) =>
        Vector3.DistanceSquared(center, ChestOf(eye))
        <= WildlifeConfig.WispBoltRangeBlocks * WildlifeConfig.WispBoltRangeBlocks;

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (_castCooldown > 0f || !InBoltRange(Position, target.Eye) || !SeesTarget(Position, target, chunks))
            return Vector3.Zero;

        StartAttack();
        _castCooldown = WildlifeConfig.WispCastCooldownSeconds;
        return Vector3.Zero;
    }

    /// <summary>Flies to its place before an intruder (never past its leash), else between its roaming points; always
    /// low over the surface under it.</summary>
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (target == null || IsDying)
        {
            Fly(IsDying ? null : NextRoamGoal(deltaTime), chasing: false, MobConfig.MobWanderSpeedFactor * MoveFactor,
                deltaTime, chunks);
            return;
        }

        // The bolt flies at wherever the intruder's chest is as it leaves
        _aim = ChestOf(target.Eye);
        Fly(GuardPost(target.Eye), chasing: false, MoveFactor, deltaTime, chunks);
    }

    // Where it holds itself before an intruder: WispKeepAwayBlocks short of them on the line from its home, and
    // never past the leash
    private Vector3 GuardPost(Vector3 eye)
    {
        var to = new Vector2(eye.X - Home.X, eye.Z - Home.Z);
        var distance = to.Length();
        if (distance < 1e-3f) return Home;
        var reach = MathF.Min(MathF.Max(0f, distance - WildlifeConfig.WispKeepAwayBlocks), WildlifeConfig.WispLeashRadiusBlocks);
        to *= reach / distance;
        return new Vector3(Home.X + to.X, Home.Y, Home.Z + to.Y);
    }

    // A new point in its roaming disc every few seconds, or once the last one is reached
    private Vector3 NextRoamGoal(float deltaTime)
    {
        _roamTimer -= deltaTime;
        var to = new Vector2(_roamGoal.X - Position.X, _roamGoal.Z - Position.Z);
        if (_roamTimer > 0f && to.LengthSquared() > MobConfig.MobWanderArriveBlocks * MobConfig.MobWanderArriveBlocks)
            return _roamGoal;

        _roamTimer = Roll(WildlifeConfig.WispRoamRepickMinSeconds, WildlifeConfig.WispRoamRepickMaxSeconds);
        var angle = Random.Shared.NextSingle() * MathF.Tau;
        var distance = WildlifeConfig.WispRoamRadiusBlocks * MathF.Sqrt(Random.Shared.NextSingle());
        _roamGoal = Home + new Vector3(MathF.Cos(angle) * distance, 0f, MathF.Sin(angle) * distance);
        return _roamGoal;
    }

    /// <summary>True once per cast, at the cast clip's release, with where the firebolt leaves and its velocity
    /// toward the chest it is aimed at; the manager launches it.</summary>
    public bool TryTakeBolt(out Vector3 origin, out Vector3 velocity)
    {
        var to = _aim - Position;
        var heading = to.LengthSquared() > 1e-6f ? Vector3.Normalize(to) : Forward;
        origin = Position + heading * (WildlifeConfig.WispHalfExtent + ThrownProjectile.HalfExtent);
        velocity = heading * WildlifeConfig.WispBoltSpeed;
        return !IsDying && !IsDead && Animation.ConsumeEvent(ReleaseEvent);
    }
}
