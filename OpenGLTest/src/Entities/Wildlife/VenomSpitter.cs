using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The venom spitter (plans/PROGRESSION.md PR-11): a poison toad that keeps its distance. Closer than
/// <see cref="WildlifeConfig.SpitterKeepAwayBlocks"/> it hops away, farther than
/// <see cref="WildlifeConfig.SpitterSpitRangeBlocks"/> it hops in, and between them, with a clear line, it spits a
/// venom glob (its <c>spit</c> clip; the manager lobs it at the clip's release, <see cref="TryTakeSpit"/>) every
/// <see cref="WildlifeConfig.SpitterSpitCooldownSeconds"/>. Main thread only.
/// </summary>
public sealed class VenomSpitter : Animal
{
    /// <summary>The entity file name (<c>assets/data/entities/venom_spitter.json</c>).</summary>
    public const string EntityName = "venom_spitter";

    public const string SpitClip = "spit";

    /// <summary>Timeline event on the spit clip at which the glob leaves the mouth.</summary>
    public const string ReleaseEvent = "release";

    private float _spitCooldown = WildlifeConfig.SpitterSpitCooldownSeconds * 0.5f;
    private Vector3 _aim;

    public VenomSpitter(EntityType type, Vector3 position, bool spawnIn = true)
        : base(type, position, WildlifeConfig.SpitterWalkSpeed, spawnIn)
    {
    }

    /// <inheritdoc />
    public override WildlifeKind Kind => WildlifeKind.VenomSpitter;

    /// <inheritdoc />
    protected override float BaseBodyHeight => WildlifeConfig.SpitterHeight;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => WildlifeConfig.SpitterHalfExtent;

    /// <inheritdoc />
    public override float ShoveSpeed => WildlifeConfig.SpitterShoveSpeed;

    /// <inheritdoc />
    protected override float WalkSpeed => WildlifeConfig.SpitterWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => WildlifeConfig.SpitterJumpSpeed;

    /// <inheritdoc />
    public override string AttackClip => SpitClip;

    /// <summary>Where the glob leaves: the mouth, a little in front of the head.</summary>
    public Vector3 MouthPoint => Position + Forward * (WildlifeConfig.SpitterHalfExtent + 0.2f)
                                 + new Vector3(0f, BodyHeight * 0.2f, 0f);

    /// <summary>Throws, naming the model file, unless the model is a four-legged rig on the humanoid group names with
    /// idle and walk clips and a spit clip carrying the release event.</summary>
    public static void ValidateContent(EntityType type) =>
        EntityContract.RequireHumanoid(type, "VenomSpitter", SpitClip, ReleaseEvent);

    /// <inheritdoc />
    public override bool Heeds(IReadOnlyList<IMobTarget> targets) =>
        NearestThreatSquared(targets) <= WildlifeConfig.SpitterNoticeRangeBlocks * WildlifeConfig.SpitterNoticeRangeBlocks;

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta) =>
        _spitCooldown = MathF.Max(0f, _spitCooldown - scaledDelta);

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (dist < WildlifeConfig.SpitterKeepAwayBlocks) return -toward;
        if (dist > WildlifeConfig.SpitterSpitRangeBlocks) return toward;
        if (_spitCooldown > 0f || !SeesTarget(EyePoint, target, chunks)) return Vector3.Zero;
        _aim = ChestOf(target.Eye);
        _spitCooldown = WildlifeConfig.SpitterSpitCooldownSeconds;
        StartAttack();
        return Vector3.Zero;
    }

    /// <summary>True once per spit, at the spit clip's release, with where the glob leaves and the chest it was aimed
    /// at; the manager lobs it.</summary>
    public bool TryTakeSpit(out Vector3 origin, out Vector3 aim)
    {
        origin = MouthPoint;
        aim = _aim;
        return !IsDying && !IsDead && Animation.ConsumeEvent(ReleaseEvent);
    }
}
