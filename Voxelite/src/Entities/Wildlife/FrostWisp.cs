using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The frost wisp: a small cold spirit of the frost lands, on the fire wisp's rig. Unlike the fire wisp it guards no
/// ground: it floats after whoever comes within <see cref="FrostMobConfig.WispNoticeRangeBlocks"/>, holds
/// <see cref="FrostMobConfig.WispKeepAwayBlocks"/> off, and from <see cref="FrostMobConfig.WispBoltRangeBlocks"/> with
/// a clear line casts a frost bolt (its <c>cast</c> clip, launched at the clip's release event by the manager's
/// <c>FrostAttacks</c>), which hurts and chills. Whoever stands within <see cref="DrainReaches"/> of it loses warmth
/// all the while (the cold gauge, never health), so it has to be chased off or killed. Main thread only.
/// </summary>
public sealed class FrostWisp : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/frost_wisp.json</c>).</summary>
    public const string EntityName = "frost_wisp";

    /// <summary>The item its bolt flies as (<c>assets/data/items/weapons/frost_bolt.json</c>).</summary>
    public const string BoltItemName = "frost_bolt";

    public const string CastClip = "cast";

    /// <summary>Timeline event on the cast clip at which the bolt leaves.</summary>
    public const string ReleaseEvent = "release";

    /// <summary>How it flies.</summary>
    public static readonly FlightTuning Tuning = new(
        FrostMobConfig.WispCruiseSpeed, FrostMobConfig.WispVerticalSpeed, FrostMobConfig.WispAcceleration,
        FrostMobConfig.WispHoverMinBlocks, FrostMobConfig.WispHoverMaxBlocks, FrostMobConfig.WispMinClearanceBlocks,
        FrostMobConfig.WispBobBlocks, FrostMobConfig.WispBobHz);

    private float _castCooldown = FrostMobConfig.WispFirstCastDelaySeconds;
    private float _anger;
    private Vector3 _aim;

    public FrostWisp(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, Tuning.CruiseSpeed, spawnIn, Tuning)
    {
    }

    /// <summary>Whether it was hurt a moment ago: it then hunts whoever is near, however far it noticed them from.</summary>
    public bool IsProvoked => _anger > 0f;

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.FrostWisp;

    /// <inheritdoc />
    protected override float BaseBodyHeight => FrostMobConfig.WispHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => FrostMobConfig.WispHalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => FrostMobConfig.WispShoveSpeed;

    // A flyer's walk slots only fill the walker's contract: it never walks anywhere
    /// <inheritdoc />
    protected override float WalkSpeed => Tuning.CruiseSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => 0f;

    /// <inheritdoc />
    public override string AttackClip => CastClip;

    /// <summary>Throws, naming the model file, unless the model is a flyer's rig with a cast clip carrying the
    /// release event.</summary>
    public static void ValidateContent(EntityType type) =>
        EntityContract.RequireFlyer(type, "FrostWisp", CastClip, ReleaseEvent);

    /// <summary>Whether a wisp at <paramref name="center"/> drains the warmth of a player whose eye is at
    /// <paramref name="eye"/>: within <see cref="FrostMobConfig.WispDrainRadiusBlocks"/> of its body.</summary>
    public static bool DrainReaches(Vector3 center, Vector3 eye) =>
        Vector3.DistanceSquared(center, ChestOf(eye))
        <= FrostMobConfig.WispDrainRadiusBlocks * FrostMobConfig.WispDrainRadiusBlocks;

    /// <summary>Whether a wisp at <paramref name="center"/> can cast at a player whose eye is at <paramref name="eye"/>.</summary>
    public static bool InBoltRange(Vector3 center, Vector3 eye) =>
        Vector3.DistanceSquared(center, ChestOf(eye))
        <= FrostMobConfig.WispBoltRangeBlocks * FrostMobConfig.WispBoltRangeBlocks;

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets)
    {
        if (IsProvoked) return true;
        const float range = FrostMobConfig.WispNoticeRangeBlocks;
        return NearestThreatSquared(targets) <= range * range;
    }

    /// <inheritdoc />
    public override bool Ignores(IMobTarget target) => target.IsImmune || target.IsDead;

    /// <inheritdoc />
    public override void TakeDamage(int amount)
    {
        base.TakeDamage(amount);
        if (amount > 0) _anger = FrostMobConfig.WispAngerSeconds;
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _castCooldown = MathF.Max(0f, _castCooldown - scaledDelta);
        _anger = MathF.Max(0f, _anger - scaledDelta);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (_castCooldown > 0f || !InBoltRange(Position, target.Eye) || !SeesTarget(Position, target, chunks))
            return Vector3.Zero;

        StartAttack();
        _castCooldown = FrostMobConfig.WispCastCooldownSeconds;
        return Vector3.Zero;
    }

    /// <inheritdoc />
    protected override void Locomote(Vector3 move, IMobTarget? target, Vector3? wander, float deltaTime,
        ChunkManager chunks)
    {
        if (target == null || IsDying)
        {
            Fly(IsDying ? null : wander, chasing: false, MobConfig.MobWanderSpeedFactor * MoveFactor, deltaTime, chunks);
            return;
        }

        // The bolt flies at wherever the prey's chest is as it leaves
        _aim = ChestOf(target.Eye);
        Fly(PostBy(target.Eye), chasing: true, MoveFactor, deltaTime, chunks);
    }

    // Where it holds itself by its prey: WispKeepAwayBlocks short of them on the line from where it floats, close
    // enough for its cold to reach
    private Vector3 PostBy(Vector3 eye)
    {
        var to = new Vector2(eye.X - Position.X, eye.Z - Position.Z);
        var distance = to.Length();
        if (distance < 1e-3f) return Position;
        to *= MathF.Max(0f, distance - FrostMobConfig.WispKeepAwayBlocks) / distance;
        return new Vector3(Position.X + to.X, eye.Y, Position.Z + to.Y);
    }

    /// <summary>
    /// True once per cast, at the clip's release event: <paramref name="origin"/> is where the bolt leaves (just
    /// clear of its body, toward the prey) and <paramref name="velocity"/> its launch velocity. Never for a dying wisp.
    /// </summary>
    public bool TryTakeBolt(out Vector3 origin, out Vector3 velocity)
    {
        var to = _aim - Position;
        var heading = to.LengthSquared() > 1e-6f ? Vector3.Normalize(to) : Forward;
        origin = Position + heading * (FrostMobConfig.WispHalfExtent + ThrownProjectile.HalfExtent);
        velocity = heading * FrostMobConfig.WispBoltSpeed;
        return !IsDying && !IsDead && Animation.ConsumeEvent(ReleaseEvent);
    }
}
