using System.Numerics;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The cinder knight: the volcano dungeon's armored brute, a <see cref="MeleeBrute"/> tougher and harder-hitting than
/// the magmaborn, whose blow sets its target burning. It spawns only in a volcano's shaft
/// (<c>VolcanoShaftSpawns</c>) and now and then drops a volcanic key. Main thread only.
/// </summary>
public sealed class CinderKnight : MeleeBrute
{
    /// <summary>The entity file name (<c>assets/data/entities/cinder_knight.json</c>).</summary>
    public const string EntityName = "cinder_knight";

    private static readonly BruteTuning Tune = new(MobConfig.CinderKnightHeight, MobConfig.CinderKnightHalfExtent,
        MobConfig.CinderKnightWalkSpeed, MobConfig.CinderKnightJumpSpeed, MobConfig.CinderKnightShoveSpeed,
        MobConfig.CinderKnightMeleeReach, MobConfig.CinderKnightStandoffBlocks, MobConfig.CinderKnightMeleeDamage,
        MobConfig.CinderKnightMeleeCooldownSeconds, MobConfig.CinderKnightKnockbackSpeed,
        MobConfig.CinderKnightKnockbackLift, MobConfig.CinderKnightBurnScale);

    public CinderKnight(EntityType type, Vector3 position, int tier, bool spawnIn = true)
        : base(type, position, tier, Tune.WalkSpeed, spawnIn)
    {
    }

    /// <inheritdoc />
    public override BruteTuning Tuning => Tune;

    /// <summary>Throws, naming the model file, unless the model is a humanoid rig with idle, walk and a melee clip
    /// carrying the impact event.</summary>
    public static void ValidateContent(EntityType type) => ValidateRig(type, "Cinder knight");
}
