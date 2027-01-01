using System.Numerics;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The magmaborn: a hulking brute of cracked rock in the magma-touched deep, a <see cref="MeleeBrute"/> whose blow sets
/// its target burning. Main thread only.
/// </summary>
public sealed class Magmaborn : MeleeBrute
{
    /// <summary>The entity file name (<c>assets/data/entities/magmaborn.json</c>).</summary>
    public const string EntityName = "magmaborn";

    private static readonly BruteTuning Tune = new(MobConfig.CaveMagmabornHeight, MobConfig.CaveMagmabornHalfExtent,
        MobConfig.CaveMagmabornWalkSpeed, MobConfig.CaveMagmabornJumpSpeed, MobConfig.CaveMagmabornShoveSpeed,
        MobConfig.CaveMagmabornMeleeReach, MobConfig.CaveMagmabornStandoffBlocks, MobConfig.CaveMagmabornMeleeDamage,
        MobConfig.CaveMagmabornMeleeCooldownSeconds, MobConfig.CaveMagmabornKnockbackSpeed,
        MobConfig.CaveMagmabornKnockbackLift, MobConfig.CaveMagmabornBurnScale);

    public Magmaborn(EntityType type, Vector3 position, int tier, bool spawnIn = true)
        : base(type, position, tier, Tune.WalkSpeed, spawnIn)
    {
    }

    /// <inheritdoc />
    public override BruteTuning Tuning => Tune;

    /// <summary>Throws, naming the model file, unless the model is a humanoid rig with idle, walk and a melee clip
    /// carrying the impact event.</summary>
    public static void ValidateContent(EntityType type) => ValidateRig(type, "Magmaborn");
}
