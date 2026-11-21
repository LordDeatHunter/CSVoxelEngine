using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Goblins;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The Magma Tyrant: the volcano dungeon's boss on the arena over the chamber's lava (woken by <c>VolcanoBoss</c>). Two
/// attacks on one rig: up close, off its cooldown, a <b>slam</b> (the melee clip; at its <see cref="ImpactEvent"/> a
/// shockwave the manager lands on every target on the ground round its feet, setting them burning), and at range with
/// a clear line a <b>volley</b> (the throw clip; at its <see cref="ReleaseEvent"/> a fan of magma bolts aimed at the
/// target). A boss: its pool is never scaled (it spawns at tier 0) and the HUD shows its bar. Main thread only.
/// </summary>
public sealed class MagmaTyrant : CaveMob
{
    /// <summary>The entity file name (<c>assets/data/entities/magma_tyrant.json</c>).</summary>
    public const string EntityName = "magma_tyrant";

    public const string SlamClip = "melee";
    public const string VolleyClip = "throw";

    /// <summary>Timeline event on the slam clip at which the shockwave lands.</summary>
    public const string ImpactEvent = "impact";

    /// <summary>Timeline event on the volley clip at which the bolts leave the hands.</summary>
    public const string ReleaseEvent = "release";

    private const int SlamVariant = 0;
    private const int VolleyVariant = 1;

    private float _slamCooldown;
    private float _volleyCooldown = MobConfig.MagmaTyrantFirstVolleyDelaySeconds;
    private readonly AimTracker _aim = new();

    public MagmaTyrant(EntityType type, Vector3 position, int tier, bool spawnIn = true)
        : base(type, position, tier, MobConfig.MagmaTyrantWalkSpeed, spawnIn)
    {
    }

    /// <inheritdoc />
    public override bool IsBoss => true;

    /// <inheritdoc />
    public override float BossBarRange => MobConfig.MagmaTyrantBossBarRangeBlocks;

    /// <inheritdoc />
    public override string AttackClip => SlamClip;

    /// <inheritdoc />
    protected override int AttackVariants => 2;

    /// <inheritdoc />
    protected override string AttackClipOf(int variant) => variant == VolleyVariant ? VolleyClip : SlamClip;

    /// <inheritdoc />
    public override float BodyHeight => MobConfig.MagmaTyrantHeight;

    /// <inheritdoc />
    public override float BodyHalfWidth => MobConfig.MagmaTyrantHalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => MobConfig.MagmaTyrantWalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => MobConfig.MagmaTyrantJumpSpeed;

    /// <summary>Whether the tyrant has called its cinder knights in (once, the first time its health falls under
    /// <see cref="MobConfig.MagmaTyrantSummonHealthShare"/>); the manager sets it when it summons them.</summary>
    public bool HasSummoned { get; set; }

    /// <summary>Whether its health has fallen far enough for it to call its knights in, and it has not yet.</summary>
    public bool ShouldSummon => !HasSummoned && Health > 0
        && Health <= MaxHealth * MobConfig.MagmaTyrantSummonHealthShare;

    /// <summary>Where a volley's bolts leave the hands: in front of the chest.</summary>
    public Vector3 VolleyOrigin => Position + Forward * 1.2f + new Vector3(0f, BodyHeight * 0.2f, 0f);

    /// <summary>Whether a target whose eye is at <paramref name="eye"/> is caught by the slam of a tyrant whose feet
    /// are at <paramref name="feet"/>.</summary>
    public static bool InSlam(Vector3 feet, Vector3 eye) =>
        MobTargets.InShockwave(feet, eye, MobConfig.MagmaTyrantSlamRadius, MobConfig.MagmaTyrantSlamHeight);

    /// <summary>Throws, naming the model file, unless the model is a humanoid rig with idle, walk, the slam clip
    /// carrying the impact event and the volley clip carrying the release event.</summary>
    public static void ValidateContent(EntityType type)
    {
        EntityContract.RequireHumanoid(type, "Magma Tyrant", SlamClip, ImpactEvent);
        EntityContract.RequireHumanoid(type, "Magma Tyrant", VolleyClip, ReleaseEvent);
    }

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta)
    {
        _slamCooldown = MathF.Max(0f, _slamCooldown - scaledDelta);
        _volleyCooldown = MathF.Max(0f, _volleyCooldown - scaledDelta);
        _aim.Track(scaledDelta, Animation.IsActionPlaying);
    }

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (dist <= MobConfig.MagmaTyrantSlamTriggerReach)
        {
            if (_slamCooldown > 0f) return Vector3.Zero;
            StartAttack(SlamVariant);
            _slamCooldown = MobConfig.MagmaTyrantSlamCooldownSeconds;
            return Vector3.Zero;
        }

        if (dist <= MobConfig.MagmaTyrantVolleyRange && _volleyCooldown <= 0f && IsGrounded
            && SeesTarget(VolleyOrigin, target, chunks))
        {
            _aim.Lock(target, chunks);
            StartAttack(VolleyVariant);
            _volleyCooldown = MobConfig.MagmaTyrantVolleyCooldownSeconds;
            return Vector3.Zero;
        }

        return toward;
    }

    /// <summary>True once per slam, at the slam clip's impact event; the manager lands the shockwave.</summary>
    public bool TryTakeSlamImpact() => Animation.ConsumeEvent(ImpactEvent);

    /// <summary>True once per volley, at the volley clip's release event: where the bolts leave and the launch velocity
    /// of the middle one, aimed at the target's chest (<see cref="AimTracker"/>); the manager fans the rest round it.</summary>
    public bool TryTakeVolleyRelease(out Vector3 origin, out Vector3 velocity)
    {
        origin = default;
        velocity = default;
        if (!Animation.ConsumeEvent(ReleaseEvent)) return false;

        origin = VolleyOrigin;
        _aim.Solve(origin, MobConfig.MagmaTyrantBoltSpeed, ThrownProjectile.Gravity, out velocity);
        return true;
    }
}
