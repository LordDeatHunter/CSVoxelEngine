using System.Numerics;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The ashcaller: the volcano dungeon's caster, a <see cref="CaveCaster"/> that lobs magma bolts across the shaft,
/// which the manager launches as burning projectiles. It spawns only in a volcano's shaft (<c>VolcanoShaftSpawns</c>)
/// and now and then drops a volcanic key. Main thread only.
/// </summary>
public sealed class Ashcaller : CaveCaster
{
    /// <summary>The entity file name (<c>assets/data/entities/ashcaller.json</c>).</summary>
    public const string EntityName = "ashcaller";

    private static readonly CasterTuning Tune = new(MobConfig.AshcallerHeight, MobConfig.AshcallerHalfExtent,
        MobConfig.AshcallerWalkSpeed, MobConfig.AshcallerJumpSpeed, MobConfig.AshcallerShoveSpeed,
        MobConfig.AshcallerMinRange, MobConfig.AshcallerMaxRange, MobConfig.AshcallerFirstCastDelaySeconds,
        MobConfig.AshcallerCooldownSeconds, MobConfig.AshcallerCooldownJitter, MobConfig.AshcallerBoltSpeed,
        MobConfig.AshcallerBoltDamage);

    public Ashcaller(EntityType type, Vector3 position, int tier, bool spawnIn = true)
        : base(type, position, tier, Tune.WalkSpeed, Tune.FirstCastDelaySeconds, spawnIn)
    {
    }

    /// <inheritdoc />
    public override CasterTuning Tuning => Tune;

    /// <summary>Throws, naming the model file, unless the model is a humanoid rig with idle, walk and a cast clip
    /// carrying the release event.</summary>
    public static void ValidateContent(EntityType type) => ValidateRig(type, "Ashcaller");
}
