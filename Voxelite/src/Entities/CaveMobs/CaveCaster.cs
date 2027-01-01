using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Goblins;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// A cave mob that casts from a distance: it keeps <see cref="CasterTuning.MinRange"/>..<see cref="CasterTuning.MaxRange"/>
/// from its target (walking in from beyond, backing off from inside) but still casts at a target inside the band, and,
/// standing on the ground off its cooldown with a clear line to the chest, plays its cast clip aimed at that chest; the
/// missile leaves the hand at the clip's <see cref="ReleaseEvent"/> (<see cref="TryTakeShotRelease"/>), which the
/// manager launches. Each kind (<see cref="Shardling"/>, <see cref="Ashcaller"/>) is its <see cref="Tuning"/>. Main
/// thread only.
/// </summary>
public abstract class CaveCaster : CaveMob
{
    /// <summary>The cast clip, named like the goblin's so the shared clip tooling reads both.</summary>
    public const string ThrowClip = "throw";

    /// <summary>Timeline event on the cast clip at which the missile leaves the hand.</summary>
    public const string ReleaseEvent = "release";

    private float _castCooldown;
    private readonly AimTracker _aim = new();

    protected CaveCaster(EntityType type, Vector3 position, int tier, float walkSpeed, float firstCastDelay, bool spawnIn)
        : base(type, position, tier, walkSpeed, spawnIn)
    {
        _castCooldown = firstCastDelay;
    }

    /// <summary>This kind's numbers: a static of the kind, so the base constructor may already read them.</summary>
    public abstract CasterTuning Tuning { get; }

    /// <inheritdoc />
    public override string AttackClip => ThrowClip;

    /// <inheritdoc />
    protected override float BaseBodyHeight => Tuning.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => Tuning.HalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => Tuning.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => Tuning.JumpSpeed;

    /// <summary>The damage one missile deals at this caster's tier.</summary>
    public int ShotDamage => CaveDifficulty.Scale(Tuning.ShotDamage, Tier);

    /// <summary>Where a missile leaves the hand: a little in front of the body at shoulder height.</summary>
    public Vector3 ShotOrigin => Position + Forward * 0.4f + new Vector3(0f, BodyHeight * 0.3f, 0f);

    /// <summary>Throws, naming the model file, unless the model is a humanoid rig with idle, walk and a cast clip
    /// carrying the release event.</summary>
    protected static void ValidateRig(EntityType type, string label) =>
        EntityContract.RequireHumanoid(type, label, ThrowClip, ReleaseEvent);

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _castCooldown = MathF.Max(0f, _castCooldown - scaledDelta);
        _aim.Track(scaledDelta, Animation.IsActionPlaying);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        var tuning = Tuning;
        // Cast at any in-reach target, including inside the band: hugging a caster must never leave it harmless.
        if (dist <= tuning.MaxRange && IsGrounded && _castCooldown <= 0f && SeesTarget(ShotOrigin, target, chunks))
        {
            _aim.Lock(target, chunks);
            StartAttack();
            var jitter = (Random.Shared.NextSingle() - 0.5f) * 2f * tuning.CooldownJitter;
            _castCooldown = tuning.CooldownSeconds + jitter;
            return Vector3.Zero;
        }

        if (dist > tuning.MaxRange) return toward;
        if (dist < tuning.MinRange) return -toward;

        // Inside the band, off the cooldown: keep walking at the target until the line clears.
        return SeesTarget(ShotOrigin, target, chunks) ? Vector3.Zero : toward;
    }

    /// <summary>
    /// True once per cast, at the cast clip's release event: where the missile leaves the hand and the launch velocity
    /// that lobs it onto the chest of the target where it will meet it (<see cref="AimTracker"/>; a maximum-range toss
    /// when out of reach).
    /// </summary>
    public bool TryTakeShotRelease(out Vector3 origin, out Vector3 velocity)
    {
        origin = default;
        velocity = default;
        if (!Animation.ConsumeEvent(ReleaseEvent)) return false;

        origin = ShotOrigin;
        _aim.Solve(origin, Tuning.ShotSpeed, ThrownProjectile.Gravity, out velocity);
        return true;
    }
}
