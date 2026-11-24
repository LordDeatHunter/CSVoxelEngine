using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// A cave mob that walks at its target and, in reach and off its cooldown, plays its melee clip; the blow lands at the
/// clip's <see cref="ImpactEvent"/> (<see cref="TryTakeMeleeImpact"/>), where the manager bills it, scaled by the tier,
/// only to a target still in reach, and sets it burning for <see cref="BruteTuning.BurnScale"/> of the effect. Each kind
/// (<see cref="Magmaborn"/>, <see cref="CinderKnight"/>) is its <see cref="Tuning"/>. Main thread only.
/// </summary>
public abstract class MeleeBrute : CaveMob
{
    public const string MeleeClip = "melee";

    /// <summary>Timeline event on the melee clip at which the blow connects.</summary>
    public const string ImpactEvent = "impact";

    private float _meleeCooldown;

    protected MeleeBrute(EntityType type, Vector3 position, int tier, float walkSpeed, bool spawnIn)
        : base(type, position, tier, walkSpeed, spawnIn)
    {
    }

    /// <summary>This kind's numbers: a static of the kind, so the base constructor may already read them.</summary>
    public abstract BruteTuning Tuning { get; }

    /// <inheritdoc />
    public override string AttackClip => MeleeClip;

    /// <inheritdoc />
    protected override float BaseBodyHeight => Tuning.Height;

    /// <inheritdoc />
    protected override float BaseBodyHalfWidth => Tuning.HalfExtent;

    /// <inheritdoc />
    protected override float WalkSpeed => Tuning.WalkSpeed;

    /// <inheritdoc />
    protected override float JumpSpeed => Tuning.JumpSpeed;

    /// <summary>The damage one blow deals at this brute's tier.</summary>
    public int MeleeDamage => CaveDifficulty.Scale(Tuning.MeleeDamage, Tier);

    /// <summary>Whether this brute, centered at <paramref name="center"/>, can land its blow on a player whose eye is
    /// at <paramref name="eye"/>.</summary>
    public bool InMeleeReach(Vector3 center, Vector3 eye) => MobTargets.InMeleeReach(center, eye, Tuning.MeleeReach);

    /// <summary>Throws, naming the model file, unless the model is a humanoid rig with idle, walk and a melee clip
    /// carrying the impact event.</summary>
    protected static void ValidateRig(EntityType type, string label) =>
        EntityContract.RequireHumanoid(type, label, MeleeClip, ImpactEvent);

    /// <inheritdoc />
    protected override void TickCooldowns(float scaledDelta) =>
        _meleeCooldown = MathF.Max(0f, _meleeCooldown - scaledDelta);

    /// <inheritdoc />
    protected override Vector3 Decide(float dist, Vector3 toward, ChunkManager chunks, IMobTarget target)
    {
        if (InMeleeReach(Position, target.Eye))
        {
            if (_meleeCooldown > 0f) return Vector3.Zero;
            StartAttack();
            _meleeCooldown = Tuning.MeleeCooldownSeconds;
            return Vector3.Zero;
        }

        return dist <= Tuning.StandoffBlocks ? Vector3.Zero : toward;
    }

    /// <summary>True once per swing, at the melee clip's impact event; the manager decides whether the target is
    /// still in reach.</summary>
    public bool TryTakeMeleeImpact() => Animation.ConsumeEvent(ImpactEvent);
}
